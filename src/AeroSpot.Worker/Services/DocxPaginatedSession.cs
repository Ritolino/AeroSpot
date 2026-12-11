using System;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AeroSpot.Core.Logging;
using AeroSpot.Core.Preview;

namespace AeroSpot.Worker.Services
{
    /// <summary>
    /// Sessione di rendering paginato nativo per documenti Word (.docx/.docm/.dotx).
    /// Esegue la paginazione WPF (FlowDocumentPaginator) su un thread STA dedicato
    /// senza dipendenze Office né blocchi del thread UI principale.
    /// </summary>
    public sealed class DocxPaginatedSession : IPaginatedDocumentSession
    {
        private readonly object _disposeLock = new();
        private readonly Dispatcher _dispatcher;
        private readonly Thread _staThread;
        private readonly double _pageWidthDip;
        private readonly double _pageHeightDip;
        private DocumentPaginator? _paginator;
        private string? _headerText;
        private string? _footerText;
        private bool _disposed;

        public string FilePath { get; }
        public int PageCount { get; private set; }
        public double OriginalWidth { get; }
        public double OriginalHeight { get; }
        public double RenderScale { get; set; }
        public int CurrentPageIndex { get; private set; }

        private DocxPaginatedSession(
            string filePath,
            double widthDip,
            double heightDip,
            double renderScale,
            Dispatcher dispatcher,
            Thread staThread)
        {
            FilePath = filePath;
            _pageWidthDip = widthDip;
            _pageHeightDip = heightDip;
            // Esponi OriginalWidth/Height in punti tipografici (72 DPI, es. 595x842 per A4) come PdfSession,
            // così PreviewWindow calcola la stessa finestra e dimensione foglio dei PDF.
            OriginalWidth = widthDip * (72.0 / 96.0);
            OriginalHeight = heightDip * (72.0 / 96.0);
            RenderScale = renderScale;
            _dispatcher = dispatcher;
            _staThread = staThread;
        }

        public static DocxPaginatedSession? Open(string filePath, DocxRichDocument richDoc, double defaultScale = 2.0)
        {
            if (richDoc == null) return null;

            Dispatcher? staDispatcher = null;
            var readyEvent = new ManualResetEventSlim(false);
            Exception? initException = null;
            int pageCount = 0;
            DocumentPaginator? paginator = null;

            double wDip = richDoc.PageSettings.WidthDip > 100 ? richDoc.PageSettings.WidthDip : 793.7;
            double hDip = richDoc.PageSettings.HeightDip > 100 ? richDoc.PageSettings.HeightDip : 1122.5;

            var thread = new Thread(() =>
            {
                try
                {
                    var flowDoc = DocxFlowDocumentBuilder.Build(richDoc);
                    paginator = ((IDocumentPaginatorSource)flowDoc).DocumentPaginator;
                    paginator.PageSize = new Size(wDip, hDip);
                    paginator.ComputePageCount();
                    pageCount = Math.Max(1, paginator.PageCount);

                    staDispatcher = Dispatcher.CurrentDispatcher;
                    readyEvent.Set();
                    Dispatcher.Run();
                }
                catch (Exception ex)
                {
                    initException = ex;
                    readyEvent.Set();
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Name = "AeroSpot_DocxPaginator";
            thread.Start();

            readyEvent.Wait();

            if (initException != null || staDispatcher == null || paginator == null || pageCount <= 0)
            {
                if (initException != null)
                {
                    AppLogger.Warn($"DocxPaginatedSession: Inizializzazione fallita per {filePath}: {initException.Message}");
                }
                try { staDispatcher?.InvokeShutdown(); } catch { }
                return null;
            }

            return new DocxPaginatedSession(filePath, wDip, hDip, defaultScale, staDispatcher, thread)
            {
                _paginator = paginator,
                PageCount = pageCount,
                _headerText = richDoc.HeaderText,
                _footerText = richDoc.FooterText
            };
        }

        public BitmapSource? RenderPage(int pageIndex, double? customScale = null)
        {
            lock (_disposeLock)
            {
                if (_disposed) return null;
            }

            if (pageIndex < 0) pageIndex = 0;
            if (pageIndex >= PageCount) pageIndex = PageCount - 1;
            CurrentPageIndex = pageIndex;

            double scale = Math.Clamp(customScale ?? RenderScale, 0.25, 3.5);

            try
            {
                if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
                {
                    return null;
                }

                return _dispatcher.Invoke(() =>
                {
                    if (_disposed || _paginator == null) return null;

                    using var docPage = _paginator.GetPage(pageIndex);
                    if (docPage == null || docPage == DocumentPage.Missing || docPage.Visual == null)
                    {
                        return null;
                    }

                    double pageW = docPage.Size.Width > 10 ? docPage.Size.Width : _pageWidthDip;
                    double pageH = docPage.Size.Height > 10 ? docPage.Size.Height : _pageHeightDip;

                    int pixelW = Math.Max(1, (int)Math.Round(pageW * scale));
                    int pixelH = Math.Max(1, (int)Math.Round(pageH * scale));
                    double dpi = 96.0 * scale;

                    var rtb = new RenderTargetBitmap(pixelW, pixelH, dpi, dpi, PixelFormats.Pbgra32);

                    // 1. Sfondo foglio bianco + eventuale header/footer discreto nei margini
                    var bgVisual = new DrawingVisual();
                    using (var dc = bgVisual.RenderOpen())
                    {
                        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, pageW, pageH));

                        if (!string.IsNullOrWhiteSpace(_headerText))
                        {
                            DrawMarginNote(dc, _headerText!, pageW, 24.0);
                        }

                        string footerLine = !string.IsNullOrWhiteSpace(_footerText)
                            ? $"{_footerText}   •   {pageIndex + 1} / {PageCount}"
                            : $"{pageIndex + 1} / {PageCount}";
                        DrawMarginNote(dc, footerLine, pageW, pageH - 30.0);
                    }
                    rtb.Render(bgVisual);

                    // 2. Contenuto reale della pagina paginata da FlowDocumentPaginator
                    rtb.Render(docPage.Visual);
                    rtb.Freeze();
                    return (BitmapSource)rtb;
                });
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"DocxPaginatedSession: Errore render pagina {pageIndex} di {FilePath}: {ex.Message}");
                return null;
            }
        }

        private static void DrawMarginNote(DrawingContext dc, string text, double pageWidthDip, double yDip)
        {
            var ft = new FormattedText(
                text,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface("Segoe UI"),
                10.5,
                new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                1.0)
            {
                MaxTextWidth = Math.Max(80, pageWidthDip - 96),
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };

            double x = Math.Max(48, (pageWidthDip - ft.Width) / 2.0);
            dc.DrawText(ft, new Point(x, yDip));
        }

        public void Dispose()
        {
            lock (_disposeLock)
            {
                if (_disposed) return;
                _disposed = true;
                _paginator = null;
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
