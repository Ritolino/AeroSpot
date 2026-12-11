using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AeroSpot.Core.Native;

namespace AeroSpot.Worker.Services
{
    public static class IconService
    {
        private static readonly ConcurrentDictionary<string, ImageSource?> _cache = new ConcurrentDictionary<string, ImageSource?>(StringComparer.OrdinalIgnoreCase);

        private sealed record StaIconRequest(string ParsingName, int Size, TaskCompletionSource<ImageSource?> Tcs);
        private static readonly BlockingCollection<StaIconRequest> _staQueue = new BlockingCollection<StaIconRequest>();
        private static readonly object _staThreadLock = new object();
        private static Thread? _staWorkerThread;
        private static readonly object _vectorIconLock = new object();

        public static void TrimCache()
        {
            _cache.Clear();
        }

        private static void EnsureStaWorkerStarted()
        {
            if (_staWorkerThread != null) return;
            lock (_staThreadLock)
            {
                if (_staWorkerThread != null) return;
                var t = new Thread(StaWorkerLoop)
                {
                    IsBackground = true,
                    Name = "AeroSpot_IconService_STA"
                };
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
                _staWorkerThread = t;
            }
        }

        private static void StaWorkerLoop()
        {
            foreach (var req in _staQueue.GetConsumingEnumerable())
            {
                try
                {
                    req.Tcs.TrySetResult(LoadShellItemIconInternal(req.ParsingName, req.Size));
                }
                catch
                {
                    req.Tcs.TrySetResult(null);
                }
            }
        }

        public static ImageSource? GetIcon(string path, string category)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;

