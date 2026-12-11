using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AeroSpot.Core.Preview;

namespace AeroSpot.Worker.Services
{
    /// <summary>
    /// Converte un <see cref="DocxRichDocument"/> in un <see cref="FlowDocument"/> WPF pronto per la paginazione nativa.
    /// </summary>
    public static class DocxFlowDocumentBuilder
    {
        private const double PtToDip = 96.0 / 72.0;

        public static FlowDocument Build(DocxRichDocument richDoc)
        {
            var ps = richDoc.PageSettings;
            double contentWidthDip = Math.Max(120.0, ps.WidthDip - ps.MarginLeftDip - ps.MarginRightDip);

            var doc = new FlowDocument
            {
                PageWidth = ps.WidthDip,
                PageHeight = ps.HeightDip,
                PagePadding = new Thickness(ps.MarginLeftDip, ps.MarginTopDip, ps.MarginRightDip, ps.MarginBottomDip),
                ColumnWidth = double.PositiveInfinity,
                Background = Brushes.White,
                Foreground = CreateBrush("111111"),
                FontFamily = new FontFamily("Calibri, Segoe UI, Arial"),
                FontSize = 11.0 * PtToDip,
                TextAlignment = TextAlignment.Left,
                IsOptimalParagraphEnabled = false,
                IsHyphenationEnabled = false
            };

            if (richDoc.Blocks.Count == 0)
            {
                doc.Blocks.Add(new Paragraph(new Run(string.Empty)));
                return doc;
            }

            foreach (var block in richDoc.Blocks)
            {
                if (block is DocxPageBreak)
                {
                    doc.Blocks.Add(new Paragraph { BreakPageBefore = true, Margin = new Thickness(0), FontSize = 1 });
                }
                else if (block is DocxParagraph paraModel)
                {
                    doc.Blocks.Add(BuildParagraph(paraModel, contentWidthDip));
                }
                else if (block is DocxTable tblModel)
                {
                    doc.Blocks.Add(BuildTable(tblModel, contentWidthDip));
                }
            }

            return doc;
        }

