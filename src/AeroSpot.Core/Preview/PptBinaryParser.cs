using System;
using System.Collections.Generic;
using System.Text;

namespace AeroSpot.Core.Preview
{
    /// <summary>
    /// Parser nativo pure-C# read-only per presentazioni binarie legacy (.ppt, .pps, .pot)
    /// basato su OLE2 Compound File + MS-PPT / OfficeArt Escher record stream.
    /// Zero dipendenze esterne e zero processi COM Office.
    /// </summary>
    public static class PptBinaryParser
    {
        private const int MaxTotalImageBytes = 25 * 1024 * 1024;
        private const double MasterUnitsToDip = 1.0 / 6.0; // 1 Master Unit = 1/576 in -> /6 = 1/96 in (WPF DIP)

        // MS-PPT Record Types
        private const ushort RtDocument = 0x03E8;
        private const ushort RtDocumentAtom = 0x03E9;
        private const ushort RtEnvironment = 0x03F2;
        private const ushort RtSlide = 0x03EE;
        private const ushort RtSlideAtom = 0x03EF;
        private const ushort RtMainMaster = 0x03F8;
        private const ushort RtSlidePersistAtom = 0x03F3;
        private const ushort RtDrawingGroup = 0x040B;
        private const ushort RtDrawing = 0x040C;
        private const ushort RtFontCollection = 0x07D5;
        private const ushort RtColorSchemeAtom = 0x07F0;
        private const ushort RtOePlaceholderAtom = 0x0BC3;
        private const ushort RtOutlineTextRefAtom = 0x0F9E;
        private const ushort RtTextHeaderAtom = 0x0F9F;
        private const ushort RtTextCharsAtom = 0x0FA0;
        private const ushort RtStyleTextPropAtom = 0x0FA1;
        private const ushort RtTextBytesAtom = 0x0FA8;
        private const ushort RtFontEntityAtom = 0x0FB7;
        private const ushort RtSlideListWithText = 0x0FF0;
        private const ushort RtUserEditAtom = 0x0FF5;
        private const ushort RtCurrentUserAtom = 0x0FF6;
        private const ushort RtPersistDirectoryAtom = 0x1772;

        // MS-ODRAW (Escher) Record Types
        private const ushort RtDggContainer = 0xF000;
        private const ushort RtBStoreContainer = 0xF001;
        private const ushort RtDgContainer = 0xF002;
        private const ushort RtSpgrContainer = 0xF003;
        private const ushort RtSpContainer = 0xF004;
        private const ushort RtFbse = 0xF007;
        private const ushort RtSpgr = 0xF009;
        private const ushort RtSp = 0xF00A;
        private const ushort RtOpt = 0xF00B;
        private const ushort RtTextbox = 0xF00C;
        private const ushort RtClientTextbox = 0xF00D;
        private const ushort RtChildAnchor = 0xF00F;
        private const ushort RtClientAnchor = 0xF010;
        private const ushort RtClientData = 0xF011;
        private const ushort RtTertiaryOpt = 0xF122;

        private const ushort BlipJpeg1 = 0xF01D;
        private const ushort BlipPng = 0xF01E;
        private const ushort BlipDib = 0xF01F;
        private const ushort BlipTiff = 0xF029;
        private const ushort BlipJpeg2 = 0xF02A;

        private static readonly char[] Cp1252HighChars =
        {
            '\u20AC', '\uFFFD', '\u201A', '\u0192', '\u201E', '\u2026', '\u2020', '\u2021',
            '\u02C6', '\u2030', '\u0160', '\u2039', '\u0152', '\uFFFD', '\u017D', '\uFFFD',
            '\uFFFD', '\u2018', '\u2019', '\u201C', '\u201D', '\u2022', '\u2013', '\u2014',
            '\u02DC', '\u2122', '\u0161', '\u203A', '\u0153', '\uFFFD', '\u017E', '\u0178'
        };

        private readonly struct PptRecord
        {
            public readonly ushort Instance;
            public readonly ushort Type;
            public readonly bool IsContainer;
            public readonly int Offset;      // byte offset in stream where header starts
            public readonly int DataOffset;  // Offset + 8
            public readonly int DataLength;
            public int EndOffset => DataOffset + DataLength;

            public PptRecord(ushort instance, ushort type, bool isContainer, int offset, int dataOffset, int dataLength)
            {
                Instance = instance;
                Type = type;
                IsContainer = isContainer;
                Offset = offset;
                DataOffset = dataOffset;
                DataLength = dataLength;
            }
        }

        private sealed class RawTextBlock
        {
            public int TextType { get; set; } = 4; // 0=Title, 1=Body, 4=Other, 5=CenterBody, 6=CenterTitle
            public string Text { get; set; } = string.Empty;
            public byte[]? StylePropBytes { get; set; }
            public bool Consumed { get; set; }
        }

        private sealed class SlideListEntry
        {
            public uint PersistId { get; init; }
            public List<RawTextBlock> Texts { get; } = new();
        }

        private sealed class MasterVisualData
        {
            public string? BackgroundColorHex { get; set; }
            public byte[]? BackgroundImageBytes { get; set; }
            public string[]? ColorScheme { get; set; }
            public List<PptxElement> DecorativeElements { get; } = new();
        }

        private sealed class ParseContext
        {
            public required byte[] DocStream { get; init; }
            public byte[]? PicturesStream { get; init; }
            public List<byte[]?> Blips { get; } = new();
            public List<string> Fonts { get; } = new();
            public Dictionary<uint, int> PersistOffsets { get; } = new();
            public Dictionary<uint, MasterVisualData> Masters { get; } = new();
            public int RemainingImageBudget { get; set; } = MaxTotalImageBytes;
            public double SlideWidthDip { get; set; } = 960.0;
            public double SlideHeightDip { get; set; } = 720.0;
        }