            string key;
            if (path.StartsWith("shell:AppsFolder", StringComparison.OrdinalIgnoreCase))
            {
                key = path;
            }
            else if (category == "Cartella" || Directory.Exists(path))
            {
                key = ":folder:";
            }
            else if (category is "Calcolatrice" or "Calculator")
            {
                return GetCalculatorIcon();
            }
            else if (category is "Conversione" or "Conversion")
            {
                return GetConversionIcon();
            }
            else if (path.StartsWith("aerospot:settings", StringComparison.OrdinalIgnoreCase))
            {
                return GetAeroSpotSettingsIcon();
            }
            else if (category is "Impostazioni" or "Settings" || path.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase))
            {
                return GetSettingsIcon();
            }
            else if (category is "Ricerca" or "Search")
            {
                return GetSearchIcon();
            }
            else if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                key = path;
            }
            else
            {
                key = Path.GetExtension(path).ToLowerInvariant();
                if (string.IsNullOrEmpty(key)) key = ":file:";
            }

            return _cache.GetOrAdd(key, _ => LoadNativeIcon(path, category));
        }

        private static ImageSource? LoadNativeIcon(string path, string category)
        {
            const uint ShgfiLargeIcon = 0x00000000;

            // 0. Cartelle: recupera l'icona di cartella di sistema tramite attributo FILE_ATTRIBUTE_DIRECTORY
            if (category == "Cartella" || path == ":folder:" || Directory.Exists(path))
            {
                try
                {
                    var shinfo = new Win32.SHFILEINFO();
                    uint flags = Win32.SHGFI_ICON | ShgfiLargeIcon | Win32.SHGFI_USEFILEATTRIBUTES;
                    const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;

                    IntPtr res = Win32.SHGetFileInfo("folder", FILE_ATTRIBUTE_DIRECTORY, ref shinfo, (uint)Marshal.SizeOf(shinfo), flags);
                    if (res != IntPtr.Zero && shinfo.hIcon != IntPtr.Zero)
                    {
                        try
                        {
                            var img = Imaging.CreateBitmapSourceFromHIcon(shinfo.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            img.Freeze();
                            return img;
                        }
                        finally
                        {
                            Win32.DestroyIcon(shinfo.hIcon);
                        }
                    }
                }
                catch { }
            }

            // 1. Per app UWP / Store, .exe, .lnk e file/cartelle esistenti usa IShellItemImageFactory a 64x64
            bool isUwp = path.StartsWith("shell:AppsFolder", StringComparison.OrdinalIgnoreCase);
            bool isAppOrShortcut = path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
            bool existsOnDisk = File.Exists(path) || Directory.Exists(path);

            if (isUwp || isAppOrShortcut || existsOnDisk)
            {
                var shellIcon = LoadShellItemIcon(path, 64);
                if (shellIcon != null) return shellIcon;
            }

            // 2. Fallback da SHGetFileInfo (32x32 large icon per evitare upscaling su 4K)
            try
            {
                var shinfo = new Win32.SHFILEINFO();
                uint flags = Win32.SHGFI_ICON | ShgfiLargeIcon;

                if (!existsOnDisk)
                {
                    flags |= Win32.SHGFI_USEFILEATTRIBUTES;
                }

                IntPtr res = Win32.SHGetFileInfo(path, 0, ref shinfo, (uint)Marshal.SizeOf(shinfo), flags);
                if (res != IntPtr.Zero && shinfo.hIcon != IntPtr.Zero)
                {
                    try
                    {
                        var img = Imaging.CreateBitmapSourceFromHIcon(shinfo.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        img.Freeze();
                        return img;
                    }
                    finally
                    {
                        Win32.DestroyIcon(shinfo.hIcon);
                    }
                }
            }
            catch { }

            return null;
        }

        private static ImageSource? LoadShellItemIcon(string parsingName, int size = 64)
        {
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                return LoadShellItemIconInternal(parsingName, size);
            }

            EnsureStaWorkerStarted();
            var tcs = new TaskCompletionSource<ImageSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _staQueue.Add(new StaIconRequest(parsingName, size, tcs));
            return tcs.Task.Wait(1200) ? tcs.Task.Result : null;
        }

        private static ImageSource? LoadShellItemIconInternal(string parsingName, int size = 64)
        {
            try
            {
                Win32.SHCreateItemFromParsingName(parsingName, IntPtr.Zero, Win32.IID_IShellItemImageFactory, out object itemObj);
                if (itemObj is Win32.IShellItemImageFactory factory)
                {
                    var iconSize = new Win32.SIZE(size, size);
                    int hr = factory.GetImage(iconSize, Win32.SIIGBF.SIIGBF_RESIZETOFIT | Win32.SIIGBF.SIIGBF_ICONONLY, out IntPtr hBitmap);
                    if (hr == 0 && hBitmap != IntPtr.Zero)
                    {
                        try
                        {
                            var img = Imaging.CreateBitmapSourceFromHBitmap(hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            img.Freeze();
                            return img;
                        }
                        finally
                        {
                            Win32.DeleteObject(hBitmap);
                        }
                    }
                }
            }
            catch { }

            return null;
        }

        private static ImageSource? _calcIcon;
        private static ImageSource? _convIcon;
        private static ImageSource? _settingsIcon;
        private static ImageSource? _aeroSpotSettingsIcon;
        private static ImageSource? _searchIcon;

        private static SolidColorBrush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Pen CreateFrozenPen(Color color, double thickness)
        {
            var pen = new Pen(CreateFrozenBrush(color), thickness);
            pen.Freeze();
            return pen;
        }

        private static DrawingImage CreateFrozenDrawingImage(Action<DrawingContext> draw)
        {
            var group = new DrawingGroup();
            using (var dc = group.Open())
            {
                draw(dc);
            }
            group.Freeze();
            var drawingImage = new DrawingImage(group);
            drawingImage.Freeze();
            return drawingImage;
        }

        private static ImageSource? CreateTextBadgeIcon(Color bg, Color fg, string symbol, Point textOrigin)
        {
            try
            {
                return CreateFrozenDrawingImage(dc =>
                {
                    var bgBrush = CreateFrozenBrush(bg);
                    var borderPen = CreateFrozenPen(fg, 1.2);
                    dc.DrawRoundedRectangle(bgBrush, borderPen, new Rect(1, 1, 18, 18), 3, 3);

                    var textBrush = CreateFrozenBrush(fg);
                    var font = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                    var formattedText = new FormattedText(symbol, System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, font, 11, textBrush, 1.0);
                    dc.DrawText(formattedText, textOrigin);
                });
            }
            catch
            {
                return null;
            }
        }

        private static ImageSource? CreateGearIcon(Color bg, Color fg)
        {
            try
            {
                return CreateFrozenDrawingImage(dc =>
                {
                    var bgBrush = CreateFrozenBrush(bg);
                    var borderPen = CreateFrozenPen(fg, 1.2);
                    dc.DrawRoundedRectangle(bgBrush, borderPen, new Rect(1, 1, 18, 18), 3, 3);

                    var gearPen = CreateFrozenPen(fg, 1.4);
                    dc.DrawEllipse(null, gearPen, new Point(10, 10), 3.5, 3.5);
                    for (int i = 0; i < 4; i++)
                    {
                        double angle = i * Math.PI / 2.0;
                        dc.DrawLine(gearPen, new Point(10 + Math.Cos(angle) * 4.2, 10 + Math.Sin(angle) * 4.2),
                                             new Point(10 + Math.Cos(angle) * 6.2, 10 + Math.Sin(angle) * 6.2));
                        double diag = angle + Math.PI / 4.0;
                        dc.DrawLine(gearPen, new Point(10 + Math.Cos(diag) * 4.2, 10 + Math.Sin(diag) * 4.2),
                                             new Point(10 + Math.Cos(diag) * 6.2, 10 + Math.Sin(diag) * 6.2));
                    }
                });
            }
            catch
            {
                return null;
            }
        }

        public static ImageSource? GetCalculatorIcon()
        {
            if (_calcIcon != null) return _calcIcon;
            lock (_vectorIconLock)
            {
                return _calcIcon ??= CreateTextBadgeIcon(
                    Color.FromRgb(30, 74, 56),
                    Color.FromRgb(78, 201, 176),
                    "=",
                    new Point(6, 3));
            }
        }

        public static ImageSource? GetConversionIcon()
        {
            if (_convIcon != null) return _convIcon;
            lock (_vectorIconLock)
            {
                return _convIcon ??= CreateTextBadgeIcon(
                    Color.FromRgb(75, 46, 88),
                    Color.FromRgb(220, 220, 170),
                    "⇄",
                    new Point(4, 2));
            }
        }

        public static ImageSource? GetAeroSpotSettingsIcon()
        {
            if (_aeroSpotSettingsIcon != null) return _aeroSpotSettingsIcon;
            lock (_vectorIconLock)
            {
                return _aeroSpotSettingsIcon ??= CreateGearIcon(
                    Color.FromRgb(12, 74, 110),  // #0C4A6E
                    Color.FromRgb(56, 189, 248)); // #38BDF8
            }
        }

        public static ImageSource? GetSettingsIcon()
        {
            if (_settingsIcon != null) return _settingsIcon;
            lock (_vectorIconLock)
            {
                return _settingsIcon ??= CreateGearIcon(
                    Color.FromRgb(45, 55, 72),
                    Color.FromRgb(167, 139, 250));
            }
        }

        public static ImageSource? GetSearchIcon()
        {
            if (_searchIcon != null) return _searchIcon;
            lock (_vectorIconLock)
            {
                if (_searchIcon != null) return _searchIcon;
                try
                {
                    _searchIcon = CreateFrozenDrawingImage(dc =>
                    {
                        var bgBrush = CreateFrozenBrush(Color.FromRgb(30, 41, 59));
                        var borderPen = CreateFrozenPen(Color.FromRgb(148, 163, 184), 1.2);
                        dc.DrawRoundedRectangle(bgBrush, borderPen, new Rect(1, 1, 18, 18), 3, 3);

                        var lensPen = CreateFrozenPen(Color.FromRgb(148, 163, 184), 1.4);
                        dc.DrawEllipse(null, lensPen, new Point(8.5, 8.5), 3.5, 3.5);
                        dc.DrawLine(lensPen, new Point(11, 11), new Point(14.5, 14.5));
                    });
                    return _searchIcon;
                }
                catch
                {
                    return null;
                }
            }
        }
    }
}