        private static Paragraph BuildParagraph(DocxParagraph model, double maxContentWidthDip)
        {
            double topMargin = Math.Max(0, model.SpacingBeforePt * PtToDip);
            double bottomMargin = Math.Max(0, model.SpacingAfterPt * PtToDip);
            double leftMargin = Math.Max(0, (model.IndentLeftPt + model.ListIndentPt) * PtToDip);

            var p = new Paragraph
            {
                Margin = new Thickness(leftMargin, topMargin, 0, bottomMargin),
                TextIndent = model.IndentFirstLinePt * PtToDip,
                BreakPageBefore = model.PageBreakBefore,
                TextAlignment = model.Alignment switch
                {
                    DocxTextAlignment.Center => TextAlignment.Center,
                    DocxTextAlignment.Right => TextAlignment.Right,
                    DocxTextAlignment.Justify => TextAlignment.Justify,
                    _ => TextAlignment.Left
                }
            };

            if (!string.IsNullOrWhiteSpace(model.DefaultFontFamily))
            {
                p.FontFamily = new FontFamily($"{model.DefaultFontFamily}, Calibri, Segoe UI, Arial");
            }
            if (model.DefaultFontSizePt.HasValue && model.DefaultFontSizePt.Value > 0)
            {
                p.FontSize = model.DefaultFontSizePt.Value * PtToDip;
            }
            if (model.LineSpacingMultiple.HasValue && model.LineSpacingMultiple.Value > 0 && p.FontSize > 0)
            {
                p.LineHeight = p.FontSize * 1.18 * model.LineSpacingMultiple.Value;
                p.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            }
            if (!string.IsNullOrEmpty(model.ShadingHex))
            {
                p.Background = CreateBrush(model.ShadingHex);
                p.Padding = new Thickness(6, 4, 6, 4);
            }
            if (!string.IsNullOrEmpty(model.BottomBorderHex))
            {
                p.BorderBrush = CreateBrush(model.BottomBorderHex);
                p.BorderThickness = new Thickness(0, 0, 0, 1);
                p.Padding = new Thickness(p.Padding.Left, p.Padding.Top, p.Padding.Right, Math.Max(p.Padding.Bottom, 4));
            }

            if (!string.IsNullOrEmpty(model.ListPrefix))
            {
                var prefixRun = new Run(model.ListPrefix)
                {
                    FontWeight = FontWeights.SemiBold
                };
                if (model.Inlines.Count > 0 && model.Inlines[0] is DocxRun firstRun && firstRun.FontSizePt.HasValue)
                {
                    prefixRun.FontSize = firstRun.FontSizePt.Value * PtToDip;
                    if (!string.IsNullOrEmpty(firstRun.ColorHex))
                        prefixRun.Foreground = CreateBrush(firstRun.ColorHex);
                }
                p.Inlines.Add(prefixRun);
            }

            foreach (var inline in model.Inlines)
            {
                if (inline is DocxRun runModel)
                {
                    if (runModel.IsLineBreak)
                    {
                        p.Inlines.Add(new LineBreak());
                        continue;
                    }

                    var run = new Run(runModel.Text);
                    if (!string.IsNullOrWhiteSpace(runModel.FontFamily))
                    {
                        run.FontFamily = new FontFamily($"{runModel.FontFamily}, Calibri, Segoe UI, Arial");
                    }
                    if (runModel.FontSizePt.HasValue && runModel.FontSizePt.Value > 0)
                    {
                        run.FontSize = runModel.FontSizePt.Value * PtToDip;
                    }
                    if (runModel.Bold) run.FontWeight = FontWeights.Bold;
                    if (runModel.Italic) run.FontStyle = FontStyles.Italic;

                    var decorations = new TextDecorationCollection();
                    if (runModel.Underline) decorations.Add(TextDecorations.Underline);
                    if (runModel.Strikethrough) decorations.Add(TextDecorations.Strikethrough);
                    if (decorations.Count > 0) run.TextDecorations = decorations;

                    if (runModel.Superscript)
                    {
                        run.Typography.Variants = FontVariants.Superscript;
                    }
                    else if (runModel.Subscript)
                    {
                        run.Typography.Variants = FontVariants.Subscript;
                    }

                    if (!string.IsNullOrEmpty(runModel.ColorHex))
                    {
                        run.Foreground = CreateBrush(runModel.ColorHex);
                    }
                    if (!string.IsNullOrEmpty(runModel.HighlightHex))
                    {
                        run.Background = CreateBrush(runModel.HighlightHex);
                    }

                    p.Inlines.Add(run);
                }
                else if (inline is DocxImage imgModel && imgModel.ImageBytes.Length > 0)
                {
                    var uiImg = CreateImageControl(imgModel, maxContentWidthDip);
                    if (uiImg != null)
                    {
                        p.Inlines.Add(new InlineUIContainer(uiImg));
                    }
                }
            }

            return p;
        }