        public static PptxRichDocument? Parse(string filePath)
        {
            try
            {
                using var cf = Ole2CompoundFile.Open(filePath);
                if (cf == null) return null;

                if (!cf.TryReadStream("PowerPoint Document", out byte[] docStream) || docStream.Length < 16)
                    return null;

                cf.TryReadStream("Current User", out byte[] currentUserStream);
                cf.TryReadStream("Pictures", out byte[] picturesStream);

                var ctx = new ParseContext
                {
                    DocStream = docStream,
                    PicturesStream = picturesStream.Length > 0 ? picturesStream : null
                };

                uint docPersistIdRef = 0;
                if (currentUserStream.Length >= 16)
                {
                    ReadPersistDirectories(currentUserStream, docStream, ctx.PersistOffsets, out docPersistIdRef);
                }

                // Trova DocumentContainer tramite persistId o scansione diretta
                PptRecord? docRecord = null;
                if (docPersistIdRef != 0 && ctx.PersistOffsets.TryGetValue(docPersistIdRef, out int docOff))
                {
                    if (TryReadRecord(docStream, docOff, docStream.Length, out var r) && r.Type == RtDocument)
                        docRecord = r;
                }

                if (!docRecord.HasValue)
                {
                    foreach (var r in EnumerateRecords(docStream, 0, docStream.Length))
                    {
                        if (r.Type == RtDocument)
                            docRecord = r; // L'ultimo DocumentContainer è il più recente in caso di incremental save
                    }
                }

                if (!docRecord.HasValue) return null;

                var slideEntries = new List<SlideListEntry>();
                var masterRefs = new List<uint>();

                foreach (var child in EnumerateRecords(docStream, docRecord.Value.DataOffset, docRecord.Value.EndOffset))
                {
                    switch (child.Type)
                    {
                        case RtDocumentAtom:
                            ParseDocumentAtom(docStream, child, ctx);
                            break;

                        case RtEnvironment:
                            ParseEnvironment(docStream, child, ctx);
                            break;

                        case RtDrawingGroup:
                            ParseDrawingGroup(docStream, child, ctx);
                            break;

                        case RtSlideListWithText:
                            if (child.Instance == 0) // Slides
                            {
                                ParseSlideListWithText(docStream, child, slideEntries);
                            }
                            else if (child.Instance == 1) // Master slides
                            {
                                foreach (var mc in EnumerateRecords(docStream, child.DataOffset, child.EndOffset))
                                {
                                    if (mc.Type == RtSlidePersistAtom && mc.DataLength >= 4)
                                    {
                                        uint pid = BitConverter.ToUInt32(docStream, mc.DataOffset);
                                        if (pid != 0) masterRefs.Add(pid);
                                    }
                                }
                            }
                            break;
                    }
                }

                // Se BStoreContainer non ha mappato nulla ma lo stream Pictures esiste, leggi sequenzialmente
                if (ctx.Blips.Count == 0 && ctx.PicturesStream != null)
                {
                    BuildSequentialPictureIndex(ctx);
                }

                // Parsa i MainMaster per colori di tema, sfondi ereditati e forme decorative
                foreach (uint mPid in masterRefs)
                {
                    if (ctx.PersistOffsets.TryGetValue(mPid, out int mOff) &&
                        TryReadRecord(docStream, mOff, docStream.Length, out var mRec) &&
                        (mRec.Type == RtMainMaster || mRec.Type == RtSlide))
                    {
                        uint slideId = FindMasterSlideId(mRec, docStream);
                        var master = ParseMasterContainer(ctx, mRec);
                        ctx.Masters[mPid] = master;
                        if (slideId != 0) ctx.Masters[slideId] = master;
                    }
                }

                var result = new PptxRichDocument
                {
                    Title = System.IO.Path.GetFileNameWithoutExtension(filePath),
                    SlideWidthDip = ctx.SlideWidthDip,
                    SlideHeightDip = ctx.SlideHeightDip
                };

                // Costruzione slide in ordine di presentazione
                if (slideEntries.Count > 0)
                {
                    for (int i = 0; i < slideEntries.Count; i++)
                    {
                        var entry = slideEntries[i];
                        if (ctx.PersistOffsets.TryGetValue(entry.PersistId, out int sOff) &&
                            TryReadRecord(docStream, sOff, docStream.Length, out var sRec) &&
                            sRec.Type == RtSlide)
                        {
                            result.Slides.Add(ParseSlideContainer(ctx, sRec, entry.Texts, i + 1));
                        }
                        else if (entry.Texts.Count > 0)
                        {
                            result.Slides.Add(BuildTextOnlyFallbackSlide(ctx, entry.Texts, i + 1));
                        }
                    }
                }

                // Fallback se CurrentUser/PersistDirectory era corrotto o vuoto: scansione diretta SlideContainer
                if (result.Slides.Count == 0)
                {
                    int idx = 1;
                    foreach (var top in EnumerateRecords(docStream, 0, docStream.Length))
                    {
                        if (top.Type == RtSlide)
                        {
                            result.Slides.Add(ParseSlideContainer(ctx, top, null, idx++));
                        }
                    }
                }

                return result.Slides.Count > 0 ? result : null;
            }
            catch
            {
                return null;
            }
        }

        private static uint FindMasterSlideId(PptRecord mRec, byte[] docStream)
        {
            foreach (var child in EnumerateRecords(docStream, mRec.DataOffset, mRec.EndOffset))
            {
                if (child.Type == RtSlideAtom && child.DataLength >= 24)
                {
                    // masterIdRef si trova a +20 nei SlideAtom normali; nei MainMaster la slidePersistId/masterIdRef puo coincidere con 0x80000000+
                    return BitConverter.ToUInt32(docStream, child.DataOffset + 20);
                }
            }
            return 0;
        }

        private static void ReadPersistDirectories(
            byte[] currentUserStream,
            byte[] docStream,
            Dictionary<uint, int> persistOffsets,
            out uint docPersistIdRef)
        {
            docPersistIdRef = 0;
            uint offsetToCurrentEdit = 0;

            foreach (var rec in EnumerateRecords(currentUserStream, 0, currentUserStream.Length))
            {
                if (rec.Type == RtCurrentUserAtom && rec.DataLength >= 12)
                {
                    offsetToCurrentEdit = BitConverter.ToUInt32(currentUserStream, rec.DataOffset + 8);
                    break;
                }
            }

            if (offsetToCurrentEdit == 0 && docStream.Length >= 8)
            {
                // Fallback: cerca l'ultimo UserEditAtom nello stream
                foreach (var rec in EnumerateRecords(docStream, 0, docStream.Length))
                {
                    if (rec.Type == RtUserEditAtom)
                        offsetToCurrentEdit = (uint)rec.Offset;
                }
            }

            uint editOffset = offsetToCurrentEdit;
            var visited = new HashSet<uint>();
            int safety = 0;

            while (editOffset > 0 && editOffset < docStream.Length && visited.Add(editOffset) && safety++ < 2048)
            {
                if (!TryReadRecord(docStream, (int)editOffset, docStream.Length, out var editRec) ||
                    editRec.Type != RtUserEditAtom ||
                    editRec.DataLength < 20)
                {
                    break;
                }

                uint offsetLastEdit = BitConverter.ToUInt32(docStream, editRec.DataOffset + 8);
                uint offsetPersistDir = BitConverter.ToUInt32(docStream, editRec.DataOffset + 12);
                uint docPid = BitConverter.ToUInt32(docStream, editRec.DataOffset + 16);
                if (docPersistIdRef == 0 && docPid != 0) docPersistIdRef = docPid;

                if (offsetPersistDir < docStream.Length &&
                    TryReadRecord(docStream, (int)offsetPersistDir, docStream.Length, out var pdaRec) &&
                    pdaRec.Type == RtPersistDirectoryAtom)
                {
                    int pos = pdaRec.DataOffset;
                    while (pos + 4 <= pdaRec.EndOffset)
                    {
                        uint hdr = BitConverter.ToUInt32(docStream, pos);
                        pos += 4;
                        uint persistId = hdr & 0xFFFFF;
                        uint count = (hdr >> 20) & 0xFFF;
                        for (uint k = 0; k < count && pos + 4 <= pdaRec.EndOffset; k++)
                        {
                            uint objOff = BitConverter.ToUInt32(docStream, pos);
                            pos += 4;
                            uint id = persistId + k;
                            // Le modifiche più recenti vengono visitate per prime -> mantieni il primo valore visto
                            if (!persistOffsets.ContainsKey(id) && objOff < docStream.Length)
                                persistOffsets[id] = (int)objOff;
                        }
                    }
                }

                editOffset = offsetLastEdit;
            }
        }

        private static void ParseDocumentAtom(byte[] docStream, PptRecord rec, ParseContext ctx)
        {
            if (rec.DataLength < 8) return;
            int slideW = BitConverter.ToInt32(docStream, rec.DataOffset);
            int slideH = BitConverter.ToInt32(docStream, rec.DataOffset + 4);
            if (slideW > 600 && slideW < 30000 && slideH > 600 && slideH < 30000)
            {
                ctx.SlideWidthDip = Math.Round(slideW * MasterUnitsToDip, 2);
                ctx.SlideHeightDip = Math.Round(slideH * MasterUnitsToDip, 2);
            }
        }

        private static void ParseEnvironment(byte[] docStream, PptRecord envRec, ParseContext ctx)
        {
            foreach (var child in EnumerateRecords(docStream, envRec.DataOffset, envRec.EndOffset))
            {
                if (child.Type == RtFontCollection)
                {
                    foreach (var fc in EnumerateRecords(docStream, child.DataOffset, child.EndOffset))
                    {
                        if (fc.Type == RtFontEntityAtom && fc.DataLength >= 64)
                        {
                            string fontName = Encoding.Unicode.GetString(docStream, fc.DataOffset, 64).Split('\0')[0].Trim();
                            ctx.Fonts.Add(string.IsNullOrEmpty(fontName) ? "Arial" : fontName);
                        }
                    }
                }
            }
        }

