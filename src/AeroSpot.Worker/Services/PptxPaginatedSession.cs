using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using AeroSpot.Core.Logging;
using AeroSpot.Core.Preview;

namespace AeroSpot.Worker.Services
{
    /// <summary>
    /// Sessione di rendering slide-by-slide per presentazioni PowerPoint (.pptx/.ppsx/.potx).
    /// Esegue il layout WPF su un thread STA dedicato con cache LRU on-demand in PreviewWindow.
    /// </summary>
    public sealed class PptxPaginatedSession : IPaginatedDocumentSession
    {
        private const double PtToDip = 96.0 / 72.0;

        private readonly object _disposeLock = new();
        private readonly Dispatcher _dispatcher;
        private readonly Thread _staThread;
        private readonly double _slideWidthDip;
        private readonly double _slideHeightDip;
        private PptxRichDocument? _doc;
        private bool _disposed;

        public string FilePath { get; }
        public int PageCount { get; }
        public double OriginalWidth { get; }
        public double OriginalHeight { get; }
        public double RenderScale { get; set; }
        public int CurrentPageIndex { get; private set; }

        private PptxPaginatedSession(
            string filePath,
            PptxRichDocument doc,
            double renderScale,
            Dispatcher dispatcher,
            Thread staThread)
        {
            FilePath = filePath;
            _doc = doc;
            PageCount = doc.Slides.Count;
            _slideWidthDip = doc.SlideWidthDip > 100 ? doc.SlideWidthDip : 1280.0;
            _slideHeightDip = doc.SlideHeightDip > 100 ? doc.SlideHeightDip : 720.0;
            // Normalizza in punti 72 DPI (es. 960x540 per 16:9) così PreviewWindow usa la finestra landscape dei PDF.
            OriginalWidth = _slideWidthDip * (72.0 / 96.0);
            OriginalHeight = _slideHeightDip * (72.0 / 96.0);
            RenderScale = renderScale;
            _dispatcher = dispatcher;
            _staThread = staThread;
        }

        public static PptxPaginatedSession? Open(string filePath, PptxRichDocument? richDoc, double defaultScale = 1.5)
        {
            if (richDoc == null || richDoc.Slides.Count == 0) return null;

            Dispatcher? staDispatcher = null;
            var readyEvent = new ManualResetEventSlim(false);

            var thread = new Thread(() =>
            {
                staDispatcher = Dispatcher.CurrentDispatcher;
                readyEvent.Set();
                Dispatcher.Run();
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Name = "AeroSpot_PptxRenderer";
            thread.Start();

            readyEvent.Wait();

            if (staDispatcher == null) return null;

            return new PptxPaginatedSession(filePath, richDoc, defaultScale, staDispatcher, thread);
        }

        public BitmapSource? RenderPage(int pageIndex, double? customScale = null)
        {
            lock (_disposeLock)
            {
                if (_disposed || _doc == null) return null;
            }

            if (pageIndex < 0) pageIndex = 0;
            if (pageIndex >= PageCount) pageIndex = PageCount - 1;
            CurrentPageIndex = pageIndex;

            double scale = Math.Clamp(customScale ?? RenderScale, 0.25, 2.5);

            try
            {
                if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished) return null;

                return _dispatcher.Invoke(() =>
                {
                    if (_disposed || _doc == null || pageIndex < 0 || pageIndex >= _doc.Slides.Count) return null;

                    var slide = _doc.Slides[pageIndex];
                    var canvas = BuildSlideVisual(slide);

                    var bounds = new Size(_slideWidthDip, _slideHeightDip);
                    canvas.Measure(bounds);
                    canvas.Arrange(new Rect(bounds));
                    canvas.UpdateLayout();

                    int pixelW = Math.Max(1, (int)Math.Round(_slideWidthDip * scale));
                    int pixelH = Math.Max(1, (int)Math.Round(_slideHeightDip * scale));
                    double dpi = 96.0 * scale;

                    var rtb = new RenderTargetBitmap(pixelW, pixelH, dpi, dpi, PixelFormats.Pbgra32);
                    rtb.Render(canvas);
                    rtb.Freeze();
                    return (BitmapSource)rtb;
                });
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"PptxPaginatedSession: Errore render slide {pageIndex + 1} di {FilePath}: {ex.Message}");
                return null;
            }
        }

