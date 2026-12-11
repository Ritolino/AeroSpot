using System.Collections.Generic;

namespace AeroSpot.Core.Preview
{
    public enum DocxTextAlignment
    {
        Left = 0,
        Center = 1,
        Right = 2,
        Justify = 3
    }

    public sealed class DocxPageSettings
    {
        // Standard A4 in DIP (1 inch = 96 DIP; A4 = 210x297 mm -> ~793.7 x 1122.5 DIP)
        public double WidthDip { get; set; } = 793.7;
        public double HeightDip { get; set; } = 1122.5;
        public double MarginTopDip { get; set; } = 72.0;
        public double MarginRightDip { get; set; } = 72.0;
        public double MarginBottomDip { get; set; } = 72.0;
        public double MarginLeftDip { get; set; } = 72.0;
        public bool IsLandscape { get; set; }
    }

    public sealed class DocxRichDocument
    {
        public string Title { get; set; } = string.Empty;
        public DocxPageSettings PageSettings { get; set; } = new();
        public List<DocxBlock> Blocks { get; } = new();
        public string? HeaderText { get; set; }
        public string? FooterText { get; set; }
        public int WordCount { get; set; }
        public int ParagraphCount { get; set; }
    }

    public abstract class DocxBlock
    {
    }

    public sealed class DocxPageBreak : DocxBlock
    {
    }

    public sealed class DocxParagraph : DocxBlock
    {
        public DocxTextAlignment Alignment { get; set; } = DocxTextAlignment.Left;
        public double SpacingBeforePt { get; set; }
        public double SpacingAfterPt { get; set; } = 6.0;
        public double? LineSpacingMultiple { get; set; }
        public double IndentLeftPt { get; set; }
        public double IndentFirstLinePt { get; set; }
        public bool PageBreakBefore { get; set; }
        public string? ShadingHex { get; set; }
        public string? BottomBorderHex { get; set; }
        public string? ListPrefix { get; set; }
        public double ListIndentPt { get; set; }
        public string? DefaultFontFamily { get; set; }
        public double? DefaultFontSizePt { get; set; }
        public List<DocxInline> Inlines { get; } = new();
    }

    public sealed class DocxTable : DocxBlock
    {
        public List<double> ColumnWidthsDip { get; } = new();
        public List<DocxTableRow> Rows { get; } = new();
        public string? DefaultBorderHex { get; set; } = "CBD5E1";
        public double DefaultBorderThicknessPt { get; set; } = 0.75;
    }

    public sealed class DocxTableRow
    {
        public List<DocxTableCell> Cells { get; } = new();
        public bool IsHeader { get; set; }
    }

    public sealed class DocxTableCell
    {
        public int GridSpan { get; set; } = 1;
        public bool IsVerticallyMergedContinue { get; set; }
        public string? ShadingHex { get; set; }
        public string? BorderHex { get; set; }
        public double? WidthDip { get; set; }
        public List<DocxBlock> Blocks { get; } = new();
    }

    public abstract class DocxInline
    {
    }

    public sealed class DocxRun : DocxInline
    {
        public string Text { get; set; } = string.Empty;
        public string? FontFamily { get; set; }
        public double? FontSizePt { get; set; }
        public bool Bold { get; set; }
        public bool Italic { get; set; }
        public bool Underline { get; set; }
        public bool Strikethrough { get; set; }
        public bool Superscript { get; set; }
        public bool Subscript { get; set; }
        public string? ColorHex { get; set; }
        public string? HighlightHex { get; set; }
        public bool IsLineBreak { get; set; }
        public bool IsTab { get; set; }
    }

    public sealed class DocxImage : DocxInline
    {
        public byte[] ImageBytes { get; set; } = System.Array.Empty<byte>();
        public double WidthDip { get; set; }
        public double HeightDip { get; set; }
    }
}
