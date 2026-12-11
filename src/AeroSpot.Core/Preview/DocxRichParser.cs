using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using AeroSpot.Core.Logging;

namespace AeroSpot.Core.Preview
{
    public static class DocxRichParser
    {
        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        private static readonly XNamespace Wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
        private static readonly XNamespace Pic = "http://schemas.openxmlformats.org/drawingml/2006/picture";
        private static readonly XNamespace PkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";

        private const int MaxCumulativeMediaBytes = 20 * 1024 * 1024;
        private const int MaxBlocks = 8000;

        public static DocxRichDocument? Parse(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return null;
            }

            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var zip = new ZipArchive(fs, ZipArchiveMode.Read);

                var docEntry = zip.GetEntry("word/document.xml");
                if (docEntry == null)
                {
                    return null;
                }

                var theme = ParseTheme(zip);
                var styles = ParseStyles(zip, theme);
                var numbering = ParseNumbering(zip);
                var mediaMap = ParseMediaRelationships(zip);
                var (headerText, footerText) = ParseHeaderFooter(zip);

                using var docStream = docEntry.Open();
                var xDoc = XDocument.Load(docStream);
                var body = xDoc.Root?.Element(W + "body");
                if (body == null)
                {
                    return null;
                }

                var result = new DocxRichDocument
                {
                    Title = Path.GetFileName(filePath),
                    PageSettings = ParsePageSettings(body),
                    HeaderText = headerText,
                    FooterText = footerText
                };

                var numberingCounters = new Dictionary<(string numId, int ilvl), int>();
                int wordCount = 0;
                int paraCount = 0;

                foreach (var element in UnwrapBodyElements(body))
                {
                    if (result.Blocks.Count >= MaxBlocks) break;

                    if (element.Name == W + "p")
                    {
                        var para = ParseParagraph(element, styles, theme, numbering, numberingCounters, mediaMap, ref wordCount);
                        if (para != null)
                        {
                            result.Blocks.Add(para);
                            if (para.Inlines.Count > 0) paraCount++;
                        }
                    }
                    else if (element.Name == W + "tbl")
                    {
                        var table = ParseTable(element, styles, theme, numbering, numberingCounters, mediaMap, ref wordCount, ref paraCount);
                        if (table != null && table.Rows.Count > 0)
                        {
                            result.Blocks.Add(table);
                        }
                    }
                }