        private static void ParseDrawingGroup(byte[] docStream, PptRecord dgRec, ParseContext ctx)
        {
            foreach (var child in EnumerateRecords(docStream, dgRec.DataOffset, dgRec.EndOffset))
            {
                if (child.Type != RtDggContainer) continue;
                foreach (var dggChild in EnumerateRecords(docStream, child.DataOffset, child.EndOffset))
                {
                    if (dggChild.Type != RtBStoreContainer) continue;
                    foreach (var fbse in EnumerateRecords(docStream, dggChild.DataOffset, dggChild.EndOffset))
                    {
                        if (fbse.Type != RtFbse || fbse.DataLength < 36)
                        {
                            ctx.Blips.Add(null);
                            continue;
                        }

                        uint foDelay = BitConverter.ToUInt32(docStream, fbse.DataOffset + 28);
                        byte cbName = docStream[fbse.DataOffset + 33];
                        byte[]? img = null;

                        // 1. BLIP nello stream "Pictures" tramite foDelay
                        if (ctx.PicturesStream != null && foDelay < (uint)ctx.PicturesStream.Length)
                        {
                            if (TryReadRecord(ctx.PicturesStream, (int)foDelay, ctx.PicturesStream.Length, out var blipRec))
                            {
                                img = ExtractBlipImageBytes(ctx.PicturesStream, blipRec, ctx);
                            }
                        }

                        // 2. Eventuale BLIP inline dentro OfficeArtFBSE
                        int embeddedOff = fbse.DataOffset + 36 + cbName;
                        if (img == null && embeddedOff + 8 <= fbse.EndOffset)
                        {
                            if (TryReadRecord(docStream, embeddedOff, fbse.EndOffset, out var inlineBlip))
                            {
                                img = ExtractBlipImageBytes(docStream, inlineBlip, ctx);
                            }
                        }

                        ctx.Blips.Add(img);
                    }
                }
            }
        }

        private static void BuildSequentialPictureIndex(ParseContext ctx)
        {
            if (ctx.PicturesStream == null) return;
            foreach (var rec in EnumerateRecords(ctx.PicturesStream, 0, ctx.PicturesStream.Length))
            {
                ctx.Blips.Add(ExtractBlipImageBytes(ctx.PicturesStream, rec, ctx));
            }
        }

        private static byte[]? ExtractBlipImageBytes(byte[] stream, PptRecord rec, ParseContext ctx)
        {
            if (rec.DataLength <= 17) return null;
            if (ctx.RemainingImageBudget <= 0) return null;

            bool isJpeg = rec.Type == BlipJpeg1 || rec.Type == BlipJpeg2;
            bool isPng = rec.Type == BlipPng;
            bool isDib = rec.Type == BlipDib;
            bool isTiff = rec.Type == BlipTiff;

            if (!isJpeg && !isPng && !isDib && !isTiff) return null; // EMF/WMF/PICT ignorati mantenendo l'indice 1:1

            int uidSkip = (rec.Instance & 1) == 1 ? 33 : 17;
            if (isJpeg && !HasMagic(stream, rec.DataOffset + uidSkip, 0xFF, 0xD8))
            {
                if (HasMagic(stream, rec.DataOffset + 17, 0xFF, 0xD8)) uidSkip = 17;
                else if (HasMagic(stream, rec.DataOffset + 33, 0xFF, 0xD8)) uidSkip = 33;
            }
            else if (isPng && !HasMagic(stream, rec.DataOffset + uidSkip, 0x89, 0x50))
            {
                if (HasMagic(stream, rec.DataOffset + 17, 0x89, 0x50)) uidSkip = 17;
                else if (HasMagic(stream, rec.DataOffset + 33, 0x89, 0x50)) uidSkip = 33;
            }

            if (uidSkip >= rec.DataLength) return null;
            int payloadLen = rec.DataLength - uidSkip;
            if (payloadLen <= 0 || payloadLen > ctx.RemainingImageBudget) return null;

            if (isDib)
            {
                byte[]? bmp = WrapDibAsBmp(stream, rec.DataOffset + uidSkip, payloadLen);
                if (bmp != null && bmp.Length <= ctx.RemainingImageBudget)
                {
                    ctx.RemainingImageBudget -= bmp.Length;
                    return bmp;
                }
                return null;
            }

            byte[] bytes = new byte[payloadLen];
            Buffer.BlockCopy(stream, rec.DataOffset + uidSkip, bytes, 0, payloadLen);
            ctx.RemainingImageBudget -= bytes.Length;
            return bytes;
        }

        private static bool HasMagic(byte[] data, int offset, byte b0, byte b1)
        {
            return offset >= 0 && offset + 1 < data.Length && data[offset] == b0 && data[offset + 1] == b1;
        }

        private static byte[]? WrapDibAsBmp(byte[] data, int offset, int length)
        {
            if (length < 40 || offset + length > data.Length) return null;
            uint biSize = BitConverter.ToUInt32(data, offset);
            if (biSize < 12 || biSize > 256) return null;

            ushort bitCount = biSize >= 40 ? BitConverter.ToUInt16(data, offset + 14) : BitConverter.ToUInt16(data, offset + 10);
            uint compression = biSize >= 40 ? BitConverter.ToUInt32(data, offset + 16) : 0;
            uint clrUsed = biSize >= 40 ? BitConverter.ToUInt32(data, offset + 32) : 0;

            uint colorTableBytes;
            if (clrUsed > 0 && clrUsed <= 256)
                colorTableBytes = clrUsed * 4;
            else if (bitCount <= 8)
                colorTableBytes = (1u << bitCount) * 4;
            else if (compression == 3 && biSize == 40) // BI_BITFIELDS masks
                colorTableBytes = 12;
            else
                colorTableBytes = 0;

            uint offBits = 14 + biSize + colorTableBytes;
            int totalSize = 14 + length;
            byte[] bmp = new byte[totalSize];
            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            WriteUInt32Le(bmp, 2, (uint)totalSize);
            WriteUInt32Le(bmp, 10, offBits);
            Buffer.BlockCopy(data, offset, bmp, 14, length);
            return bmp;
        }

        private static void WriteUInt32Le(byte[] buf, int offset, uint val)
        {
            buf[offset] = (byte)(val & 0xFF);
            buf[offset + 1] = (byte)((val >> 8) & 0xFF);
            buf[offset + 2] = (byte)((val >> 16) & 0xFF);
            buf[offset + 3] = (byte)((val >> 24) & 0xFF);
        }

        private static void ParseSlideListWithText(byte[] docStream, PptRecord slwtRec, List<SlideListEntry> entries)
        {
            SlideListEntry? current = null;
            RawTextBlock? activeText = null;

            foreach (var rec in EnumerateRecords(docStream, slwtRec.DataOffset, slwtRec.EndOffset))
            {
                if (rec.Type == RtSlidePersistAtom && rec.DataLength >= 4)
                {
                    uint persistId = BitConverter.ToUInt32(docStream, rec.DataOffset);
                    current = new SlideListEntry { PersistId = persistId };
                    entries.Add(current);
                    activeText = null;
                }
                else if (current != null)
                {
                    if (rec.Type == RtTextHeaderAtom && rec.DataLength >= 4)
                    {
                        activeText = new RawTextBlock { TextType = BitConverter.ToInt32(docStream, rec.DataOffset) };
                        current.Texts.Add(activeText);
                    }
                    else if (rec.Type == RtTextCharsAtom)
                    {
                        if (activeText == null)
                        {
                            activeText = new RawTextBlock();
                            current.Texts.Add(activeText);
                        }
                        activeText.Text = DecodeUtf16Text(docStream, rec.DataOffset, rec.DataLength);
                    }
                    else if (rec.Type == RtTextBytesAtom)
                    {
                        if (activeText == null)
                        {
                            activeText = new RawTextBlock();
                            current.Texts.Add(activeText);
                        }
                        activeText.Text = DecodeCp1252Text(docStream, rec.DataOffset, rec.DataLength);
                    }
                    else if (rec.Type == RtStyleTextPropAtom && activeText != null && rec.DataLength > 0)
                    {
                        activeText.StylePropBytes = new byte[rec.DataLength];
                        Buffer.BlockCopy(docStream, rec.DataOffset, activeText.StylePropBytes, 0, rec.DataLength);
                    }
                }
            }
        }

