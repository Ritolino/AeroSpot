using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using AeroSpot.Core.Logging;

namespace AeroSpot.Core.Preview
{
    public static class PptxRichParser
    {
        private static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace PkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";

        private const double EmuPerDip = 9525.0;
        private const int MaxSlides = 250;
        private const int MaxCumulativeMediaBytes = 25 * 1024 * 1024;

        public static PptxRichDocument? Parse(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return null;
            }

            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var zip = new ZipArchive(fs, ZipArchiveMode.Read);

                var presEntry = zip.GetEntry("ppt/presentation.xml");
                if (presEntry == null)
                {
                    return null;
                }

                using var presStream = presEntry.Open();
                var presDoc = XDocument.Load(presStream);
                var presRoot = presDoc.Root;
                if (presRoot == null) return null;

                var presRels = ParseRelationships(zip, "ppt/presentation.xml");
                var theme = ParseTheme(zip);

                var result = new PptxRichDocument
                {
                    Title = Path.GetFileName(filePath)
                };

                var sldSz = presRoot.Element(P + "sldSz");
                if (sldSz != null)
                {
                    if (double.TryParse(sldSz.Attribute("cx")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double cxEmu) && cxEmu > 0)
                        result.SlideWidthDip = Math.Clamp(cxEmu / EmuPerDip, 320.0, 2560.0);
                    if (double.TryParse(sldSz.Attribute("cy")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double cyEmu) && cyEmu > 0)
                        result.SlideHeightDip = Math.Clamp(cyEmu / EmuPerDip, 240.0, 1920.0);
                }

                var sldIdLst = presRoot.Element(P + "sldIdLst");
                if (sldIdLst == null) return result;

                long cumulativeMediaBytes = 0;
                var mediaCache = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                var layoutCache = new Dictionary<string, LayoutOrMasterInfo>(StringComparer.OrdinalIgnoreCase);
                var masterCache = new Dictionary<string, LayoutOrMasterInfo>(StringComparer.OrdinalIgnoreCase);

                int slideNum = 0;
                foreach (var sldIdEl in sldIdLst.Elements(P + "sldId"))
                {
                    if (slideNum >= MaxSlides) break;
                    string? rId = sldIdEl.Attribute(R + "id")?.Value;
                    if (string.IsNullOrWhiteSpace(rId) || !presRels.TryGetValue(rId, out var rel) || rel.Target == null)
                    {
                        continue;
                    }

                    string slidePath = ResolveZipTarget("ppt/presentation.xml", rel.Target);
                    var slideEntry = zip.GetEntry(slidePath);
                    if (slideEntry == null) continue;

                    slideNum++;
                    var slide = ParseSlide(zip, slideEntry, slidePath, slideNum, theme, layoutCache, masterCache, mediaCache, ref cumulativeMediaBytes);
                    if (slide != null)
                    {
                        result.Slides.Add(slide);
                    }
                }

