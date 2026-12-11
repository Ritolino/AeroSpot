using System;
using System.Windows.Media.Imaging;

namespace AeroSpot.Worker.Services
{
    /// <summary>
    /// Astrazione comune per sessioni di visualizzazione documenti paginati (PDFium, DOCX nativo).
    /// </summary>
    public interface IPaginatedDocumentSession : IDisposable
    {
        string FilePath { get; }
        int PageCount { get; }
        double OriginalWidth { get; }
        double OriginalHeight { get; }
        double RenderScale { get; set; }
        int CurrentPageIndex { get; }
        BitmapSource? RenderPage(int pageIndex, double? customScale = null);
    }
}