        private static MasterVisualData ParseMasterContainer(ParseContext ctx, PptRecord masterRec)
        {
            var master = new MasterVisualData();
            byte[] docStream = ctx.DocStream;
            PptRecord? drawingRec = null;

            foreach (var child in EnumerateRecords(docStream, masterRec.DataOffset, masterRec.EndOffset))
            {
                if (child.Type == RtColorSchemeAtom && child.Instance == 1 && child.DataLength >= 32)
                {
                    master.ColorScheme = ReadColorScheme(docStream, child.DataOffset);
                }
                else if (child.Type == RtDrawing)
                {
                    drawingRec = child;
                }
            }

            if (drawingRec.HasValue)
            {
                var dummySlide = new PptxSlide { BackgroundColorHex = null };
                ParseDrawingContainer(ctx, drawingRec.Value, dummySlide, null, master.ColorScheme, skipPlaceholders: true);
                master.BackgroundColorHex = dummySlide.BackgroundColorHex;
                master.BackgroundImageBytes = dummySlide.BackgroundImageBytes;
                master.DecorativeElements.AddRange(dummySlide.Elements);
            }

            return master;
        }

        private static PptxSlide ParseSlideContainer(
            ParseContext ctx,
            PptRecord slideRec,
            List<RawTextBlock>? slideTexts,
            int slideNumber)
        {
            byte[] docStream = ctx.DocStream;
            var slide = new PptxSlide { SlideNumber = slideNumber, BackgroundColorHex = "FFFFFF" };

            uint masterIdRef = 0;
            bool followMasterObjects = true;
            bool followMasterScheme = true;
            bool followMasterBackground = true;
            string[]? slideScheme = null;
            PptRecord? drawingRec = null;

            foreach (var child in EnumerateRecords(docStream, slideRec.DataOffset, slideRec.EndOffset))
            {
                if (child.Type == RtSlideAtom && child.DataLength >= 26)
                {
                    masterIdRef = BitConverter.ToUInt32(docStream, child.DataOffset + 20);
                    ushort flags = BitConverter.ToUInt16(docStream, child.DataOffset + 24);
                    followMasterObjects = (flags & 0x01) != 0;
                    followMasterScheme = (flags & 0x02) != 0;
                    followMasterBackground = (flags & 0x04) != 0;
                }
                else if (child.Type == RtColorSchemeAtom && child.Instance == 1 && child.DataLength >= 32)
                {
                    slideScheme = ReadColorScheme(docStream, child.DataOffset);
                }
                else if (child.Type == RtDrawing)
                {
                    drawingRec = child;
                }
            }

            ctx.Masters.TryGetValue(masterIdRef, out var master);
            if (followMasterScheme && master?.ColorScheme != null)
            {
                slideScheme = master.ColorScheme;
            }
            else if (slideScheme == null && master?.ColorScheme != null)
            {
                slideScheme = master.ColorScheme;
            }

            if (followMasterBackground && master != null)
            {
                if (!string.IsNullOrEmpty(master.BackgroundColorHex))
                    slide.BackgroundColorHex = master.BackgroundColorHex;
                if (master.BackgroundImageBytes != null)
                    slide.BackgroundImageBytes = master.BackgroundImageBytes;
            }
            else if (slideScheme != null && !string.IsNullOrEmpty(slideScheme[0]))
            {
                slide.BackgroundColorHex = slideScheme[0];
            }

            if (followMasterObjects && master != null && master.DecorativeElements.Count > 0)
            {
                slide.Elements.AddRange(master.DecorativeElements);
            }

            if (drawingRec.HasValue)
            {
                ParseDrawingContainer(ctx, drawingRec.Value, slide, slideTexts, slideScheme, skipPlaceholders: false);
            }

            // Eventuali testi in SlideListWithText non collegati tramite OutlineTextRefAtom
            if (slideTexts != null)
            {
                double nextY = ctx.SlideHeightDip * 0.10;
                foreach (var tb in slideTexts)
                {
                    if (tb.Consumed || string.IsNullOrWhiteSpace(tb.Text)) continue;
                    bool isTitle = tb.TextType == 0 || tb.TextType == 6;
                    double boxH = isTitle ? ctx.SlideHeightDip * 0.18 : ctx.SlideHeightDip * 0.60;
                    var shape = BuildTextShapeElement(
                        ctx,
                        x: ctx.SlideWidthDip * 0.07,
                        y: isTitle ? ctx.SlideHeightDip * 0.08 : Math.Max(nextY, ctx.SlideHeightDip * 0.28),
                        w: ctx.SlideWidthDip * 0.86,
                        h: boxH,
                        fillColor: null,
                        fillOpacity: 1.0,
                        strokeColor: null,
                        strokeWidth: 0,
                        presetGeom: "rect",
                        rotationDeg: 0,
                        rawBlock: tb,
                        scheme: slideScheme,
                        isTitleHint: isTitle);
                    slide.Elements.Add(shape);
                    nextY += boxH + 16;
                }
            }

            return slide;
        }

        private static PptxSlide BuildTextOnlyFallbackSlide(ParseContext ctx, List<RawTextBlock> texts, int slideNumber)
        {
            var slide = new PptxSlide { SlideNumber = slideNumber, BackgroundColorHex = "FFFFFF" };
            double y = ctx.SlideHeightDip * 0.08;
            foreach (var tb in texts)
            {
                if (string.IsNullOrWhiteSpace(tb.Text)) continue;
                bool isTitle = tb.TextType == 0 || tb.TextType == 6;
                double h = isTitle ? ctx.SlideHeightDip * 0.16 : ctx.SlideHeightDip * 0.65;
                slide.Elements.Add(BuildTextShapeElement(
                    ctx, ctx.SlideWidthDip * 0.07, y, ctx.SlideWidthDip * 0.86, h,
                    null, 1.0, null, 0, "rect", 0, tb, null, isTitle));
                y += h + 16;
            }
            return slide;
        }

        private static void ParseDrawingContainer(
            ParseContext ctx,
            PptRecord drawingRec,
            PptxSlide slide,
            List<RawTextBlock>? slideTexts,
            string[]? scheme,
            bool skipPlaceholders)
        {
            byte[] docStream = ctx.DocStream;
            foreach (var child in EnumerateRecords(docStream, drawingRec.DataOffset, drawingRec.EndOffset))
            {
                if (child.Type != RtDgContainer) continue;
                foreach (var dgChild in EnumerateRecords(docStream, child.DataOffset, child.EndOffset))
                {
                    if (dgChild.Type == RtSpgrContainer)
                    {
                        WalkGroupContainer(ctx, dgChild, slide, slideTexts, scheme, skipPlaceholders, null);
                    }
                    else if (dgChild.Type == RtSpContainer)
                    {
                        // Background SpContainer diretto dentro DgContainer
                        ProcessShapeContainer(ctx, dgChild, slide, slideTexts, scheme, skipPlaceholders, null);
                    }
                }
            }
        }

        private readonly struct GroupTransform
        {
            public readonly double SrcX, SrcY, SrcW, SrcH;
            public readonly double DstX, DstY, DstW, DstH;

            public GroupTransform(double sx, double sy, double sw, double sh, double dx, double dy, double dw, double dh)
            {
                SrcX = sx; SrcY = sy; SrcW = sw; SrcH = sh;
                DstX = dx; DstY = dy; DstW = dw; DstH = dh;
            }

            public void MapRect(ref double x, ref double y, ref double w, ref double h)
            {
                if (SrcW <= 0 || SrcH <= 0) return;
                double scaleX = DstW / SrcW;
                double scaleY = DstH / SrcH;
                x = DstX + (x - SrcX) * scaleX;
                y = DstY + (y - SrcY) * scaleY;
                w *= scaleX;
                h *= scaleY;
            }
        }