                return result.Slides.Count > 0 ? result : null;
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"PptxRichParser: Errore parsing {filePath}: {ex.Message}");
                return null;
            }
        }

        private sealed class RelTarget
        {
            public string? Type { get; set; }
            public string? Target { get; set; }
        }

        private sealed class ThemeInfo
        {
            public string MajorFont { get; set; } = "Segoe UI";
            public string MinorFont { get; set; } = "Calibri";
            public Dictionary<string, string> Colors { get; } = new(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class PlaceholderBox
        {
            public double? X { get; set; }
            public double? Y { get; set; }
            public double? W { get; set; }
            public double? H { get; set; }
            public double? DefaultFontSizePt { get; set; }
            public bool? DefaultBold { get; set; }
            public string? DefaultColorHex { get; set; }
            public DocxTextAlignment? DefaultAlignment { get; set; }
        }

        private sealed class LayoutOrMasterInfo
        {
            public string? BackgroundColorHex { get; set; }
            public byte[]? BackgroundImageBytes { get; set; }
            public Dictionary<string, PlaceholderBox> Placeholders { get; } = new(StringComparer.OrdinalIgnoreCase);
            public string? MasterPath { get; set; }
        }

        private readonly struct BoxTransform
        {
            public double X { get; init; }
            public double Y { get; init; }
            public double W { get; init; }
            public double H { get; init; }
            public double RotDeg { get; init; }
            public bool HasBounds { get; init; }
        }

        private readonly struct GroupScale
        {
            public double OffsetX { get; init; }
            public double OffsetY { get; init; }
            public double ScaleX { get; init; }
            public double ScaleY { get; init; }

            public static GroupScale Identity => new() { OffsetX = 0, OffsetY = 0, ScaleX = 1.0, ScaleY = 1.0 };
        }

        private static PptxSlide? ParseSlide(
            ZipArchive zip,
            ZipArchiveEntry slideEntry,
            string slidePath,
            int slideNumber,
            ThemeInfo theme,
            Dictionary<string, LayoutOrMasterInfo> layoutCache,
            Dictionary<string, LayoutOrMasterInfo> masterCache,
            Dictionary<string, byte[]> mediaCache,
            ref long cumulativeMediaBytes)
        {
            try
            {
                using var stream = slideEntry.Open();
                var xDoc = XDocument.Load(stream);
                var sld = xDoc.Root;
                var cSld = sld?.Element(P + "cSld");
                if (cSld == null) return null;

                var slideRels = ParseRelationships(zip, slidePath);
                LayoutOrMasterInfo? layoutInfo = null;
                LayoutOrMasterInfo? masterInfo = null;

                var layoutRel = slideRels.Values.FirstOrDefault(v => v.Type != null && v.Type.EndsWith("/slideLayout", StringComparison.OrdinalIgnoreCase));
                if (layoutRel?.Target != null)
                {
                    string layoutPath = ResolveZipTarget(slidePath, layoutRel.Target);
                    layoutInfo = GetOrLoadLayout(zip, layoutPath, theme, layoutCache, masterCache, mediaCache, ref cumulativeMediaBytes);
                    if (layoutInfo?.MasterPath != null && masterCache.TryGetValue(layoutInfo.MasterPath, out var m))
                    {
                        masterInfo = m;
                    }
                }

                var (bgHex, bgBytes) = ResolveBackground(zip, cSld.Element(P + "bg"), slidePath, slideRels, theme, mediaCache, ref cumulativeMediaBytes);
                if (bgHex == null && bgBytes == null && layoutInfo != null)
                {
                    bgHex = layoutInfo.BackgroundColorHex;
                    bgBytes = layoutInfo.BackgroundImageBytes;
                }
                if (bgHex == null && bgBytes == null && masterInfo != null)
                {
                    bgHex = masterInfo.BackgroundColorHex;
                    bgBytes = masterInfo.BackgroundImageBytes;
                }

                string slideBgHex = bgHex ?? "FFFFFF";
                bool darkSlideBg = IsDarkHexColor(slideBgHex);

                var slide = new PptxSlide
                {
                    SlideNumber = slideNumber,
                    BackgroundColorHex = slideBgHex,
                    BackgroundImageBytes = bgBytes
                };

                var spTree = cSld.Element(P + "spTree");
                if (spTree != null)
                {
                    ParseShapeTree(
                        zip, spTree, slidePath, slideRels, theme, layoutInfo, masterInfo,
                        GroupScale.Identity, darkSlideBg, mediaCache, ref cumulativeMediaBytes, slide.Elements);
                }

                return slide;
            }
            catch
            {
                return null;
            }
        }

        private static LayoutOrMasterInfo? GetOrLoadLayout(
            ZipArchive zip,
            string layoutPath,
            ThemeInfo theme,
            Dictionary<string, LayoutOrMasterInfo> layoutCache,
            Dictionary<string, LayoutOrMasterInfo> masterCache,
            Dictionary<string, byte[]> mediaCache,
            ref long cumulativeMediaBytes)
        {
            if (layoutCache.TryGetValue(layoutPath, out var cached)) return cached;

            var entry = zip.GetEntry(layoutPath);
            if (entry == null) return null;

            var info = new LayoutOrMasterInfo();
            try
            {
                using var s = entry.Open();
                var xDoc = XDocument.Load(s);
                var cSld = xDoc.Root?.Element(P + "cSld");
                var rels = ParseRelationships(zip, layoutPath);

                var masterRel = rels.Values.FirstOrDefault(v => v.Type != null && v.Type.EndsWith("/slideMaster", StringComparison.OrdinalIgnoreCase));
                if (masterRel?.Target != null)
                {
                    string masterPath = ResolveZipTarget(layoutPath, masterRel.Target);
                    info.MasterPath = masterPath;
                    GetOrLoadMaster(zip, masterPath, theme, masterCache, mediaCache, ref cumulativeMediaBytes);
                }

                if (cSld != null)
                {
                    (info.BackgroundColorHex, info.BackgroundImageBytes) = ResolveBackground(zip, cSld.Element(P + "bg"), layoutPath, rels, theme, mediaCache, ref cumulativeMediaBytes);
                    ExtractPlaceholders(cSld.Element(P + "spTree"), theme, info.Placeholders);
                }
            }
            catch { }

            layoutCache[layoutPath] = info;
            return info;
        }

        private static LayoutOrMasterInfo? GetOrLoadMaster(
            ZipArchive zip,
            string masterPath,
            ThemeInfo theme,
            Dictionary<string, LayoutOrMasterInfo> masterCache,
            Dictionary<string, byte[]> mediaCache,
            ref long cumulativeMediaBytes)
        {
            if (masterCache.TryGetValue(masterPath, out var cached)) return cached;

            var entry = zip.GetEntry(masterPath);
            if (entry == null) return null;

            var info = new LayoutOrMasterInfo();
            try
            {
                using var s = entry.Open();
                var xDoc = XDocument.Load(s);
                var clrMap = xDoc.Root?.Element(P + "clrMap");
                if (clrMap != null)
                {
                    foreach (var attr in clrMap.Attributes())
                    {
                        if (theme.Colors.TryGetValue(attr.Value, out var mappedHex))
                        {
                            theme.Colors[attr.Name.LocalName] = mappedHex;
                        }
                    }
                }

                var cSld = xDoc.Root?.Element(P + "cSld");
                var rels = ParseRelationships(zip, masterPath);
                if (cSld != null)
                {
                    (info.BackgroundColorHex, info.BackgroundImageBytes) = ResolveBackground(zip, cSld.Element(P + "bg"), masterPath, rels, theme, mediaCache, ref cumulativeMediaBytes);
                    ExtractPlaceholders(cSld.Element(P + "spTree"), theme, info.Placeholders);
                }
            }
            catch { }

            masterCache[masterPath] = info;
            return info;
        }

        private static void ExtractPlaceholders(XElement? spTree, ThemeInfo theme, Dictionary<string, PlaceholderBox> target)
        {
            if (spTree == null) return;
            foreach (var sp in spTree.Elements(P + "sp"))
            {
                var ph = sp.Element(P + "nvSpPr")?.Element(P + "nvPr")?.Element(P + "ph");
                if (ph == null) continue;

                string key = GetPlaceholderKey(ph);
                var bounds = ParseXfrm(sp.Element(P + "spPr")?.Element(A + "xfrm"), GroupScale.Identity);
                var box = new PlaceholderBox
                {
                    X = bounds.HasBounds ? bounds.X : null,
                    Y = bounds.HasBounds ? bounds.Y : null,
                    W = bounds.HasBounds ? bounds.W : null,
                    H = bounds.HasBounds ? bounds.H : null
                };

                var lvl1 = sp.Element(P + "txBody")?.Element(A + "lstStyle")?.Element(A + "lvl1pPr");
                if (lvl1 != null)
                {
                    box.DefaultAlignment = ParseAlign(lvl1.Attribute("algn")?.Value);
                    var defR = lvl1.Element(A + "defRPr");
                    if (defR != null)
                    {
                        if (double.TryParse(defR.Attribute("sz")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double sz) && sz > 0)
                            box.DefaultFontSizePt = sz / 100.0;
                        if (defR.Attribute("b")?.Value is "1" or "true") box.DefaultBold = true;
                        box.DefaultColorHex = ResolveColorFromFillParent(defR, theme);
                    }
                }

                target[key] = box;
                string typeOnly = ph.Attribute("type")?.Value ?? "body";
                target.TryAdd($"type:{typeOnly}", box);
            }
        }

        private static void ParseShapeTree(
            ZipArchive zip,
            XElement spTree,
            string slidePath,
            Dictionary<string, RelTarget> slideRels,
            ThemeInfo theme,
            LayoutOrMasterInfo? layout,
            LayoutOrMasterInfo? master,
            GroupScale groupScale,
            bool darkSlideBg,
            Dictionary<string, byte[]> mediaCache,
            ref long cumulativeMediaBytes,
            List<PptxElement> output)
        {
            foreach (var node in spTree.Elements())
            {
                if (node.Name == P + "sp")
                {
                    var shape = ParseShape(node, theme, layout, master, groupScale, darkSlideBg);
                    if (shape != null) output.Add(shape);
                }
                else if (node.Name == P + "pic")
                {
                    var pic = ParsePicture(zip, node, slidePath, slideRels, groupScale, mediaCache, ref cumulativeMediaBytes);
                    if (pic != null) output.Add(pic);
                }
                else if (node.Name == P + "graphicFrame")
                {
                    var tbl = ParseGraphicTable(node, theme, groupScale);
                    if (tbl != null) output.Add(tbl);
                }
                else if (node.Name == P + "grpSp")
                {
                    var subScale = ComputeGroupScale(node.Element(P + "grpSpPr")?.Element(A + "xfrm"), groupScale);
                    ParseShapeTree(zip, node, slidePath, slideRels, theme, layout, master, subScale, darkSlideBg, mediaCache, ref cumulativeMediaBytes, output);
                }
            }
        }

        private static PptxShapeElement? ParseShape(
            XElement sp,
            ThemeInfo theme,
            LayoutOrMasterInfo? layout,
            LayoutOrMasterInfo? master,
            GroupScale groupScale,
            bool darkSlideBg)
        {
            var spPr = sp.Element(P + "spPr");
            var bounds = ParseXfrm(spPr?.Element(A + "xfrm"), groupScale);

            var ph = sp.Element(P + "nvSpPr")?.Element(P + "nvPr")?.Element(P + "ph");
            PlaceholderBox? phBox = null;
            string? phType = ph?.Attribute("type")?.Value;
            if (ph != null)
            {
                string key = GetPlaceholderKey(ph);
                string typeKey = $"type:{phType ?? "body"}";
                phBox = (layout != null && (layout.Placeholders.TryGetValue(key, out var lb) || layout.Placeholders.TryGetValue(typeKey, out lb)) ? lb : null)
                     ?? (master != null && (master.Placeholders.TryGetValue(key, out var mb) || master.Placeholders.TryGetValue(typeKey, out mb)) ? mb : null);

                if (!bounds.HasBounds && phBox?.X != null && phBox.Y != null && phBox.W != null && phBox.H != null)
                {
                    bounds = new BoxTransform
                    {
                        X = phBox.X.Value,
                        Y = phBox.Y.Value,
                        W = phBox.W.Value,
                        H = phBox.H.Value,
                        HasBounds = true
                    };
                }
            }

            if (!bounds.HasBounds || bounds.W <= 1 || bounds.H <= 1) return null;

            string presetGeom = spPr?.Element(A + "prstGeom")?.Attribute("prst")?.Value ?? "rect";
            var (fillHex, fillOpacity) = ResolveFill(spPr, sp.Element(P + "style"), theme);
            var (strokeHex, strokeThick) = ResolveStroke(spPr?.Element(A + "ln"), theme);

            var txBody = sp.Element(P + "txBody");
            bool hasText = txBody != null && txBody.Descendants(A + "t").Any(t => !string.IsNullOrEmpty(t.Value));
            if (!hasText && fillHex == null && strokeHex == null) return null;

            bool isTitle = phType is "title" or "ctrTitle";
            bool isSubtitle = phType == "subTitle";
            double fallbackFontPt = isTitle ? 32.0 : (isSubtitle ? 22.0 : 18.0);
            if (phBox?.DefaultFontSizePt != null) fallbackFontPt = phBox.DefaultFontSizePt.Value;

            bool bgIsDark = fillHex != null ? IsDarkHexColor(fillHex) : darkSlideBg;
            string defaultInkHex = bgIsDark ? "FFFFFF" : "111111";
            if (phBox?.DefaultColorHex != null) defaultInkHex = phBox.DefaultColorHex;

            var bodyPr = txBody?.Element(A + "bodyPr");
            string? anchor = bodyPr?.Attribute("anchor")?.Value;
            bool verticalCenter = string.Equals(anchor, "ctr", StringComparison.OrdinalIgnoreCase) || isTitle;

            var shape = new PptxShapeElement
            {
                X = bounds.X,
                Y = bounds.Y,
                Width = bounds.W,
                Height = bounds.H,
                RotationDeg = bounds.RotDeg,
                PresetGeometry = presetGeom,
                FillColorHex = fillHex,
                FillOpacity = fillOpacity,
                StrokeColorHex = strokeHex,
                StrokeThicknessDip = strokeThick,
                VerticalCenter = verticalCenter,
                PaddingLeftDip = ParseInsetDip(bodyPr?.Attribute("lIns")?.Value, 10.0),
                PaddingRightDip = ParseInsetDip(bodyPr?.Attribute("rIns")?.Value, 10.0),
                PaddingTopDip = ParseInsetDip(bodyPr?.Attribute("tIns")?.Value, 6.0),
                PaddingBottomDip = ParseInsetDip(bodyPr?.Attribute("bIns")?.Value, 6.0)
            };

            if (txBody != null)
            {
                var lstStyle = txBody.Element(A + "lstStyle");
                int listCounter = 0;
                foreach (var pEl in txBody.Elements(A + "p"))
                {
                    var p = ParseTextParagraph(pEl, lstStyle, theme, fallbackFontPt, phBox?.DefaultBold ?? isTitle, defaultInkHex, phBox?.DefaultAlignment, ref listCounter);
                    shape.Paragraphs.Add(p);
                }
            }

            return shape;
        }

        private static PptxParagraph ParseTextParagraph(
            XElement pEl,
            XElement? lstStyle,
            ThemeInfo theme,
            double fallbackFontPt,
            bool fallbackBold,
            string fallbackInkHex,
            DocxTextAlignment? fallbackAlign,
            ref int listCounter)
        {
            var pPr = pEl.Element(A + "pPr");
            int lvl = int.TryParse(pPr?.Attribute("lvl")?.Value, out int lv) ? lv : 0;
            var lvlStyle = lstStyle?.Element(A + $"lvl{lvl + 1}pPr");

            var para = new PptxParagraph
            {
                Alignment = ParseAlign(pPr?.Attribute("algn")?.Value)
                         ?? ParseAlign(lvlStyle?.Attribute("algn")?.Value)
                         ?? fallbackAlign
                         ?? DocxTextAlignment.Left,
                IndentLeftPt = lvl * 16.0
            };

            if (double.TryParse(pPr?.Element(A + "spcBef")?.Element(A + "spcPts")?.Attribute("val")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double spcBef))
                para.SpaceBeforePt = spcBef / 100.0;
            if (double.TryParse(pPr?.Element(A + "spcAft")?.Element(A + "spcPts")?.Attribute("val")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double spcAft))
                para.SpaceAfterPt = spcAft / 100.0;

            bool noBullet = pPr?.Element(A + "buNone") != null;
            if (!noBullet)
            {
                var buChar = pPr?.Element(A + "buChar")?.Attribute("char")?.Value
                          ?? lvlStyle?.Element(A + "buChar")?.Attribute("char")?.Value;
                var buAuto = pPr?.Element(A + "buAutoNum") ?? lvlStyle?.Element(A + "buAutoNum");
                if (buAuto != null)
                {
                    listCounter++;
                    para.BulletPrefix = $"{listCounter}. ";
                }
                else if (!string.IsNullOrEmpty(buChar))
                {
                    para.BulletPrefix = $"{buChar} ";
                }
            }

            double? lvlFontPt = null;
            var defRPr = lvlStyle?.Element(A + "defRPr") ?? pPr?.Element(A + "defRPr");
            if (double.TryParse(defRPr?.Attribute("sz")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double defSz) && defSz > 0)
                lvlFontPt = defSz / 100.0;

            string? lvlColorHex = defRPr != null ? ResolveColorFromFillParent(defRPr, theme) : null;

            foreach (var child in pEl.Elements())
            {
                if (child.Name == A + "r" || child.Name == A + "fld")
                {
                    string text = child.Element(A + "t")?.Value ?? string.Empty;
                    if (string.IsNullOrEmpty(text)) continue;

                    var rPr = child.Element(A + "rPr");
                    double fontSizePt = lvlFontPt ?? Math.Max(10.0, fallbackFontPt - (lvl * 2.0));
                    if (double.TryParse(rPr?.Attribute("sz")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double sz) && sz > 0)
                        fontSizePt = sz / 100.0;

                    bool bold = rPr?.Attribute("b")?.Value is "1" or "true" || (rPr?.Attribute("b") == null && fallbackBold);
                    bool italic = rPr?.Attribute("i")?.Value is "1" or "true";
                    string? uVal = rPr?.Attribute("u")?.Value;
                    bool underline = !string.IsNullOrEmpty(uVal) && !string.Equals(uVal, "none", StringComparison.OrdinalIgnoreCase);

                    string? colorHex = (rPr != null ? ResolveColorFromFillParent(rPr, theme) : null) ?? lvlColorHex ?? fallbackInkHex;
                    string? fontFamily = ResolveRunFont(rPr, theme) ?? theme.MinorFont;

                    para.Runs.Add(new PptxRun
                    {
                        Text = text,
                        FontFamily = fontFamily,
                        FontSizePt = fontSizePt,
                        Bold = bold,
                        Italic = italic,
                        Underline = underline,
                        ColorHex = colorHex
                    });
                }
                else if (child.Name == A + "br")
                {
                    para.Runs.Add(new PptxRun { IsLineBreak = true });
                }
            }

            return para;
        }

        private static PptxImageElement? ParsePicture(
            ZipArchive zip,
            XElement picEl,
            string slidePath,
            Dictionary<string, RelTarget> slideRels,
            GroupScale groupScale,
            Dictionary<string, byte[]> mediaCache,
            ref long cumulativeMediaBytes)
        {
            var bounds = ParseXfrm(picEl.Element(P + "spPr")?.Element(A + "xfrm"), groupScale);
            if (!bounds.HasBounds || bounds.W <= 1 || bounds.H <= 1) return null;

            string? rId = picEl.Element(P + "blipFill")?.Element(A + "blip")?.Attribute(R + "embed")?.Value;
            if (string.IsNullOrWhiteSpace(rId) || !slideRels.TryGetValue(rId, out var rel) || rel.Target == null)
                return null;

            byte[]? imgBytes = LoadMediaBytes(zip, ResolveZipTarget(slidePath, rel.Target), mediaCache, ref cumulativeMediaBytes);
            if (imgBytes == null || imgBytes.Length == 0) return null;

            return new PptxImageElement
            {
                X = bounds.X,
                Y = bounds.Y,
                Width = bounds.W,
                Height = bounds.H,
                RotationDeg = bounds.RotDeg,
                ImageBytes = imgBytes
            };
        }

        private static PptxTableElement? ParseGraphicTable(XElement gfEl, ThemeInfo theme, GroupScale groupScale)
        {
            var tblEl = gfEl.Descendants(A + "tbl").FirstOrDefault();
            if (tblEl == null) return null;

            var bounds = ParseXfrm(gfEl.Element(P + "xfrm"), groupScale);
            if (!bounds.HasBounds || bounds.W <= 1 || bounds.H <= 1) return null;

            var table = new PptxTableElement
            {
                X = bounds.X,
                Y = bounds.Y,
                Width = bounds.W,
                Height = bounds.H,
                RotationDeg = bounds.RotDeg
            };

            var tblGrid = tblEl.Element(A + "tblGrid");
            if (tblGrid != null)
            {
                foreach (var col in tblGrid.Elements(A + "gridCol"))
                {
                    if (double.TryParse(col.Attribute("w")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double wEmu) && wEmu > 0)
                        table.ColumnWidthsDip.Add((wEmu / EmuPerDip) * groupScale.ScaleX);
                }
            }

            foreach (var tr in tblEl.Elements(A + "tr"))
            {
                double? rowH = double.TryParse(tr.Attribute("h")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double hEmu) && hEmu > 0
                    ? (hEmu / EmuPerDip) * groupScale.ScaleY
                    : null;

                var row = new PptxTableRow { HeightDip = rowH };
                foreach (var tc in tr.Elements(A + "tc"))
                {
                    int span = int.TryParse(tc.Attribute("gridSpan")?.Value, out int gs) && gs > 1 ? gs : 1;
                    bool vMerge = tc.Attribute("vMerge") is not null;

                    var tcPr = tc.Element(A + "tcPr");
                    string? fillHex = tcPr != null ? ResolveColorFromFillParent(tcPr, theme) : null;
                    bool darkCell = fillHex != null && IsDarkHexColor(fillHex);

                    var cell = new PptxTableCell
                    {
                        GridSpan = span,
                        IsVerticallyMergedContinue = vMerge,
                        FillColorHex = fillHex
                    };

                    var txBody = tc.Element(A + "txBody");
                    if (txBody != null && !vMerge)
                    {
                        int lc = 0;
                        foreach (var pEl in txBody.Elements(A + "p"))
                        {
                            cell.Paragraphs.Add(ParseTextParagraph(pEl, txBody.Element(A + "lstStyle"), theme, 12.0, false, darkCell ? "FFFFFF" : "111111", null, ref lc));
                        }
                    }

                    row.Cells.Add(cell);
                }

                if (row.Cells.Count > 0) table.Rows.Add(row);
            }

            return table.Rows.Count > 0 ? table : null;
        }

        #region Helpers & Theme Resolution

        private static ThemeInfo ParseTheme(ZipArchive zip)
        {
            var theme = new ThemeInfo();
            var entry = zip.Entries.FirstOrDefault(e => e.FullName.StartsWith("ppt/theme/theme", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
            if (entry == null) return theme;

            try
            {
                using var s = entry.Open();
                var xDoc = XDocument.Load(s);

                var majorLatin = xDoc.Descendants(A + "majorFont").Elements(A + "latin").FirstOrDefault()?.Attribute("typeface")?.Value;
                if (!string.IsNullOrWhiteSpace(majorLatin)) theme.MajorFont = majorLatin;

                var minorLatin = xDoc.Descendants(A + "minorFont").Elements(A + "latin").FirstOrDefault()?.Attribute("typeface")?.Value;
                if (!string.IsNullOrWhiteSpace(minorLatin)) theme.MinorFont = minorLatin;

                var clrScheme = xDoc.Descendants(A + "clrScheme").FirstOrDefault();
                if (clrScheme != null)
                {
                    foreach (var el in clrScheme.Elements())
                    {
                        string? hex = el.Element(A + "srgbClr")?.Attribute("val")?.Value
                                   ?? el.Element(A + "sysClr")?.Attribute("lastClr")?.Value;
                        if (IsValidHex(hex)) theme.Colors[el.Name.LocalName] = hex!.ToUpperInvariant();
                    }

                    if (theme.Colors.TryGetValue("dk1", out var dk1)) theme.Colors.TryAdd("tx1", dk1);
                    if (theme.Colors.TryGetValue("lt1", out var lt1)) theme.Colors.TryAdd("bg1", lt1);
                    if (theme.Colors.TryGetValue("dk2", out var dk2)) theme.Colors.TryAdd("tx2", dk2);
                    if (theme.Colors.TryGetValue("lt2", out var lt2)) theme.Colors.TryAdd("bg2", lt2);
                }
            }
            catch { }

            return theme;
        }

        private static Dictionary<string, RelTarget> ParseRelationships(ZipArchive zip, string partPath)
        {
            var map = new Dictionary<string, RelTarget>(StringComparer.OrdinalIgnoreCase);
            string dir = Path.GetDirectoryName(partPath.Replace('/', '\\'))?.Replace('\\', '/') ?? string.Empty;
            string file = Path.GetFileName(partPath);
            string relsPath = string.IsNullOrEmpty(dir) ? $"_rels/{file}.rels" : $"{dir}/_rels/{file}.rels";

            var entry = zip.GetEntry(relsPath);
            if (entry == null) return map;

            try
            {
                using var s = entry.Open();
                var xDoc = XDocument.Load(s);
                foreach (var rel in xDoc.Root?.Elements(PkgRel + "Relationship") ?? Enumerable.Empty<XElement>())
                {
                    string? id = rel.Attribute("Id")?.Value;
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        map[id] = new RelTarget
                        {
                            Type = rel.Attribute("Type")?.Value,
                            Target = rel.Attribute("Target")?.Value
                        };
                    }
                }
            }
            catch { }

            return map;
        }

        private static string ResolveZipTarget(string sourcePartPath, string relativeTarget)
        {
            string target = relativeTarget.Replace('\\', '/').TrimStart('/');
            if (relativeTarget.StartsWith('/')) return target;

            var segments = new List<string>(sourcePartPath.Split('/', StringSplitOptions.RemoveEmptyEntries));
            if (segments.Count > 0) segments.RemoveAt(segments.Count - 1);

            foreach (var part in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                if (part == ".") continue;
                if (part == "..")
                {
                    if (segments.Count > 0) segments.RemoveAt(segments.Count - 1);
                }
                else
                {
                    segments.Add(part);
                }
            }

            return string.Join("/", segments);
        }

        private static byte[]? LoadMediaBytes(
            ZipArchive zip,
            string mediaPath,
            Dictionary<string, byte[]> cache,
            ref long cumulativeBytes)
        {
            if (cache.TryGetValue(mediaPath, out var existing)) return existing;

            string ext = Path.GetExtension(mediaPath).ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" or ".tif" or ".tiff"))
                return null;

            var entry = zip.GetEntry(mediaPath);
            if (entry == null || entry.Length <= 0 || entry.Length > 8 * 1024 * 1024) return null;
            if (cumulativeBytes + entry.Length > MaxCumulativeMediaBytes) return null;

            using var s = entry.Open();
            using var ms = new MemoryStream((int)entry.Length);
            s.CopyTo(ms);
            byte[] bytes = ms.ToArray();
            cache[mediaPath] = bytes;
            cumulativeBytes += bytes.Length;
            return bytes;
        }

        private static (string? colorHex, byte[]? bgImageBytes) ResolveBackground(
            ZipArchive zip,
            XElement? bgEl,
            string partPath,
            Dictionary<string, RelTarget> rels,
            ThemeInfo theme,
            Dictionary<string, byte[]> mediaCache,
            ref long cumulativeMediaBytes)
        {
            if (bgEl == null) return (null, null);

            var bgPr = bgEl.Element(P + "bgPr");
            if (bgPr != null)
            {
                var blip = bgPr.Element(A + "blipFill")?.Element(A + "blip");
                string? rId = blip?.Attribute(R + "embed")?.Value;
                if (!string.IsNullOrWhiteSpace(rId) && rels.TryGetValue(rId, out var rel) && rel.Target != null)
                {
                    var imgBytes = LoadMediaBytes(zip, ResolveZipTarget(partPath, rel.Target), mediaCache, ref cumulativeMediaBytes);
                    if (imgBytes != null) return (null, imgBytes);
                }

                string? solid = ResolveColorFromFillParent(bgPr, theme);
                if (solid != null) return (solid, null);

                var firstStop = bgPr.Element(A + "gradFill")?.Element(A + "gsLst")?.Elements(A + "gs").FirstOrDefault();
                if (firstStop != null)
                {
                    string? gradHex = ResolveColorElement(firstStop, theme);
                    if (gradHex != null) return (gradHex, null);
                }
            }

            var bgRef = bgEl.Element(P + "bgRef");
            if (bgRef != null)
            {
                string? refHex = ResolveColorElement(bgRef, theme);
                if (refHex != null) return (refHex, null);
            }

            return (null, null);
        }

        private static (string? hex, double opacity) ResolveFill(XElement? spPr, XElement? pStyle, ThemeInfo theme)
        {
            if (spPr != null)
            {
                if (spPr.Element(A + "noFill") != null) return (null, 1.0);

                var solidFill = spPr.Element(A + "solidFill");
                if (solidFill != null)
                {
                    string? hex = ResolveColorElement(solidFill, theme);
                    double alpha = 1.0;
                    var alphaEl = solidFill.Descendants(A + "alpha").FirstOrDefault();
                    if (double.TryParse(alphaEl?.Attribute("val")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double aVal))
                        alpha = Math.Clamp(aVal / 100000.0, 0.05, 1.0);
                    return (hex, alpha);
                }

                var firstStop = spPr.Element(A + "gradFill")?.Element(A + "gsLst")?.Elements(A + "gs").FirstOrDefault();
                if (firstStop != null)
                {
                    string? hex = ResolveColorElement(firstStop, theme);
                    return (hex, 1.0);
                }
            }

            var fillRef = pStyle?.Element(A + "fillRef");
            if (fillRef != null && fillRef.Attribute("idx")?.Value != "0")
            {
                string? hex = ResolveColorElement(fillRef, theme);
                if (hex != null) return (hex, 1.0);
            }

            return (null, 1.0);
        }

        private static (string? hex, double thicknessDip) ResolveStroke(XElement? lnEl, ThemeInfo theme)
        {
            if (lnEl == null || lnEl.Element(A + "noFill") != null) return (null, 0);
            string? hex = ResolveColorFromFillParent(lnEl, theme);
            if (hex == null) return (null, 0);

            double wDip = 1.0;
            if (double.TryParse(lnEl.Attribute("w")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double wEmu) && wEmu > 0)
                wDip = Math.Clamp(wEmu / EmuPerDip, 0.5, 12.0);
            return (hex, wDip);
        }

        private static string? ResolveColorFromFillParent(XElement parent, ThemeInfo theme)
        {
            var solidFill = parent.Element(A + "solidFill");
            return solidFill != null ? ResolveColorElement(solidFill, theme) : null;
        }

        private static string? ResolveColorElement(XElement colorHost, ThemeInfo theme)
        {
            string? srgb = colorHost.Element(A + "srgbClr")?.Attribute("val")?.Value;
            if (IsValidHex(srgb)) return srgb!.ToUpperInvariant();

            string? scheme = colorHost.Element(A + "schemeClr")?.Attribute("val")?.Value;
            if (!string.IsNullOrWhiteSpace(scheme) && theme.Colors.TryGetValue(scheme, out var hex))
                return hex;

            return null;
        }

        private static string? ResolveRunFont(XElement? rPr, ThemeInfo theme)
        {
            string? latin = rPr?.Element(A + "latin")?.Attribute("typeface")?.Value;
            if (string.IsNullOrWhiteSpace(latin)) return null;
            if (latin.Equals("+mj-lt", StringComparison.OrdinalIgnoreCase)) return theme.MajorFont;
            if (latin.Equals("+mn-lt", StringComparison.OrdinalIgnoreCase)) return theme.MinorFont;
            return latin;
        }

        private static BoxTransform ParseXfrm(XElement? xfrm, GroupScale gs)
        {
            if (xfrm == null) return default;
            var off = xfrm.Element(A + "off");
            var ext = xfrm.Element(A + "ext");
            if (off == null || ext == null) return default;

            if (!double.TryParse(off.Attribute("x")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double xEmu)) return default;
            if (!double.TryParse(off.Attribute("y")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double yEmu)) return default;
            if (!double.TryParse(ext.Attribute("cx")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double wEmu)) return default;
            if (!double.TryParse(ext.Attribute("cy")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double hEmu)) return default;

            double rotDeg = 0;
            if (double.TryParse(xfrm.Attribute("rot")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double rotRaw))
                rotDeg = rotRaw / 60000.0;

            return new BoxTransform
            {
                X = gs.OffsetX + (xEmu / EmuPerDip) * gs.ScaleX,
                Y = gs.OffsetY + (yEmu / EmuPerDip) * gs.ScaleY,
                W = (wEmu / EmuPerDip) * gs.ScaleX,
                H = (hEmu / EmuPerDip) * gs.ScaleY,
                RotDeg = rotDeg,
                HasBounds = true
            };
        }

        private static GroupScale ComputeGroupScale(XElement? xfrm, GroupScale parent)
        {
            if (xfrm == null) return parent;
            var off = xfrm.Element(A + "off");
            var ext = xfrm.Element(A + "ext");
            var chOff = xfrm.Element(A + "chOff");
            var chExt = xfrm.Element(A + "chExt");
            if (off == null || ext == null || chOff == null || chExt == null) return parent;

            double ox = (double.TryParse(off.Attribute("x")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var vx) ? vx : 0) / EmuPerDip;
            double oy = (double.TryParse(off.Attribute("y")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var vy) ? vy : 0) / EmuPerDip;
            double ow = (double.TryParse(ext.Attribute("cx")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var vw) ? vw : 1) / EmuPerDip;
            double oh = (double.TryParse(ext.Attribute("cy")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var vh) ? vh : 1) / EmuPerDip;
            double cox = (double.TryParse(chOff.Attribute("x")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var cvx) ? cvx : 0) / EmuPerDip;
            double coy = (double.TryParse(chOff.Attribute("y")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var cvy) ? cvy : 0) / EmuPerDip;
            double cow = (double.TryParse(chExt.Attribute("cx")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var cvw) ? cvw : 1) / EmuPerDip;
            double coh = (double.TryParse(chExt.Attribute("cy")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var cvh) ? cvh : 1) / EmuPerDip;

            double sx = cow > 0 ? parent.ScaleX * (ow / cow) : parent.ScaleX;
            double sy = coh > 0 ? parent.ScaleY * (oh / coh) : parent.ScaleY;
            return new GroupScale
            {
                OffsetX = parent.OffsetX + (ox - cox * (ow / Math.Max(1.0, cow))) * parent.ScaleX,
                OffsetY = parent.OffsetY + (oy - coy * (oh / Math.Max(1.0, coh))) * parent.ScaleY,
                ScaleX = sx,
                ScaleY = sy
            };
        }

        private static string GetPlaceholderKey(XElement ph)
        {
            string type = ph.Attribute("type")?.Value ?? "body";
            string idx = ph.Attribute("idx")?.Value ?? "0";
            return $"{type}:{idx}";
        }

        private static DocxTextAlignment? ParseAlign(string? algn) => algn?.ToLowerInvariant() switch
        {
            "ctr" => DocxTextAlignment.Center,
            "r" => DocxTextAlignment.Right,
            "just" or "dist" => DocxTextAlignment.Justify,
            "l" => DocxTextAlignment.Left,
            _ => null
        };

        private static double ParseInsetDip(string? emuStr, double fallback)
        {
            if (double.TryParse(emuStr, NumberStyles.Any, CultureInfo.InvariantCulture, out double emu) && emu >= 0)
                return Math.Clamp(emu / EmuPerDip, 0, 64);
            return fallback;
        }

        private static bool IsValidHex(string? hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return false;
            string s = hex.Trim().TrimStart('#');
            if (s.Length != 6) return false;
            foreach (char c in s)
            {
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                    return false;
            }
            return true;
        }

        private static bool IsDarkHexColor(string hex)
        {
            string s = hex.Trim().TrimStart('#');
            if (s.Length == 6 &&
                byte.TryParse(s.AsSpan(0, 2), NumberStyles.HexNumber, null, out byte r) &&
                byte.TryParse(s.AsSpan(2, 2), NumberStyles.HexNumber, null, out byte g) &&
                byte.TryParse(s.AsSpan(4, 2), NumberStyles.HexNumber, null, out byte b))
            {
                double lum = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
                return lum < 0.45;
            }
            return false;
        }

        #endregion
    }
}