        private static Table BuildTable(DocxTable model, double maxContentWidthDip)
        {
            var table = new Table
            {
                CellSpacing = 0,
                Margin = new Thickness(0, 4, 0, 8)
            };

            if (!string.IsNullOrEmpty(model.DefaultBorderHex) && model.DefaultBorderThicknessPt > 0)
            {
                table.BorderBrush = CreateBrush(model.DefaultBorderHex);
                table.BorderThickness = new Thickness(0.75);
            }

            int colCount = model.ColumnWidthsDip.Count;
            if (colCount == 0 && model.Rows.Count > 0)
            {
                foreach (var c in model.Rows[0].Cells) colCount += Math.Max(1, c.GridSpan);
            }
            colCount = Math.Max(1, colCount);

            if (model.ColumnWidthsDip.Count > 0)
            {
                double totalW = 0;
                foreach (var w in model.ColumnWidthsDip) totalW += w;
                double scale = totalW > maxContentWidthDip && totalW > 0 ? maxContentWidthDip / totalW : 1.0;

                foreach (var w in model.ColumnWidthsDip)
                {
                    table.Columns.Add(new TableColumn { Width = new GridLength(Math.Max(20, w * scale)) });
                }
            }
            else
            {
                double equalW = Math.Max(30, maxContentWidthDip / colCount);
                for (int i = 0; i < colCount; i++)
                {
                    table.Columns.Add(new TableColumn { Width = new GridLength(equalW) });
                }
            }

            var borderBrush = !string.IsNullOrEmpty(model.DefaultBorderHex) ? CreateBrush(model.DefaultBorderHex) : null;
            var bodyGroup = new TableRowGroup();
            double approxCellWidth = maxContentWidthDip / colCount;

            foreach (var rowModel in model.Rows)
            {
                var row = new TableRow();
                int occupiedCols = 0;

                foreach (var cellModel in rowModel.Cells)
                {
                    int span = Math.Clamp(cellModel.GridSpan, 1, Math.Max(1, colCount - occupiedCols));
                    occupiedCols += span;

                    var cell = new TableCell
                    {
                        ColumnSpan = span,
                        Padding = new Thickness(6, 4, 6, 4)
                    };

                    if (borderBrush != null)
                    {
                        cell.BorderBrush = borderBrush;
                        cell.BorderThickness = cellModel.IsVerticallyMergedContinue
                            ? new Thickness(0.5, 0, 0.5, 0.5)
                            : new Thickness(0.5);
                    }

                    if (!string.IsNullOrEmpty(cellModel.ShadingHex))
                    {
                        cell.Background = CreateBrush(cellModel.ShadingHex);
                    }
                    else if (rowModel.IsHeader)
                    {
                        cell.Background = CreateBrush("F1F5F9");
                    }

                    if (!cellModel.IsVerticallyMergedContinue)
                    {
                        double cellMaxImgW = (cellModel.WidthDip ?? (approxCellWidth * span)) - 12;
                        cellMaxImgW = Math.Max(40, Math.Min(maxContentWidthDip, cellMaxImgW));

                        if (cellModel.Blocks.Count == 0)
                        {
                            cell.Blocks.Add(new Paragraph { Margin = new Thickness(0) });
                        }
                        else
                        {
                            foreach (var b in cellModel.Blocks)
                            {
                                if (b is DocxParagraph cp)
                                {
                                    var wp = BuildParagraph(cp, cellMaxImgW);
                                    if (rowModel.IsHeader) wp.FontWeight = FontWeights.SemiBold;
                                    cell.Blocks.Add(wp);
                                }
                            }
                        }
                    }

                    row.Cells.Add(cell);
                    if (occupiedCols >= colCount) break;
                }

                bodyGroup.Rows.Add(row);
            }

            table.RowGroups.Add(bodyGroup);
            return table;
        }

        private static Image? CreateImageControl(DocxImage imgModel, double maxContentWidthDip)
        {
            try
            {
                using var ms = new MemoryStream(imgModel.ImageBytes, writable: false);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                if (imgModel.WidthDip > 0)
                {
                    bmp.DecodePixelWidth = Math.Min(1600, Math.Max(32, (int)Math.Ceiling(imgModel.WidthDip * 2.0)));
                }
                bmp.EndInit();
                bmp.Freeze();

                double w = imgModel.WidthDip > 0 ? imgModel.WidthDip : bmp.Width;
                double h = imgModel.HeightDip > 0 ? imgModel.HeightDip : bmp.Height;

                if (w > maxContentWidthDip && w > 0)
                {
                    double ratio = maxContentWidthDip / w;
                    w = maxContentWidthDip;
                    h *= ratio;
                }

                return new Image
                {
                    Source = bmp,
                    Width = Math.Max(1, w),
                    Height = Math.Max(1, h),
                    Stretch = Stretch.Uniform,
                    SnapsToDevicePixels = true
                };
            }
            catch
            {
                return null;
            }
        }

        private static SolidColorBrush CreateBrush(string hex)
        {
            string clean = hex.Trim().TrimStart('#');
            if (clean.Length == 6 &&
                byte.TryParse(clean.AsSpan(0, 2), System.Globalization.NumberStyles.HexNumber, null, out byte r) &&
                byte.TryParse(clean.AsSpan(2, 2), System.Globalization.NumberStyles.HexNumber, null, out byte g) &&
                byte.TryParse(clean.AsSpan(4, 2), System.Globalization.NumberStyles.HexNumber, null, out byte b))
            {
                var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
                brush.Freeze();
                return brush;
            }

            var fallback = new SolidColorBrush(Colors.Black);
            fallback.Freeze();
            return fallback;
        }
    }
}