        private static void WalkGroupContainer(
            ParseContext ctx,
            PptRecord spgrCont,
            PptxSlide slide,
            List<RawTextBlock>? slideTexts,
            string[]? scheme,
            bool skipPlaceholders,
            GroupTransform? parentTransform)
        {
            byte[] docStream = ctx.DocStream;
            GroupTransform? currentGroupTransform = parentTransform;
            bool firstSpSeen = false;

            foreach (var child in EnumerateRecords(docStream, spgrCont.DataOffset, spgrCont.EndOffset))
            {
                if (child.Type == RtSpContainer)
                {
                    if (!firstSpSeen)
                    {
                        firstSpSeen = true;
                        // Il primo SpContainer di uno SpgrContainer può definire il sistema di coordinate del gruppo (Spgr + ChildAnchor/ClientAnchor)
                        if (TryExtractGroupTransform(docStream, child, parentTransform, out var gt))
                        {
                            currentGroupTransform = gt;
                            continue;
                        }
                    }

                    ProcessShapeContainer(ctx, child, slide, slideTexts, scheme, skipPlaceholders, currentGroupTransform);
                }
                else if (child.Type == RtSpgrContainer)
                {
                    WalkGroupContainer(ctx, child, slide, slideTexts, scheme, skipPlaceholders, currentGroupTransform);
                }
            }
        }

        private static bool TryExtractGroupTransform(
            byte[] docStream,
            PptRecord spCont,
            GroupTransform? parentTransform,
            out GroupTransform transform)
        {
            transform = default;
            bool hasSpgr = false;
            double sx = 0, sy = 0, sw = 0, sh = 0;
            double dx = 0, dy = 0, dw = 0, dh = 0;
            bool hasAnchor = false;

            foreach (var rec in EnumerateRecords(docStream, spCont.DataOffset, spCont.EndOffset))
            {
                if (rec.Type == RtSpgr && rec.DataLength >= 16)
                {
                    int l = BitConverter.ToInt32(docStream, rec.DataOffset);
                    int t = BitConverter.ToInt32(docStream, rec.DataOffset + 4);
                    int r = BitConverter.ToInt32(docStream, rec.DataOffset + 8);
                    int b = BitConverter.ToInt32(docStream, rec.DataOffset + 12);
                    hasSpgr = true;
                    sx = l; sy = t; sw = r - l; sh = b - t;
                }
                else if (rec.Type == RtChildAnchor && rec.DataLength >= 16)
                {
                    int l = BitConverter.ToInt32(docStream, rec.DataOffset);
                    int t = BitConverter.ToInt32(docStream, rec.DataOffset + 4);
                    int r = BitConverter.ToInt32(docStream, rec.DataOffset + 8);
                    int b = BitConverter.ToInt32(docStream, rec.DataOffset + 12);
                    dx = l; dy = t; dw = r - l; dh = b - t;
                    hasAnchor = true;
                    parentTransform?.MapRect(ref dx, ref dy, ref dw, ref dh);
                }
                else if (rec.Type == RtClientAnchor && TryParseClientAnchorDip(docStream, rec, out double ax, out double ay, out double aw, out double ah))
                {
                    dx = ax; dy = ay; dw = aw; dh = ah;
                    hasAnchor = true;
                }
            }

            if (!hasSpgr) return false;
            if (!hasAnchor || sw <= 0 || sh <= 0) return false;
            transform = new GroupTransform(sx, sy, sw, sh, dx, dy, dw, dh);
            return true;
        }

        private static void ProcessShapeContainer(
            ParseContext ctx,
            PptRecord spCont,
            PptxSlide slide,
            List<RawTextBlock>? slideTexts,
            string[]? scheme,
            bool skipPlaceholders,
            GroupTransform? groupTransform)
        {
            byte[] docStream = ctx.DocStream;

            ushort shapeType = 0;
            uint spFlags = 0;
            bool isBackgroundShape = false;
            bool isDeleted = false;
            bool isGroupAnchor = false;
            bool isPlaceholder = false;

            double x = 0, y = 0, w = 0, h = 0;
            bool hasClientAnchor = false;
            bool hasChildAnchor = false;

            uint? fillColorRaw = null;
            bool? fFilled = null;
            uint? fillOpacityRaw = null;
            uint? lineColorRaw = null;
            bool? fLine = null;
            uint? lineWidthEmu = null;
            uint? pibIndex = null;
            uint? bgPibIndex = null;
            int rotationFixed = 0;
            bool verticalCenter = false;

            RawTextBlock? textBlock = null;
            int? outlineRefIndex = null;

            foreach (var rec in EnumerateRecords(docStream, spCont.DataOffset, spCont.EndOffset))
            {
                switch (rec.Type)
                {
                    case RtSpgr:
                        isGroupAnchor = true;
                        break;

                    case RtSp:
                        shapeType = rec.Instance;
                        if (rec.DataLength >= 8)
                        {
                            spFlags = BitConverter.ToUInt32(docStream, rec.DataOffset + 4);
                            isBackgroundShape = (spFlags & 0x0400) != 0;
                            isDeleted = (spFlags & 0x0008) != 0;
                        }
                        break;

                    case RtClientAnchor:
                        if (TryParseClientAnchorDip(docStream, rec, out x, out y, out w, out h))
                            hasClientAnchor = true;
                        break;

                    case RtChildAnchor:
                        if (rec.DataLength >= 16)
                        {
                            int l = BitConverter.ToInt32(docStream, rec.DataOffset);
                            int t = BitConverter.ToInt32(docStream, rec.DataOffset + 4);
                            int r = BitConverter.ToInt32(docStream, rec.DataOffset + 8);
                            int b = BitConverter.ToInt32(docStream, rec.DataOffset + 12);
                            x = l; y = t; w = r - l; h = b - t;
                            hasChildAnchor = true;
                        }
                        break;

                    case RtOpt:
                    case RtTertiaryOpt:
                        ParseOptProperties(
                            docStream, rec,
                            ref fillColorRaw, ref fFilled, ref fillOpacityRaw,
                            ref lineColorRaw, ref fLine, ref lineWidthEmu,
                            ref pibIndex, ref bgPibIndex, ref rotationFixed, ref verticalCenter);
                        break;

                    case RtClientData:
                        foreach (var cd in EnumerateRecords(docStream, rec.DataOffset, rec.EndOffset))
                        {
                            if (cd.Type == RtOePlaceholderAtom)
                            {
                                isPlaceholder = true;
                            }
                        }
                        break;

                    case RtClientTextbox:
                    case RtTextbox:
                        textBlock = ParseClientTextbox(docStream, rec, slideTexts, out outlineRefIndex);
                        break;
                }
            }

            if (isDeleted || isGroupAnchor) return;

            if (isBackgroundShape)
            {
                string? bgHex = ResolveColorHex(fillColorRaw, scheme);
                if (fFilled != false && !string.IsNullOrEmpty(bgHex))
                {
                    slide.BackgroundColorHex = bgHex;
                }
                uint? bgBlip = bgPibIndex ?? pibIndex;
                if (bgBlip.HasValue && bgBlip.Value >= 1 && bgBlip.Value <= ctx.Blips.Count)
                {
                    byte[]? imgBytes = ctx.Blips[(int)bgBlip.Value - 1];
                    if (imgBytes != null) slide.BackgroundImageBytes = imgBytes;
                }
                return;
            }

            if (skipPlaceholders && isPlaceholder) return;

            if (!hasClientAnchor)
            {
                if (!hasChildAnchor) return;
                if (groupTransform.HasValue)
                {
                    groupTransform.Value.MapRect(ref x, ref y, ref w, ref h);
                }
                else
                {
                    x *= MasterUnitsToDip;
                    y *= MasterUnitsToDip;
                    w *= MasterUnitsToDip;
                    h *= MasterUnitsToDip;
                }
            }

            if (w <= 1 || h <= 1)
            {
                // Linee orizzontali o verticali pure possono avere w==0 o h==0
                if (shapeType != 20 && shapeType != 32) return;
                if (w < 1 && h < 1) return;
            }

            double rotationDeg = rotationFixed != 0 ? (rotationFixed / 65536.0) : 0.0;

            // Immagine (Picture Frame = shapeType 75 o opt.pib presente senza testo proprio)
            uint? activePib = pibIndex;
            if (activePib.HasValue && activePib.Value >= 1 && activePib.Value <= ctx.Blips.Count)
            {
                byte[]? imgBytes = ctx.Blips[(int)activePib.Value - 1];
                if (imgBytes != null)
                {
                    slide.Elements.Add(new PptxImageElement
                    {
                        X = x,
                        Y = y,
                        Width = w,
                        Height = h,
                        RotationDeg = rotationDeg,
                        ImageBytes = imgBytes
                    });
                }
                if (textBlock == null && !outlineRefIndex.HasValue) return;
            }

            // Risoluzione testo eventuale tramite OutlineTextRefAtom se ClientTextbox non aveva atom testo inline
            if (textBlock == null && outlineRefIndex.HasValue && slideTexts != null &&
                outlineRefIndex.Value >= 0 && outlineRefIndex.Value < slideTexts.Count)
            {
                textBlock = slideTexts[outlineRefIndex.Value];
                textBlock.Consumed = true;
            }

            bool shapeHasFill = fFilled == true || (fFilled == null && fillColorRaw.HasValue && shapeType != 202 && shapeType != 20);
            string? resolvedFill = shapeHasFill ? ResolveColorHex(fillColorRaw, scheme) : null;
            bool shapeHasLine = fLine == true && lineColorRaw.HasValue;
            string? resolvedStroke = shapeHasLine ? ResolveColorHex(lineColorRaw, scheme) : null;
            double strokeDip = lineWidthEmu.HasValue ? Math.Max(0.75, lineWidthEmu.Value / 9525.0) : (shapeHasLine ? 1.0 : 0.0);
            double opacity = fillOpacityRaw.HasValue ? Math.Clamp(fillOpacityRaw.Value / 65536.0, 0.0, 1.0) : 1.0;

            bool hasText = textBlock != null && !string.IsNullOrWhiteSpace(textBlock.Text);
            if (!hasText && string.IsNullOrEmpty(resolvedFill) && string.IsNullOrEmpty(resolvedStroke))
                return;

            string presetGeom = shapeType switch
            {
                3 => "ellipse",
                2 => "roundRect",
                20 or 32 => "line",
                _ => "rect"
            };

            bool isTitleHint = textBlock != null && (textBlock.TextType == 0 || textBlock.TextType == 6);
            var elem = BuildTextShapeElement(
                ctx, x, y, w, h,
                resolvedFill, opacity, resolvedStroke, strokeDip, presetGeom, rotationDeg,
                textBlock, scheme, isTitleHint);
            elem.VerticalCenter = verticalCenter || isTitleHint || shapeType == 3;
            slide.Elements.Add(elem);
        }

