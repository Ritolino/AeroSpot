using System;
using System.Collections.Generic;

namespace AeroSpot.Core.Preview
{
    public sealed class PptxRichDocument
    {
        public string Title { get; set; } = string.Empty;
        // Standard 16:9 widescreen slide (1280 x 720 DIP @ 96 DPI -> 960 x 540 pt @ 72 DPI)
        public double SlideWidthDip { get; set; } = 1280.0;
        public double SlideHeightDip { get; set; } = 720.0;
        public List<PptxSlide> Slides { get; } = new();
    }

    public sealed class PptxSlide
    {
        public int SlideNumber { get; set; }
        public string? BackgroundColorHex { get; set; } = "FFFFFF";
        public byte[]? BackgroundImageBytes { get; set; }
        public List<PptxElement> Elements { get; } = new();
    }

    public abstract class PptxElement
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double RotationDeg { get; set; }
    }

    public sealed class PptxShapeElement : PptxElement
    {
        public string PresetGeometry { get; set; } = "rect";
        public string? FillColorHex { get; set; }
        public double FillOpacity { get; set; } = 1.0;
        public string? StrokeColorHex { get; set; }
        public double StrokeThicknessDip { get; set; }
        public bool VerticalCenter { get; set; }
        public double PaddingLeftDip { get; set; } = 10.0;
        public double PaddingRightDip { get; set; } = 10.0;
        public double PaddingTopDip { get; set; } = 6.0;
        public double PaddingBottomDip { get; set; } = 6.0;
        public List<PptxParagraph> Paragraphs { get; } = new();
    }

    public sealed class PptxImageElement : PptxElement
    {
        public byte[] ImageBytes { get; set; } = Array.Empty<byte>();
    }

    public sealed class PptxTableElement : PptxElement
    {
        public List<double> ColumnWidthsDip { get; } = new();
        public List<PptxTableRow> Rows { get; } = new();
        public string? BorderColorHex { get; set; } = "CBD5E1";
    }

    public sealed class PptxTableRow
    {
        public double? HeightDip { get; set; }
        public List<PptxTableCell> Cells { get; } = new();
    }

    public sealed class PptxTableCell
    {
        public int GridSpan { get; set; } = 1;
        public bool IsVerticallyMergedContinue { get; set; }
        public string? FillColorHex { get; set; }
        public List<PptxParagraph> Paragraphs { get; } = new();
    }

    public sealed class PptxParagraph
    {
        public DocxTextAlignment Alignment { get; set; } = DocxTextAlignment.Left;
        public double SpaceBeforePt { get; set; }
        public double SpaceAfterPt { get; set; } = 4.0;
        public double IndentLeftPt { get; set; }
        public string? BulletPrefix { get; set; }
        public List<PptxRun> Runs { get; } = new();
    }

    public sealed class PptxRun
    {
        public string Text { get; set; } = string.Empty;
        public string? FontFamily { get; set; }
        public double? FontSizePt { get; set; }
        public bool Bold { get; set; }
        public bool Italic { get; set; }
        public bool Underline { get; set; }
        public string? ColorHex { get; set; }
        public bool IsLineBreak { get; set; }
    }
}