        private Canvas BuildSlideVisual(PptxSlide slide)
        {
            var canvas = new Canvas
            {
                Width = _slideWidthDip,
                Height = _slideHeightDip,
                ClipToBounds = true,
                Background = CreateBrush(slide.BackgroundColorHex ?? "FFFFFF")
            };

            if (slide.BackgroundImageBytes != null && slide.BackgroundImageBytes.Length > 0)
            {
                var bgImg = DecodeFrozenBitmap(slide.BackgroundImageBytes, 1920);
                if (bgImg != null)
                {
                    var imgCtrl = new Image
                    {
                        Source = bgImg,
                        Width = _slideWidthDip,
                        Height = _slideHeightDip,
                        Stretch = Stretch.UniformToFill
                    };
                    RenderOptions.SetBitmapScalingMode(imgCtrl, BitmapScalingMode.HighQuality);
                    canvas.Children.Add(imgCtrl);
                }
            }

            foreach (var elem in slide.Elements)
            {
                FrameworkElement? visual = elem switch
                {
                    PptxShapeElement shape => BuildShapeVisual(shape),
                    PptxImageElement img => BuildImageVisual(img),
                    PptxTableElement tbl => BuildTableVisual(tbl),
                    _ => null
                };

                if (visual == null) continue;

                Canvas.SetLeft(visual, elem.X);
                Canvas.SetTop(visual, elem.Y);

                if (Math.Abs(elem.RotationDeg) > 0.1)
                {
                    visual.RenderTransformOrigin = new Point(0.5, 0.5);
                    visual.RenderTransform = new RotateTransform(elem.RotationDeg);
                }

                canvas.Children.Add(visual);
            }

            return canvas;
        }

        private static FrameworkElement BuildShapeVisual(PptxShapeElement shape)
        {
            var fillBrush = !string.IsNullOrEmpty(shape.FillColorHex)
                ? CreateBrush(shape.FillColorHex!, shape.FillOpacity)
                : Brushes.Transparent;
            var strokeBrush = !string.IsNullOrEmpty(shape.StrokeColorHex) && shape.StrokeThicknessDip > 0
                ? CreateBrush(shape.StrokeColorHex!)
                : null;

            FrameworkElement? textContent = shape.Paragraphs.Count > 0 ? BuildParagraphsStack(shape.Paragraphs) : null;

            if (string.Equals(shape.PresetGeometry, "ellipse", StringComparison.OrdinalIgnoreCase))
            {
                var grid = new Grid { Width = shape.Width, Height = shape.Height };
                grid.Children.Add(new Ellipse
                {
                    Fill = fillBrush,
                    Stroke = strokeBrush,
                    StrokeThickness = shape.StrokeThicknessDip
                });
                if (textContent != null)
                {
                    textContent.Margin = new Thickness(shape.PaddingLeftDip, shape.PaddingTopDip, shape.PaddingRightDip, shape.PaddingBottomDip);
                    textContent.VerticalAlignment = shape.VerticalCenter ? VerticalAlignment.Center : VerticalAlignment.Top;
                    grid.Children.Add(textContent);
                }
                return grid;
            }

            if (string.Equals(shape.PresetGeometry, "line", StringComparison.OrdinalIgnoreCase) && strokeBrush != null)
            {
                return new Line
                {
                    X1 = 0,
                    Y1 = 0,
                    X2 = shape.Width,
                    Y2 = shape.Height,
                    Stroke = strokeBrush,
                    StrokeThickness = Math.Max(1.0, shape.StrokeThicknessDip)
                };
            }

            double cornerRadius = shape.PresetGeometry.Contains("round", StringComparison.OrdinalIgnoreCase) ? Math.Min(18, Math.Min(shape.Width, shape.Height) * 0.15) : 0;
            var border = new Border
            {
                Width = shape.Width,
                Height = shape.Height,
                Background = fillBrush,
                BorderBrush = strokeBrush,
                BorderThickness = strokeBrush != null ? new Thickness(shape.StrokeThicknessDip) : new Thickness(0),
                CornerRadius = new CornerRadius(cornerRadius),
                Padding = new Thickness(shape.PaddingLeftDip, shape.PaddingTopDip, shape.PaddingRightDip, shape.PaddingBottomDip)
            };

            if (textContent != null)
            {
                textContent.VerticalAlignment = shape.VerticalCenter ? VerticalAlignment.Center : VerticalAlignment.Top;
                border.Child = textContent;
            }

            return border;
        }