        private static bool TryParseClientAnchorDip(
            byte[] data, PptRecord rec,
            out double x, out double y, out double w, out double h)
        {
            x = y = w = h = 0;
            if (rec.DataLength == 8)
            {
                // MS-PPT SmallRectStruct: top, left, right, bottom (Int16 in Master Units 1/576 in)
                short top = BitConverter.ToInt16(data, rec.DataOffset);
                short left = BitConverter.ToInt16(data, rec.DataOffset + 2);
                short right = BitConverter.ToInt16(data, rec.DataOffset + 4);
                short bottom = BitConverter.ToInt16(data, rec.DataOffset + 6);

                x = left * MasterUnitsToDip;
                y = top * MasterUnitsToDip;
                w = (right - left) * MasterUnitsToDip;
                h = (bottom - top) * MasterUnitsToDip;
                return right >= left && bottom >= top;
            }
            if (rec.DataLength >= 16)
            {
                int l = BitConverter.ToInt32(data, rec.DataOffset);
                int t = BitConverter.ToInt32(data, rec.DataOffset + 4);
                int r = BitConverter.ToInt32(data, rec.DataOffset + 8);
                int b = BitConverter.ToInt32(data, rec.DataOffset + 12);
                x = l * MasterUnitsToDip;
                y = t * MasterUnitsToDip;
                w = (r - l) * MasterUnitsToDip;
                h = (b - t) * MasterUnitsToDip;
                return r >= l && b >= t;
            }
            return false;
        }

        private static void ParseOptProperties(
            byte[] data,
            PptRecord optRec,
            ref uint? fillColor,
            ref bool? fFilled,
            ref uint? fillOpacity,
            ref uint? lineColor,
            ref bool? fLine,
            ref uint? lineWidthEmu,
            ref uint? pibIndex,
            ref uint? bgPibIndex,
            ref int rotationFixed,
            ref bool verticalCenter)
        {
            int count = optRec.Instance;
            int tableBytes = count * 6;
            if (count <= 0 || optRec.DataOffset + tableBytes > optRec.EndOffset) return;

            for (int i = 0; i < count; i++)
            {
                int off = optRec.DataOffset + i * 6;
                ushort rawId = BitConverter.ToUInt16(data, off);
                ushort propId = (ushort)(rawId & 0x3FFF);
                bool isBlipId = (rawId & 0x4000) != 0;
                uint val = BitConverter.ToUInt32(data, off + 2);

                switch (propId)
                {
                    case 0x0004: // rotation (16.16 fixed point degrees)
                        rotationFixed = unchecked((int)val);
                        break;
                    case 0x0087: // anchorText (1=Middle, 4=MiddleCentered)
                        if (val == 1 || val == 4) verticalCenter = true;
                        break;
                    case 0x0104: // pib
                        if (val > 0) pibIndex = val;
                        break;
                    case 0x0181: // fillColor
                        fillColor = val;
                        break;
                    case 0x0182: // fillOpacity
                        fillOpacity = val;
                        break;
                    case 0x0186: // fillBlip
                        if (isBlipId && val > 0) bgPibIndex = val;
                        break;
                    case 0x01BF: // fNoFillHitTest / fFilled (bit 4 = 0x10 is fFilled, bit 20 is useFfilled)
                        if ((val & 0x00100000) != 0)
                            fFilled = (val & 0x0010) != 0;
                        break;
                    case 0x01C0: // lineColor
                        lineColor = val;
                        break;
                    case 0x01CB: // lineWidth (EMU)
                        lineWidthEmu = val;
                        break;
                    case 0x01FF: // LineStyle Boolean Properties (bit 3 = 0x08 fLine, bit 19 = 0x080000 useFLine)
                        if ((val & 0x00080000) != 0)
                            fLine = (val & 0x0008) != 0;
                        break;
                }
            }
        }

        private static RawTextBlock? ParseClientTextbox(
            byte[] docStream,
            PptRecord tbRec,
            List<RawTextBlock>? slideTexts,
            out int? outlineRefIndex)
        {
            outlineRefIndex = null;
            int textType = 4;
            string? text = null;
            byte[]? styleBytes = null;

            foreach (var rec in EnumerateRecords(docStream, tbRec.DataOffset, tbRec.EndOffset))
            {
                if (rec.Type == RtOutlineTextRefAtom && rec.DataLength >= 4)
                {
                    outlineRefIndex = BitConverter.ToInt32(docStream, rec.DataOffset);
                }
                else if (rec.Type == RtTextHeaderAtom && rec.DataLength >= 4)
                {
                    textType = BitConverter.ToInt32(docStream, rec.DataOffset);
                }
                else if (rec.Type == RtTextCharsAtom)
                {
                    text = DecodeUtf16Text(docStream, rec.DataOffset, rec.DataLength);
                }
                else if (rec.Type == RtTextBytesAtom)
                {
                    text = DecodeCp1252Text(docStream, rec.DataOffset, rec.DataLength);
                }
                else if (rec.Type == RtStyleTextPropAtom && rec.DataLength > 0)
                {
                    styleBytes = new byte[rec.DataLength];
                    Buffer.BlockCopy(docStream, rec.DataOffset, styleBytes, 0, rec.DataLength);
                }
            }

            if (text == null) return null;
            return new RawTextBlock { TextType = textType, Text = text, StylePropBytes = styleBytes, Consumed = true };
        }