                result.WordCount = wordCount;
                result.ParagraphCount = paraCount;
                return result;
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"DocxRichParser: Errore parsing {filePath}: {ex.Message}");
                return null;
            }
        }

        private static IEnumerable<XElement> UnwrapBodyElements(XElement container)
        {
            foreach (var child in container.Elements())
            {
                if (child.Name == W + "sdt")
                {
                    var sdtContent = child.Element(W + "sdtContent");
                    if (sdtContent != null)
                    {
                        foreach (var inner in UnwrapBodyElements(sdtContent))
                        {
                            yield return inner;
                        }
                    }
                }
                else if (child.Name == W + "p" || child.Name == W + "tbl")
                {
                    yield return child;
                }
            }
        }

        #region Theme & Styles

        private sealed class ThemeInfo
        {
            public string MajorFont { get; set; } = "Calibri Light";
            public string MinorFont { get; set; } = "Calibri";
            public Dictionary<string, string> Colors { get; } = new(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class StyleProps
        {
            public string? BasedOn { get; set; }
            public string? FontFamily { get; set; }
            public double? FontSizePt { get; set; }
            public bool? Bold { get; set; }
            public bool? Italic { get; set; }
            public bool? Underline { get; set; }
            public bool? Strikethrough { get; set; }
            public bool? Superscript { get; set; }
            public bool? Subscript { get; set; }
            public string? ColorHex { get; set; }
            public string? HighlightHex { get; set; }

            public DocxTextAlignment? Alignment { get; set; }
            public double? SpacingBeforePt { get; set; }
            public double? SpacingAfterPt { get; set; }
            public double? LineSpacingMultiple { get; set; }
            public double? IndentLeftPt { get; set; }
            public double? IndentFirstLinePt { get; set; }
            public bool? PageBreakBefore { get; set; }
            public string? ShadingHex { get; set; }
            public string? BottomBorderHex { get; set; }
            public string? NumId { get; set; }
            public int? NumLevel { get; set; }
        }

        private sealed class StylesInfo
        {
            public StyleProps DocDefault { get; } = new();
            public Dictionary<string, StyleProps> ById { get; } = new(StringComparer.OrdinalIgnoreCase);
            public string? DefaultParagraphStyleId { get; set; }
        }

        private static ThemeInfo ParseTheme(ZipArchive zip)
        {
            var theme = new ThemeInfo();
            var entry = zip.GetEntry("word/theme/theme1.xml");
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
                        if (IsValidHexColor(hex))
                        {
                            theme.Colors[el.Name.LocalName] = hex!.ToUpperInvariant();
                        }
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

        private static StylesInfo ParseStyles(ZipArchive zip, ThemeInfo theme)
        {
            var info = new StylesInfo();
            info.DocDefault.FontFamily = theme.MinorFont;
            info.DocDefault.FontSizePt = 11.0;
            info.DocDefault.SpacingAfterPt = 6.0;

            var entry = zip.GetEntry("word/styles.xml");
            if (entry == null) return info;

            try
            {
                using var s = entry.Open();
                var xDoc = XDocument.Load(s);
                var root = xDoc.Root;
                if (root == null) return info;

                var docDefaults = root.Element(W + "docDefaults");
                if (docDefaults != null)
                {
                    var rPrDef = docDefaults.Element(W + "rPrDefault")?.Element(W + "rPr");
                    if (rPrDef != null) ExtractRunProps(rPrDef, info.DocDefault, theme);

                    var pPrDef = docDefaults.Element(W + "pPrDefault")?.Element(W + "pPr");
                    if (pPrDef != null) ExtractParaProps(pPrDef, info.DocDefault, theme);
                }

                foreach (var styleEl in root.Elements(W + "style"))
                {
                    string? styleId = styleEl.Attribute(W + "styleId")?.Value;
                    if (string.IsNullOrWhiteSpace(styleId)) continue;

                    string? type = styleEl.Attribute(W + "type")?.Value;
                    bool isDef = styleEl.Attribute(W + "default")?.Value is "1" or "true";
                    if (isDef && string.Equals(type, "paragraph", StringComparison.OrdinalIgnoreCase))
                    {
                        info.DefaultParagraphStyleId = styleId;
                    }

                    var sp = new StyleProps
                    {
                        BasedOn = styleEl.Element(W + "basedOn")?.Attribute(W + "val")?.Value
                    };

                    var pPr = styleEl.Element(W + "pPr");
                    if (pPr != null) ExtractParaProps(pPr, sp, theme);

                    var rPr = styleEl.Element(W + "rPr");
                    if (rPr != null) ExtractRunProps(rPr, sp, theme);

                    info.ById[styleId] = sp;
                }
            }
            catch { }

            return info;
        }

        private static StyleProps ResolveStyleChain(StylesInfo styles, string? styleId)
        {
            var resolved = new StyleProps();
            ApplyStyleInto(styles.DocDefault, resolved);

            string? targetId = !string.IsNullOrWhiteSpace(styleId) ? styleId : styles.DefaultParagraphStyleId;
            if (string.IsNullOrWhiteSpace(targetId)) return resolved;

            var stack = new List<StyleProps>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? currId = targetId;

            while (!string.IsNullOrWhiteSpace(currId) && visited.Add(currId) && styles.ById.TryGetValue(currId, out var sp))
            {
                stack.Add(sp);
                currId = sp.BasedOn;
            }

            for (int i = stack.Count - 1; i >= 0; i--)
            {
                ApplyStyleInto(stack[i], resolved);
            }

            return resolved;
        }

        private static void ApplyStyleInto(StyleProps src, StyleProps dst)
        {
            if (src.FontFamily != null) dst.FontFamily = src.FontFamily;
            if (src.FontSizePt.HasValue) dst.FontSizePt = src.FontSizePt;
            if (src.Bold.HasValue) dst.Bold = src.Bold;
            if (src.Italic.HasValue) dst.Italic = src.Italic;
            if (src.Underline.HasValue) dst.Underline = src.Underline;
            if (src.Strikethrough.HasValue) dst.Strikethrough = src.Strikethrough;
            if (src.Superscript.HasValue) dst.Superscript = src.Superscript;
            if (src.Subscript.HasValue) dst.Subscript = src.Subscript;
            if (src.ColorHex != null) dst.ColorHex = src.ColorHex;
            if (src.HighlightHex != null) dst.HighlightHex = src.HighlightHex;

            if (src.Alignment.HasValue) dst.Alignment = src.Alignment;
            if (src.SpacingBeforePt.HasValue) dst.SpacingBeforePt = src.SpacingBeforePt;
            if (src.SpacingAfterPt.HasValue) dst.SpacingAfterPt = src.SpacingAfterPt;
            if (src.LineSpacingMultiple.HasValue) dst.LineSpacingMultiple = src.LineSpacingMultiple;
            if (src.IndentLeftPt.HasValue) dst.IndentLeftPt = src.IndentLeftPt;
            if (src.IndentFirstLinePt.HasValue) dst.IndentFirstLinePt = src.IndentFirstLinePt;
            if (src.PageBreakBefore.HasValue) dst.PageBreakBefore = src.PageBreakBefore;
            if (src.ShadingHex != null) dst.ShadingHex = src.ShadingHex;
            if (src.BottomBorderHex != null) dst.BottomBorderHex = src.BottomBorderHex;
            if (src.NumId != null) dst.NumId = src.NumId;
            if (src.NumLevel.HasValue) dst.NumLevel = src.NumLevel;
        }

        private static void ExtractRunProps(XElement rPr, StyleProps target, ThemeInfo theme)
        {
            var rFonts = rPr.Element(W + "rFonts");
            if (rFonts != null)
            {
                string? themeFont = rFonts.Attribute(W + "asciiTheme")?.Value ?? rFonts.Attribute(W + "hAnsiTheme")?.Value;
                if (!string.IsNullOrEmpty(themeFont))
                {
                    target.FontFamily = themeFont.StartsWith("major", StringComparison.OrdinalIgnoreCase)
                        ? theme.MajorFont
                        : theme.MinorFont;
                }
                else
                {
                    string? directFont = rFonts.Attribute(W + "ascii")?.Value ?? rFonts.Attribute(W + "hAnsi")?.Value;
                    if (!string.IsNullOrWhiteSpace(directFont))
                    {
                        target.FontFamily = directFont;
                    }
                }
            }

            if (double.TryParse(rPr.Element(W + "sz")?.Attribute(W + "val")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double halfPts) && halfPts > 0)
            {
                target.FontSizePt = halfPts / 2.0;
            }

            if (TryReadBoolToggle(rPr.Element(W + "b"), out bool bold)) target.Bold = bold;
            if (TryReadBoolToggle(rPr.Element(W + "i"), out bool italic)) target.Italic = italic;
            if (TryReadBoolToggle(rPr.Element(W + "strike"), out bool strike)) target.Strikethrough = strike;

            var uEl = rPr.Element(W + "u");
            if (uEl != null)
            {
                string? uVal = uEl.Attribute(W + "val")?.Value;
                target.Underline = !string.Equals(uVal, "none", StringComparison.OrdinalIgnoreCase);
            }

            var vertEl = rPr.Element(W + "vertAlign")?.Attribute(W + "val")?.Value;
            if (string.Equals(vertEl, "superscript", StringComparison.OrdinalIgnoreCase))
            {
                target.Superscript = true;
                target.Subscript = false;
            }
            else if (string.Equals(vertEl, "subscript", StringComparison.OrdinalIgnoreCase))
            {
                target.Subscript = true;
                target.Superscript = false;
            }
            else if (string.Equals(vertEl, "baseline", StringComparison.OrdinalIgnoreCase))
            {
                target.Superscript = false;
                target.Subscript = false;
            }

            var colorEl = rPr.Element(W + "color");
            if (colorEl != null)
            {
                string? val = colorEl.Attribute(W + "val")?.Value;
                string? themeColor = colorEl.Attribute(W + "themeColor")?.Value;
                if (IsValidHexColor(val))
                {
                    target.ColorHex = val!.ToUpperInvariant();
                }
                else if (!string.IsNullOrEmpty(themeColor) && theme.Colors.TryGetValue(themeColor, out var resolvedColor))
                {
                    target.ColorHex = resolvedColor;
                }
                else if (string.Equals(val, "auto", StringComparison.OrdinalIgnoreCase))
                {
                    target.ColorHex = "111111";
                }
            }

            var hlVal = rPr.Element(W + "highlight")?.Attribute(W + "val")?.Value;
            if (!string.IsNullOrWhiteSpace(hlVal))
            {
                target.HighlightHex = MapHighlightColor(hlVal);
            }
        }

        private static void ExtractParaProps(XElement pPr, StyleProps target, ThemeInfo theme)
        {
            string? jc = pPr.Element(W + "jc")?.Attribute(W + "val")?.Value?.ToLowerInvariant();
            if (jc != null)
            {
                target.Alignment = jc switch
                {
                    "center" => DocxTextAlignment.Center,
                    "right" or "end" => DocxTextAlignment.Right,
                    "both" or "distribute" => DocxTextAlignment.Justify,
                    _ => DocxTextAlignment.Left
                };
            }

            var spacing = pPr.Element(W + "spacing");
            if (spacing != null)
            {
                if (double.TryParse(spacing.Attribute(W + "before")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double beforeTwips))
                    target.SpacingBeforePt = Math.Max(0, beforeTwips / 20.0);
                if (double.TryParse(spacing.Attribute(W + "after")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double afterTwips))
                    target.SpacingAfterPt = Math.Max(0, afterTwips / 20.0);

                string? lineRule = spacing.Attribute(W + "lineRule")?.Value;
                if (double.TryParse(spacing.Attribute(W + "line")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double lineVal) && lineVal > 0)
                {
                    if (string.IsNullOrEmpty(lineRule) || string.Equals(lineRule, "auto", StringComparison.OrdinalIgnoreCase))
                    {
                        target.LineSpacingMultiple = Math.Clamp(lineVal / 240.0, 0.9, 3.0);
                    }
                }
            }

            var ind = pPr.Element(W + "ind");
            if (ind != null)
            {
                if (double.TryParse(ind.Attribute(W + "left")?.Value ?? ind.Attribute(W + "start")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double leftTwips))
                    target.IndentLeftPt = Math.Max(0, leftTwips / 20.0);
                if (double.TryParse(ind.Attribute(W + "firstLine")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double firstTwips))
                    target.IndentFirstLinePt = firstTwips / 20.0;
                else if (double.TryParse(ind.Attribute(W + "hanging")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double hangTwips))
                    target.IndentFirstLinePt = -hangTwips / 20.0;
            }

            if (TryReadBoolToggle(pPr.Element(W + "pageBreakBefore"), out bool pbBefore))
            {
                target.PageBreakBefore = pbBefore;
            }

            var shd = pPr.Element(W + "shd");
            if (shd != null)
            {
                string? fill = shd.Attribute(W + "fill")?.Value;
                if (IsValidHexColor(fill))
                {
                    target.ShadingHex = fill!.ToUpperInvariant();
                }
            }

            var bottomBorder = pPr.Element(W + "pBdr")?.Element(W + "bottom");
            if (bottomBorder != null)
            {
                string? bVal = bottomBorder.Attribute(W + "val")?.Value;
                if (!string.Equals(bVal, "none", StringComparison.OrdinalIgnoreCase) && !string.Equals(bVal, "nil", StringComparison.OrdinalIgnoreCase))
                {
                    string? col = bottomBorder.Attribute(W + "color")?.Value;
                    target.BottomBorderHex = IsValidHexColor(col) ? col!.ToUpperInvariant() : "CBD5E1";
                }
            }

            var numPr = pPr.Element(W + "numPr");
            if (numPr != null)
            {
                string? numId = numPr.Element(W + "numId")?.Attribute(W + "val")?.Value;
                if (!string.IsNullOrWhiteSpace(numId)) target.NumId = numId;
                if (int.TryParse(numPr.Element(W + "ilvl")?.Attribute(W + "val")?.Value, out int ilvl))
                    target.NumLevel = ilvl;
            }
        }

        private static bool TryReadBoolToggle(XElement? el, out bool result)
        {
            result = false;
            if (el == null) return false;
            string? val = el.Attribute(W + "val")?.Value;
            if (string.IsNullOrEmpty(val))
            {
                result = true;
                return true;
            }
            result = val is "1" or "true" or "on";
            return true;
        }

        #endregion

        #region Numbering

        private sealed class NumberingLevelInfo
        {
            public string NumFmt { get; set; } = "bullet";
            public string LvlText { get; set; } = "•";
            public double IndentPt { get; set; } = 18.0;
            public int Start { get; set; } = 1;
        }

        private sealed class NumberingInfo
        {
            public Dictionary<string, string> NumToAbstract { get; } = new(StringComparer.OrdinalIgnoreCase);
            public Dictionary<(string abstractId, int ilvl), NumberingLevelInfo> Levels { get; } = new();
        }

        private static NumberingInfo ParseNumbering(ZipArchive zip)
        {
            var info = new NumberingInfo();
            var entry = zip.GetEntry("word/numbering.xml");
            if (entry == null) return info;

            try
            {
                using var s = entry.Open();
                var xDoc = XDocument.Load(s);
                var root = xDoc.Root;
                if (root == null) return info;

                foreach (var absEl in root.Elements(W + "abstractNum"))
                {
                    string? absId = absEl.Attribute(W + "abstractNumId")?.Value;
                    if (string.IsNullOrWhiteSpace(absId)) continue;

                    foreach (var lvlEl in absEl.Elements(W + "lvl"))
                    {
                        if (!int.TryParse(lvlEl.Attribute(W + "ilvl")?.Value, out int ilvl)) continue;
                        string numFmt = lvlEl.Element(W + "numFmt")?.Attribute(W + "val")?.Value ?? "bullet";
                        string lvlText = lvlEl.Element(W + "lvlText")?.Attribute(W + "val")?.Value ?? "•";
                        int start = int.TryParse(lvlEl.Element(W + "start")?.Attribute(W + "val")?.Value, out int st) ? st : 1;

                        double indentPt = 18.0 * (ilvl + 1);
                        if (double.TryParse(lvlEl.Element(W + "pPr")?.Element(W + "ind")?.Attribute(W + "left")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double leftTwips))
                        {
                            indentPt = Math.Max(0, leftTwips / 20.0);
                        }

                        info.Levels[(absId, ilvl)] = new NumberingLevelInfo
                        {
                            NumFmt = numFmt,
                            LvlText = lvlText,
                            IndentPt = indentPt,
                            Start = start
                        };
                    }
                }

                foreach (var numEl in root.Elements(W + "num"))
                {
                    string? numId = numEl.Attribute(W + "numId")?.Value;
                    string? absId = numEl.Element(W + "abstractNumId")?.Attribute(W + "val")?.Value;
                    if (!string.IsNullOrWhiteSpace(numId) && !string.IsNullOrWhiteSpace(absId))
                    {
                        info.NumToAbstract[numId] = absId;
                    }
                }
            }
            catch { }

            return info;
        }

        private static (string prefix, double indentPt) FormatListPrefix(
            NumberingInfo numbering,
            Dictionary<(string numId, int ilvl), int> counters,
            string numId,
            int ilvl)
        {
            if (numId == "0") return ("", 0);

            if (numbering.NumToAbstract.TryGetValue(numId, out var absId) &&
                numbering.Levels.TryGetValue((absId, ilvl), out var lvl))
            {
                if (string.Equals(lvl.NumFmt, "bullet", StringComparison.OrdinalIgnoreCase))
                {
                    string bullet = ilvl switch
                    {
                        0 => "•",
                        1 => "◦",
                        _ => "▪"
                    };
                    return ($"{bullet}  ", lvl.IndentPt);
                }

                var key = (numId, ilvl);
                int count = counters.TryGetValue(key, out int prev) ? prev + 1 : lvl.Start;
                counters[key] = count;

                // Reset deeper levels
                var deeperKeys = counters.Keys.Where(k => k.numId == numId && k.ilvl > ilvl).ToList();
                foreach (var dk in deeperKeys) counters.Remove(dk);

                string formattedNum = FormatCounter(count, lvl.NumFmt);
                return ($"{formattedNum}.  ", lvl.IndentPt);
            }

            return ("•  ", 18.0 * (ilvl + 1));
        }

        private static string FormatCounter(int n, string numFmt) => numFmt.ToLowerInvariant() switch
        {
            "lowerletter" => ((char)('a' + ((n - 1) % 26))).ToString(),
            "upperletter" => ((char)('A' + ((n - 1) % 26))).ToString(),
            "lowerroman" => ToRoman(n).ToLowerInvariant(),
            "upperroman" => ToRoman(n),
            _ => n.ToString(CultureInfo.InvariantCulture)
        };

        private static string ToRoman(int number)
        {
            if (number <= 0 || number > 3999) return number.ToString(CultureInfo.InvariantCulture);
            (int val, string sym)[] map =
            {
                (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"),
                (100, "C"), (90, "XC"), (50, "L"), (40, "XL"),
                (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I")
            };
            var sb = new StringBuilder();
            foreach (var (val, sym) in map)
            {
                while (number >= val)
                {
                    sb.Append(sym);
                    number -= val;
                }
            }
            return sb.ToString();
        }

        #endregion

        #region Media & Header/Footer

        private static Dictionary<string, byte[]> ParseMediaRelationships(ZipArchive zip)
        {
            var media = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var relsEntry = zip.GetEntry("word/_rels/document.xml.rels");
            if (relsEntry == null) return media;

            try
            {
                using var s = relsEntry.Open();
                var xDoc = XDocument.Load(s);
                long totalBytes = 0;

                foreach (var rel in xDoc.Root?.Elements(PkgRel + "Relationship") ?? Enumerable.Empty<XElement>())
                {
                    string? id = rel.Attribute("Id")?.Value;
                    string? target = rel.Attribute("Target")?.Value;
                    string? type = rel.Attribute("Type")?.Value;
                    if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(target)) continue;
                    if (type == null || !type.EndsWith("/image", StringComparison.OrdinalIgnoreCase)) continue;

                    string normalizedTarget = target.Replace('\\', '/').TrimStart('/');
                    if (!normalizedTarget.StartsWith("word/", StringComparison.OrdinalIgnoreCase))
                    {
                        normalizedTarget = "word/" + normalizedTarget.TrimStart('.', '/');
                    }

                    string ext = Path.GetExtension(normalizedTarget).ToLowerInvariant();
                    if (ext is not (".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" or ".tif" or ".tiff"))
                    {
                        continue; // WPF BitmapImage non decodifica EMF/WMF nativamente
                    }

                    var imgEntry = zip.GetEntry(normalizedTarget);
                    if (imgEntry == null || imgEntry.Length <= 0 || imgEntry.Length > 8 * 1024 * 1024) continue;
                    if (totalBytes + imgEntry.Length > MaxCumulativeMediaBytes) continue;

                    using var imgStream = imgEntry.Open();
                    using var ms = new MemoryStream((int)imgEntry.Length);
                    imgStream.CopyTo(ms);
                    var bytes = ms.ToArray();
                    media[id] = bytes;
                    totalBytes += bytes.Length;
                }
            }
            catch { }

            return media;
        }

        private static (string? header, string? footer) ParseHeaderFooter(ZipArchive zip)
        {
            static string? ExtractPartText(ZipArchive z, string prefix)
            {
                var entry = z.Entries
                    .Where(e => e.FullName.StartsWith($"word/{prefix}", StringComparison.OrdinalIgnoreCase) &&
                                e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
                if (entry == null) return null;

                try
                {
                    using var s = entry.Open();
                    var xDoc = XDocument.Load(s);
                    var texts = xDoc.Descendants(W + "t").Select(t => t.Value).Where(v => !string.IsNullOrEmpty(v));
                    string joined = string.Join(" ", texts).Trim();
                    if (string.IsNullOrWhiteSpace(joined)) return null;
                    return joined.Length > 120 ? joined[..120] + "…" : joined;
                }
                catch
                {
                    return null;
                }
            }

            return (ExtractPartText(zip, "header"), ExtractPartText(zip, "footer"));
        }

        #endregion

        #region Paragraphs, Tables & PageSettings

        private static DocxPageSettings ParsePageSettings(XElement body)
        {
            var settings = new DocxPageSettings();
            var sectPr = body.Elements(W + "sectPr").LastOrDefault()
                      ?? body.Elements(W + "p").Select(p => p.Element(W + "pPr")?.Element(W + "sectPr")).LastOrDefault(s => s != null);
            if (sectPr == null) return settings;

            var pgSz = sectPr.Element(W + "pgSz");
            if (pgSz != null)
            {
                if (double.TryParse(pgSz.Attribute(W + "w")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double wTwips) && wTwips > 1440)
                    settings.WidthDip = wTwips / 15.0;
                if (double.TryParse(pgSz.Attribute(W + "h")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double hTwips) && hTwips > 1440)
                    settings.HeightDip = hTwips / 15.0;

                string? orient = pgSz.Attribute(W + "orient")?.Value;
                settings.IsLandscape = string.Equals(orient, "landscape", StringComparison.OrdinalIgnoreCase) || settings.WidthDip > settings.HeightDip;
            }

            var pgMar = sectPr.Element(W + "pgMar");
            if (pgMar != null)
            {
                if (double.TryParse(pgMar.Attribute(W + "top")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double topT) && topT >= 0)
                    settings.MarginTopDip = Math.Clamp(topT / 15.0, 16, 220);
                if (double.TryParse(pgMar.Attribute(W + "right")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double rightT) && rightT >= 0)
                    settings.MarginRightDip = Math.Clamp(rightT / 15.0, 16, 220);
                if (double.TryParse(pgMar.Attribute(W + "bottom")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double bottomT) && bottomT >= 0)
                    settings.MarginBottomDip = Math.Clamp(bottomT / 15.0, 16, 220);
                if (double.TryParse(pgMar.Attribute(W + "left")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double leftT) && leftT >= 0)
                    settings.MarginLeftDip = Math.Clamp(leftT / 15.0, 16, 220);
            }

            return settings;
        }

        private static DocxParagraph? ParseParagraph(
            XElement paraEl,
            StylesInfo styles,
            ThemeInfo theme,
            NumberingInfo numbering,
            Dictionary<(string numId, int ilvl), int> counters,
            Dictionary<string, byte[]> mediaMap,
            ref int wordCount)
        {
            var pPr = paraEl.Element(W + "pPr");
            string? styleId = pPr?.Element(W + "pStyle")?.Attribute(W + "val")?.Value;
            var paraProps = ResolveStyleChain(styles, styleId);
            if (pPr != null) ExtractParaProps(pPr, paraProps, theme);

            var pRPr = pPr?.Element(W + "rPr");
            if (pRPr != null) ExtractRunProps(pRPr, paraProps, theme);

            var para = new DocxParagraph
            {
                Alignment = paraProps.Alignment ?? DocxTextAlignment.Left,
                SpacingBeforePt = paraProps.SpacingBeforePt ?? 0,
                SpacingAfterPt = paraProps.SpacingAfterPt ?? 6.0,
                LineSpacingMultiple = paraProps.LineSpacingMultiple,
                IndentLeftPt = paraProps.IndentLeftPt ?? 0,
                IndentFirstLinePt = paraProps.IndentFirstLinePt ?? 0,
                PageBreakBefore = paraProps.PageBreakBefore ?? false,
                ShadingHex = paraProps.ShadingHex,
                BottomBorderHex = paraProps.BottomBorderHex,
                DefaultFontFamily = paraProps.FontFamily,
                DefaultFontSizePt = paraProps.FontSizePt
            };

            if (!string.IsNullOrEmpty(paraProps.NumId) && paraProps.NumId != "0")
            {
                var (prefix, listIndent) = FormatListPrefix(numbering, counters, paraProps.NumId, paraProps.NumLevel ?? 0);
                para.ListPrefix = prefix;
                if (para.IndentLeftPt <= 0) para.ListIndentPt = listIndent;
            }

            foreach (var child in paraEl.Elements())
            {
                if (child.Name == W + "r")
                {
                    AppendRunInlines(child, paraProps, styles, theme, mediaMap, para, ref wordCount);
                }
                else if (child.Name == W + "hyperlink")
                {
                    foreach (var subRun in child.Elements(W + "r"))
                    {
                        var linkProps = new StyleProps();
                        ApplyStyleInto(paraProps, linkProps);
                        linkProps.ColorHex ??= "0284C7";
                        if (linkProps.ColorHex == "111111") linkProps.ColorHex = "0284C7";
                        linkProps.Underline ??= true;
                        AppendRunInlines(subRun, linkProps, styles, theme, mediaMap, para, ref wordCount);
                    }
                }
            }

            return para;
        }

        private static void AppendRunInlines(
            XElement runEl,
            StyleProps baseProps,
            StylesInfo styles,
            ThemeInfo theme,
            Dictionary<string, byte[]> mediaMap,
            DocxParagraph targetPara,
            ref int wordCount)
        {
            var runProps = new StyleProps();
            ApplyStyleInto(baseProps, runProps);

            var rPr = runEl.Element(W + "rPr");
            if (rPr != null)
            {
                string? charStyleId = rPr.Element(W + "rStyle")?.Attribute(W + "val")?.Value;
                if (!string.IsNullOrWhiteSpace(charStyleId) && styles.ById.ContainsKey(charStyleId))
                {
                    var charResolved = ResolveStyleChain(styles, charStyleId);
                    ApplyStyleInto(charResolved, runProps);
                }
                ExtractRunProps(rPr, runProps, theme);
            }

            foreach (var child in runEl.Elements())
            {
                if (child.Name == W + "t" || child.Name == W + "delText")
                {
                    string txt = child.Value;
                    if (!string.IsNullOrEmpty(txt))
                    {
                        wordCount += txt.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
                        targetPara.Inlines.Add(CreateRun(txt, runProps));
                    }
                }
                else if (child.Name == W + "br")
                {
                    string? brType = child.Attribute(W + "type")?.Value;
                    if (string.Equals(brType, "page", StringComparison.OrdinalIgnoreCase))
                    {
                        targetPara.PageBreakBefore = targetPara.Inlines.Count == 0 || targetPara.PageBreakBefore;
                        if (targetPara.Inlines.Count > 0)
                        {
                            targetPara.Inlines.Add(new DocxRun { IsLineBreak = true });
                        }
                    }
                    else
                    {
                        targetPara.Inlines.Add(new DocxRun { IsLineBreak = true });
                    }
                }
                else if (child.Name == W + "tab")
                {
                    targetPara.Inlines.Add(new DocxRun { IsTab = true, Text = "    ", FontFamily = runProps.FontFamily, FontSizePt = runProps.FontSizePt });
                }
                else if (child.Name == W + "drawing")
                {
                    var blip = child.Descendants(A + "blip").FirstOrDefault();
                    string? rId = blip?.Attribute(R + "embed")?.Value;
                    if (!string.IsNullOrWhiteSpace(rId) && mediaMap.TryGetValue(rId, out var imgBytes))
                    {
                        double wDip = 240;
                        double hDip = 160;
                        var extent = child.Descendants(Wp + "extent").FirstOrDefault()
                                  ?? child.Descendants(A + "ext").FirstOrDefault();
                        if (extent != null)
                        {
                            if (double.TryParse(extent.Attribute("cx")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double cx) && cx > 0)
                                wDip = cx / 9525.0;
                            if (double.TryParse(extent.Attribute("cy")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double cy) && cy > 0)
                                hDip = cy / 9525.0;
                        }
                        targetPara.Inlines.Add(new DocxImage
                        {
                            ImageBytes = imgBytes,
                            WidthDip = Math.Clamp(wDip, 12, 1200),
                            HeightDip = Math.Clamp(hDip, 12, 1400)
                        });
                    }
                }
            }
        }

        private static DocxRun CreateRun(string text, StyleProps p) => new()
        {
            Text = text,
            FontFamily = p.FontFamily,
            FontSizePt = p.FontSizePt,
            Bold = p.Bold ?? false,
            Italic = p.Italic ?? false,
            Underline = p.Underline ?? false,
            Strikethrough = p.Strikethrough ?? false,
            Superscript = p.Superscript ?? false,
            Subscript = p.Subscript ?? false,
            ColorHex = p.ColorHex,
            HighlightHex = p.HighlightHex
        };

        private static DocxTable? ParseTable(
            XElement tblEl,
            StylesInfo styles,
            ThemeInfo theme,
            NumberingInfo numbering,
            Dictionary<(string numId, int ilvl), int> counters,
            Dictionary<string, byte[]> mediaMap,
            ref int wordCount,
            ref int paraCount)
        {
            var table = new DocxTable();

            var tblBorders = tblEl.Element(W + "tblPr")?.Element(W + "tblBorders");
            if (tblBorders != null)
            {
                var insideH = tblBorders.Element(W + "insideH") ?? tblBorders.Element(W + "top");
                string? bVal = insideH?.Attribute(W + "val")?.Value;
                if (string.Equals(bVal, "none", StringComparison.OrdinalIgnoreCase) || string.Equals(bVal, "nil", StringComparison.OrdinalIgnoreCase))
                {
                    table.DefaultBorderThicknessPt = 0;
                    table.DefaultBorderHex = null;
                }
                else
                {
                    string? col = insideH?.Attribute(W + "color")?.Value;
                    if (IsValidHexColor(col)) table.DefaultBorderHex = col!.ToUpperInvariant();
                }
            }

            var grid = tblEl.Element(W + "tblGrid");
            if (grid != null)
            {
                foreach (var col in grid.Elements(W + "gridCol"))
                {
                    if (double.TryParse(col.Attribute(W + "w")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double wTwips) && wTwips > 0)
                    {
                        table.ColumnWidthsDip.Add(wTwips / 15.0);
                    }
                }
            }

            foreach (var trEl in tblEl.Elements(W + "tr"))
            {
                var row = new DocxTableRow
                {
                    IsHeader = trEl.Element(W + "trPr")?.Element(W + "tblHeader") != null
                };

                foreach (var tcEl in trEl.Elements(W + "tc"))
                {
                    var tcPr = tcEl.Element(W + "tcPr");
                    int gridSpan = int.TryParse(tcPr?.Element(W + "gridSpan")?.Attribute(W + "val")?.Value, out int gs) && gs > 1 ? gs : 1;

                    var vMerge = tcPr?.Element(W + "vMerge");
                    bool vContinue = vMerge != null && !string.Equals(vMerge.Attribute(W + "val")?.Value, "restart", StringComparison.OrdinalIgnoreCase);

                    string? shdFill = tcPr?.Element(W + "shd")?.Attribute(W + "fill")?.Value;
                    double? cellWidthDip = double.TryParse(tcPr?.Element(W + "tcW")?.Attribute(W + "w")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double cwTwips) && cwTwips > 0
                        ? cwTwips / 15.0
                        : null;

                    var cell = new DocxTableCell
                    {
                        GridSpan = gridSpan,
                        IsVerticallyMergedContinue = vContinue,
                        ShadingHex = IsValidHexColor(shdFill) ? shdFill!.ToUpperInvariant() : null,
                        WidthDip = cellWidthDip
                    };

                    foreach (var cellChild in UnwrapBodyElements(tcEl))
                    {
                        if (cellChild.Name == W + "p")
                        {
                            var p = ParseParagraph(cellChild, styles, theme, numbering, counters, mediaMap, ref wordCount);
                            if (p != null)
                            {
                                p.SpacingAfterPt = Math.Min(p.SpacingAfterPt, 3.0);
                                cell.Blocks.Add(p);
                                if (p.Inlines.Count > 0) paraCount++;
                            }
                        }
                    }

                    row.Cells.Add(cell);
                }

                if (row.Cells.Count > 0)
                {
                    table.Rows.Add(row);
                }
            }

            return table;
        }

        private static bool IsValidHexColor(string? val)
        {
            if (string.IsNullOrWhiteSpace(val) || string.Equals(val, "auto", StringComparison.OrdinalIgnoreCase))
                return false;
            val = val.Trim().TrimStart('#');
            if (val.Length != 6) return false;
            foreach (char c in val)
            {
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex) return false;
            }
            return true;
        }

        private static string? MapHighlightColor(string name) => name.ToLowerInvariant() switch
        {
            "yellow" => "FEF08A",
            "green" => "BBF7D0",
            "cyan" => "A5F3FC",
            "magenta" => "F5D0FE",
            "blue" => "BFDBFE",
            "red" => "FECACA",
            "darkblue" => "1E3A8A",
            "darkcyan" => "155E75",
            "darkgreen" => "166534",
            "darkmagenta" => "701A75",
            "darkred" => "991B1B",
            "darkyellow" => "CA8A04",
            "darkgray" => "64748B",
            "lightgray" => "E2E8F0",
            "black" => "111827",
            _ => null
        };

        #endregion
    }
}