        private static FrameworkElement? BuildImageVisual(PptxImageElement img)
        {
            var bmp = DecodeFrozenBitmap(img.ImageBytes, 1920);
            if (bmp == null) return null;

            var ctrl = new Image
            {
                Source = bmp,
                Width = img.Width,
                Height = img.Height,
                Stretch = Stretch.Fill,
                SnapsToDevicePixels = true
            };
            RenderOptions.SetBitmapScalingMode(ctrl, BitmapScalingMode.HighQuality);
            return ctrl;
        }

        private static FrameworkElement BuildTableVisual(PptxTableElement tbl)
        {
            int colCount = tbl.ColumnWidthsDip.Count > 0 ? tbl.ColumnWidthsDip.Count : (tbl.Rows.Count > 0 ? tbl.Rows[0].Cells.Count : 1);
            colCount = Math.Max(1, colCount);

            var grid = new Grid
            {
                Width = tbl.Width,
                MinHeight = tbl.Height
            };

            if (tbl.ColumnWidthsDip.Count > 0)
            {
                foreach (var cw in tbl.ColumnWidthsDip)
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(10, cw), GridUnitType.Pixel) });
                }
            }
            else
            {
                for (int c = 0; c < colCount; c++)
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                }
            }

            var borderBrush = CreateBrush(tbl.BorderColorHex ?? "CBD5E1");

            for (int rIdx = 0; rIdx < tbl.Rows.Count; rIdx++)
            {
                var rowModel = tbl.Rows[rIdx];
                grid.RowDefinitions.Add(new RowDefinition
                {
                    Height = rowModel.HeightDip.HasValue && rowModel.HeightDip.Value > 8
                        ? new GridLength(rowModel.HeightDip.Value, GridUnitType.Pixel)
                        : GridLength.Auto
                });

                int colIdx = 0;
                foreach (var cellModel in rowModel.Cells)
                {
                    if (colIdx >= colCount) break;
                    int span = Math.Clamp(cellModel.GridSpan, 1, colCount - colIdx);

                    var cellBorder = new Border
                    {
                        Background = !string.IsNullOrEmpty(cellModel.FillColorHex) ? CreateBrush(cellModel.FillColorHex!) : Brushes.Transparent,
                        BorderBrush = borderBrush,
                        BorderThickness = new Thickness(0.6),
                        Padding = new Thickness(6, 4, 6, 4)
                    };

                    if (cellModel.Paragraphs.Count > 0 && !cellModel.IsVerticallyMergedContinue)
                    {
                        cellBorder.Child = BuildParagraphsStack(cellModel.Paragraphs);
                    }

                    Grid.SetRow(cellBorder, rIdx);
                    Grid.SetColumn(cellBorder, colIdx);
                    if (span > 1) Grid.SetColumnSpan(cellBorder, span);
                    grid.Children.Add(cellBorder);

                    colIdx += span;
                }
            }

            return grid;
        }

        private static StackPanel BuildParagraphsStack(System.Collections.Generic.List<PptxParagraph> paragraphs)
        {
            var stack = new StackPanel { Orientation = Orientation.Vertical };

            foreach (var pModel in paragraphs)
            {
                var tb = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(pModel.IndentLeftPt * PtToDip, pModel.SpaceBeforePt * PtToDip, 0, pModel.SpaceAfterPt * PtToDip),
                    TextAlignment = pModel.Alignment switch
                    {
                        DocxTextAlignment.Center => TextAlignment.Center,
                        DocxTextAlignment.Right => TextAlignment.Right,
                        DocxTextAlignment.Justify => TextAlignment.Justify,
                        _ => TextAlignment.Left
                    }
                };

                if (!string.IsNullOrEmpty(pModel.BulletPrefix))
                {
                    var bulletRun = new Run(pModel.BulletPrefix) { FontWeight = FontWeights.SemiBold };
                    if (pModel.Runs.Count > 0)
                    {
                        if (pModel.Runs[0].FontSizePt.HasValue) bulletRun.FontSize = pModel.Runs[0].FontSizePt!.Value * PtToDip;
                        if (!string.IsNullOrEmpty(pModel.Runs[0].ColorHex)) bulletRun.Foreground = CreateBrush(pModel.Runs[0].ColorHex!);
                    }
                    tb.Inlines.Add(bulletRun);
                }

                if (pModel.Runs.Count == 0)
                {
                    tb.Inlines.Add(new Run(" "));
                    tb.FontSize = 10;
                }
                else
                {
                    foreach (var rModel in pModel.Runs)
                    {
                        if (rModel.IsLineBreak)
                        {
                            tb.Inlines.Add(new LineBreak());
                            continue;
                        }

                        var run = new Run(rModel.Text);
                        if (!string.IsNullOrWhiteSpace(rModel.FontFamily))
                            run.FontFamily = new FontFamily($"{rModel.FontFamily}, Calibri, Segoe UI, Arial");
                        if (rModel.FontSizePt.HasValue && rModel.FontSizePt.Value > 0)
                            run.FontSize = rModel.FontSizePt.Value * PtToDip;
                        if (rModel.Bold) run.FontWeight = FontWeights.Bold;
                        if (rModel.Italic) run.FontStyle = FontStyles.Italic;
                        if (rModel.Underline) run.TextDecorations = TextDecorations.Underline;
                        if (!string.IsNullOrEmpty(rModel.ColorHex)) run.Foreground = CreateBrush(rModel.ColorHex!);

                        tb.Inlines.Add(run);
                    }
                }

                stack.Children.Add(tb);
            }

            return stack;
        }

        private static BitmapImage? DecodeFrozenBitmap(byte[] bytes, int maxDecodeWidth)
        {
            try
            {
                using var ms = new MemoryStream(bytes, writable: false);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = maxDecodeWidth;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private static SolidColorBrush CreateBrush(string hex, double opacity = 1.0)
        {
            string clean = hex.Trim().TrimStart('#');
            if (clean.Length == 6 &&
                byte.TryParse(clean.AsSpan(0, 2), System.Globalization.NumberStyles.HexNumber, null, out byte r) &&
                byte.TryParse(clean.AsSpan(2, 2), System.Globalization.NumberStyles.HexNumber, null, out byte g) &&
                byte.TryParse(clean.AsSpan(4, 2), System.Globalization.NumberStyles.HexNumber, null, out byte b))
            {
                byte a = (byte)Math.Clamp((int)Math.Round(opacity * 255), 0, 255);
                var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
                brush.Freeze();
                return brush;
            }

            var fallback = new SolidColorBrush(Colors.White);
            fallback.Freeze();
            return fallback;
        }

        public void Dispose()
        {
            lock (_disposeLock)
            {
                if (_disposed) return;
                _disposed = true;
                _doc = null;
            }

            try
            {
                if (!_dispatcher.HasShutdownStarted && !_dispatcher.HasShutdownFinished)
                {
                    _dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                }
            }
            catch { }
        }
    }
}