        private static PptxShapeElement BuildTextShapeElement(
            ParseContext ctx,
            double x, double y, double w, double h,
            string? fillColor, double fillOpacity,
            string? strokeColor, double strokeWidth,
            string presetGeom, double rotationDeg,
            RawTextBlock? rawBlock,
            string[]? scheme,
            bool isTitleHint)
        {
            var shape = new PptxShapeElement
            {
                X = x,
                Y = y,
                Width = w,
                Height = h,
                PresetGeometry = presetGeom,
                FillColorHex = fillColor,
                FillOpacity = fillOpacity,
                StrokeColorHex = strokeColor,
                StrokeThicknessDip = strokeWidth,
                RotationDeg = rotationDeg
            };

            if (rawBlock == null || string.IsNullOrWhiteSpace(rawBlock.Text)) return shape;

            string normalized = rawBlock.Text.Replace("\r\n", "\r").Replace('\n', '\r');
            double defaultSizePt = isTitleHint ? 36.0 : (rawBlock.TextType == 1 || rawBlock.TextType == 5 ? 22.0 : 18.0);
            string defaultColorHex = scheme != null ? (isTitleHint ? scheme[3] : scheme[1]) : "111827";
            if (string.IsNullOrEmpty(defaultColorHex)) defaultColorHex = "111827";

            // Se StyleTextPropAtom è presente, decodifica formattazioni paragrafo/carattere
            var pfRuns = new List<(int Count, DocxTextAlignment Align, bool HasBullet, char BulletChar, ushort Indent)>();
            var cfRuns = new List<(int Count, bool Bold, bool Italic, bool Underline, double? FontSizePt, string? FontFamily, string? ColorHex)>();
            if (rawBlock.StylePropBytes != null && rawBlock.StylePropBytes.Length > 0)
            {
                ParseStyleTextPropAtom(rawBlock.StylePropBytes, normalized.Length, ctx.Fonts, scheme, pfRuns, cfRuns);
            }

            int totalLen = normalized.Length;
            int paraStart = 0;
            int pfCursor = 0;
            int pfIdx = 0;

            while (paraStart <= totalLen)
            {
                int crIdx = paraStart < totalLen ? normalized.IndexOf('\r', paraStart) : -1;
                int paraEnd = crIdx >= 0 ? crIdx : totalLen;
                int paraLenWithCr = (crIdx >= 0 ? crIdx + 1 : totalLen) - paraStart;
                string paraText = normalized.Substring(paraStart, paraEnd - paraStart);

                // Trova PFRun corrispondente a paraStart
                while (pfIdx < pfRuns.Count && pfCursor + pfRuns[pfIdx].Count <= paraStart)
                {
                    pfCursor += pfRuns[pfIdx].Count;
                    pfIdx++;
                }

                var pf = pfIdx < pfRuns.Count
                    ? pfRuns[pfIdx]
                    : (Count: 0, Align: isTitleHint ? DocxTextAlignment.Center : DocxTextAlignment.Left, HasBullet: false, BulletChar: '\u2022', Indent: (ushort)0);

                var para = new PptxParagraph
                {
                    Alignment = pf.Align,
                    IndentLeftPt = pf.Indent * 18.0,
                    BulletPrefix = pf.HasBullet && !string.IsNullOrWhiteSpace(paraText)
                        ? $"{(pf.BulletChar == '\0' ? '\u2022' : pf.BulletChar)} "
                        : null,
                    SpaceAfterPt = isTitleHint ? 6.0 : 5.0
                };

                AppendRunsForParagraph(para, normalized, paraStart, paraEnd, cfRuns, defaultSizePt, defaultColorHex);
                if (para.Runs.Count > 0)
                    shape.Paragraphs.Add(para);

                if (crIdx < 0) break;
                paraStart = crIdx + 1;
                if (paraStart == totalLen && paraLenWithCr == 0) break;
            }

            return shape;
        }

        private static void AppendRunsForParagraph(
            PptxParagraph para,
            string fullText,
            int start,
            int end,
            List<(int Count, bool Bold, bool Italic, bool Underline, double? FontSizePt, string? FontFamily, string? ColorHex)> cfRuns,
            double defaultSizePt,
            string defaultColorHex)
        {
            if (end <= start) return;

            if (cfRuns.Count == 0)
            {
                AddTextWithSoftBreaks(para, fullText.Substring(start, end - start), "Calibri", defaultSizePt, false, false, false, defaultColorHex);
                return;
            }

            int pos = start;
            int cfCursor = 0;
            for (int i = 0; i < cfRuns.Count && pos < end; i++)
            {
                var cf = cfRuns[i];
                int runEnd = cfCursor + Math.Max(1, cf.Count);
                if (runEnd <= pos)
                {
                    cfCursor = runEnd;
                    continue;
                }

                int segStart = Math.Max(pos, cfCursor);
                int segEnd = Math.Min(end, runEnd);
                if (segEnd > segStart)
                {
                    string chunk = fullText.Substring(segStart, segEnd - segStart);
                    AddTextWithSoftBreaks(
                        para, chunk,
                        cf.FontFamily ?? "Calibri",
                        cf.FontSizePt ?? defaultSizePt,
                        cf.Bold, cf.Italic, cf.Underline,
                        cf.ColorHex ?? defaultColorHex);
                    pos = segEnd;
                }

                cfCursor = runEnd;
            }

            if (pos < end)
            {
                AddTextWithSoftBreaks(para, fullText.Substring(pos, end - pos), "Calibri", defaultSizePt, false, false, false, defaultColorHex);
            }
        }

        private static void AddTextWithSoftBreaks(
            PptxParagraph para,
            string text,
            string fontFamily,
            double fontSizePt,
            bool bold,
            bool italic,
            bool underline,
            string colorHex)
        {
            string[] parts = text.Split('\x0B');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                {
                    para.Runs.Add(new PptxRun { IsLineBreak = true });
                }
                if (parts[i].Length > 0)
                {
                    para.Runs.Add(new PptxRun
                    {
                        Text = parts[i],
                        FontFamily = fontFamily,
                        FontSizePt = Math.Clamp(fontSizePt, 7.0, 96.0),
                        Bold = bold,
                        Italic = italic,
                        Underline = underline,
                        ColorHex = colorHex
                    });
                }
            }
        }

        private static void ParseStyleTextPropAtom(
            byte[] data,
            int textLength,
            List<string> fonts,
            string[]? scheme,
            List<(int Count, DocxTextAlignment Align, bool HasBullet, char BulletChar, ushort Indent)> pfRuns,
            List<(int Count, bool Bold, bool Italic, bool Underline, double? FontSizePt, string? FontFamily, string? ColorHex)> cfRuns)
        {
            int pos = 0;
            int targetChars = textLength + 1;

            try
            {
                // 1. TextPFRun list
                int covered = 0;
                while (covered < targetChars && pos + 8 <= data.Length)
                {
                    uint count = BitConverter.ToUInt32(data, pos); pos += 4;
                    ushort indent = BitConverter.ToUInt16(data, pos); pos += 2;
                    uint mask = BitConverter.ToUInt32(data, pos); pos += 4;

                    bool hasBullet = false;
                    char bulletChar = '\u2022';
                    DocxTextAlignment align = DocxTextAlignment.Left;

                    if ((mask & 0x0000000F) != 0)
                    {
                        if (pos + 2 > data.Length) break;
                        ushort bf = BitConverter.ToUInt16(data, pos); pos += 2;
                        if ((mask & 0x0001) != 0) hasBullet = (bf & 0x0001) != 0;
                    }
                    if ((mask & 0x00000080) != 0)
                    {
                        if (pos + 2 > data.Length) break;
                        bulletChar = (char)BitConverter.ToUInt16(data, pos); pos += 2;
                    }
                    if ((mask & 0x00000010) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // bulletFontRef
                    if ((mask & 0x00000040) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // bulletSize
                    if ((mask & 0x00000020) != 0) { if (pos + 4 > data.Length) break; pos += 4; } // bulletColor
                    if ((mask & 0x00000800) != 0)
                    {
                        if (pos + 2 > data.Length) break;
                        ushort a = BitConverter.ToUInt16(data, pos); pos += 2;
                        align = a switch
                        {
                            1 => DocxTextAlignment.Center,
                            2 => DocxTextAlignment.Right,
                            3 => DocxTextAlignment.Justify,
                            _ => DocxTextAlignment.Left
                        };
                    }
                    if ((mask & 0x00001000) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // lineSpacing
                    if ((mask & 0x00002000) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // spaceBefore
                    if ((mask & 0x00004000) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // spaceAfter
                    if ((mask & 0x00000100) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // leftMargin
                    if ((mask & 0x00000400) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // indent
                    if ((mask & 0x00008000) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // defaultTabSize
                    if ((mask & 0x00100000) != 0)
                    {
                        if (pos + 2 > data.Length) break;
                        ushort tabCount = BitConverter.ToUInt16(data, pos); pos += 2;
                        int skip = tabCount * 4;
                        if (pos + skip > data.Length) break;
                        pos += skip;
                    }
                    if ((mask & 0x00010000) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // fontAlign
                    if ((mask & 0x000E0000) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // wrapFlags
                    if ((mask & 0x00200000) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // textDirection

                    int c = (int)Math.Clamp(count, 1, int.MaxValue);
                    pfRuns.Add((c, align, hasBullet, bulletChar, indent));
                    covered += c;
                }

                // 2. TextCFRun list
                int cfCovered = 0;
                while (cfCovered < targetChars && pos + 8 <= data.Length)
                {
                    uint count = BitConverter.ToUInt32(data, pos); pos += 4;
                    uint mask = BitConverter.ToUInt32(data, pos); pos += 4;

                    bool bold = false, italic = false, underline = false;
                    double? fontSizePt = null;
                    string? fontFamily = null;
                    string? colorHex = null;

                    if ((mask & 0x0000FFFF) != 0)
                    {
                        if (pos + 2 > data.Length) break;
                        ushort style = BitConverter.ToUInt16(data, pos); pos += 2;
                        bold = (style & 0x0001) != 0;
                        italic = (style & 0x0002) != 0;
                        underline = (style & 0x0004) != 0;
                    }
                    if ((mask & 0x00010000) != 0)
                    {
                        if (pos + 2 > data.Length) break;
                        ushort fontIdx = BitConverter.ToUInt16(data, pos); pos += 2;
                        if (fontIdx < fonts.Count) fontFamily = fonts[fontIdx];
                    }
                    if ((mask & 0x00200000) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // oldEAFontRef
                    if ((mask & 0x00400000) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // ansiFontRef
                    if ((mask & 0x00800000) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // symbolFontRef
                    if ((mask & 0x00020000) != 0)
                    {
                        if (pos + 2 > data.Length) break;
                        ushort sz = BitConverter.ToUInt16(data, pos); pos += 2;
                        if (sz > 0 && sz <= 200) fontSizePt = sz;
                    }
                    if ((mask & 0x00040000) != 0)
                    {
                        if (pos + 4 > data.Length) break;
                        uint col = BitConverter.ToUInt32(data, pos); pos += 4;
                        colorHex = ResolveColorHex(col, scheme);
                    }
                    if ((mask & 0x00080000) != 0) { if (pos + 2 > data.Length) break; pos += 2; } // position

                    int c = (int)Math.Clamp(count, 1, int.MaxValue);
                    cfRuns.Add((c, bold, italic, underline, fontSizePt, fontFamily, colorHex));
                    cfCovered += c;
                }
            }
            catch
            {
                // Se un atom di stile ha flag esotici non standard, mantieni le run già decodificate senza perdere il testo
            }
        }

        private static string[] ReadColorScheme(byte[] data, int offset)
        {
            var scheme = new string[8];
            for (int i = 0; i < 8; i++)
            {
                int o = offset + i * 4;
                byte r = data[o];
                byte g = data[o + 1];
                byte b = data[o + 2];
                scheme[i] = $"{r:X2}{g:X2}{b:X2}";
            }
            return scheme;
        }

        private static string? ResolveColorHex(uint? rawColor, string[]? scheme)
        {
            if (!rawColor.HasValue) return null;
            uint v = rawColor.Value;
            byte tag = (byte)((v >> 24) & 0xFF);
            if (tag == 0x08)
            {
                int idx = (int)(v & 0xFF);
                if (scheme != null && idx >= 0 && idx < scheme.Length)
                    return scheme[idx];
                return null;
            }
            if (tag == 0xFF || tag == 0x10) return null;

            byte r = (byte)(v & 0xFF);
            byte g = (byte)((v >> 8) & 0xFF);
            byte b = (byte)((v >> 16) & 0xFF);
            return $"{r:X2}{g:X2}{b:X2}";
        }

        private static string DecodeUtf16Text(byte[] data, int offset, int length)
        {
            int evenLen = length & ~1;
            if (evenLen <= 0 || offset + evenLen > data.Length) return string.Empty;
            return Encoding.Unicode.GetString(data, offset, evenLen).Replace("\0", string.Empty);
        }

        private static string DecodeCp1252Text(byte[] data, int offset, int length)
        {
            if (length <= 0 || offset + length > data.Length) return string.Empty;
            var sb = new StringBuilder(length);
            for (int i = 0; i < length; i++)
            {
                byte b = data[offset + i];
                if (b == 0) continue;
                if (b >= 0x80 && b <= 0x9F)
                    sb.Append(Cp1252HighChars[b - 0x80]);
                else
                    sb.Append((char)b);
            }
            return sb.ToString();
        }

        private static bool TryReadRecord(byte[] data, int offset, int limit, out PptRecord record)
        {
            record = default;
            if (offset < 0 || offset + 8 > limit || offset + 8 > data.Length) return false;

            ushort verInstance = BitConverter.ToUInt16(data, offset);
            ushort type = BitConverter.ToUInt16(data, offset + 2);
            uint len = BitConverter.ToUInt32(data, offset + 4);

            int dataOff = offset + 8;
            long end = (long)dataOff + len;
            if (end > limit || end > data.Length)
            {
                // Clamp sicuro su file parzialmente troncati
                len = (uint)Math.Max(0, Math.Min(limit, data.Length) - dataOff);
            }

            byte ver = (byte)(verInstance & 0x0F);
            ushort instance = (ushort)(verInstance >> 4);
            // I BLIP (0xF018..0xF117) non sono mai container anche se ver==0x0F su alcuni exporter
            bool isContainer = ver == 0x0F && (type < 0xF018 || type > 0xF117);

            record = new PptRecord(instance, type, isContainer, offset, dataOff, (int)len);
            return true;
        }

        private static IEnumerable<PptRecord> EnumerateRecords(byte[] data, int start, int end)
        {
            int limit = Math.Min(end, data.Length);
            int pos = start;
            while (pos + 8 <= limit)
            {
                if (!TryReadRecord(data, pos, limit, out var rec)) yield break;
                yield return rec;
                int next = rec.EndOffset;
                if (next <= pos) yield break;
                pos = next;
            }
        }
    }
}
