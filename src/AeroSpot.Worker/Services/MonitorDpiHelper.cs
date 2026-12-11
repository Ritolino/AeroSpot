using System;
using System.Runtime.InteropServices;
using System.Windows;
using AeroSpot.Core.Native;

namespace AeroSpot.Worker.Services
{
    public sealed record MonitorMetrics(
        int WorkLeftPx,
        int WorkTopPx,
        int WorkWidthPx,
        int WorkHeightPx,
        double DpiScaleX,
        double DpiScaleY)
    {
        public double WorkWidthDip => DpiScaleX > 0 ? WorkWidthPx / DpiScaleX : WorkWidthPx;
        public double WorkHeightDip => DpiScaleY > 0 ? WorkHeightPx / DpiScaleY : WorkHeightPx;
        public double AspectRatio => WorkHeightDip > 0 ? WorkWidthDip / WorkHeightDip : 16.0 / 9.0;
        public bool IsUltrawide => AspectRatio > 2.0;
        public double EffectiveContentWidthDip => IsUltrawide ? Math.Min(WorkWidthDip, WorkHeightDip * 1.95) : WorkWidthDip;
    }

    public static class MonitorDpiHelper
    {
        public static MonitorMetrics GetMonitorMetricsFromPoint(Win32.POINT pt)
        {
            IntPtr hMonitor = Win32.MonitorFromPoint(pt, Win32.MONITOR_DEFAULTTONEAREST);
            return GetMonitorMetrics(hMonitor);
        }

        public static MonitorMetrics GetMonitorMetricsFromCursor()
        {
            Win32.GetCursorPos(out Win32.POINT pt);
            return GetMonitorMetricsFromPoint(pt);
        }

        public static MonitorMetrics GetMonitorMetricsFromWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return GetMonitorMetricsFromCursor();
            }

            IntPtr hMonitor = Win32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST);
            return GetMonitorMetrics(hMonitor);
        }

        public static MonitorMetrics GetMonitorMetrics(IntPtr hMonitor)
        {
            var mi = new Win32.MONITORINFO { cbSize = (uint)Marshal.SizeOf<Win32.MONITORINFO>() };
            if (hMonitor == IntPtr.Zero || !Win32.GetMonitorInfo(hMonitor, ref mi))
            {
                return new MonitorMetrics(0, 0, 1920, 1080, 1.0, 1.0);
            }

            double dpiScaleX = 1.0;
            double dpiScaleY = 1.0;

            try
            {
                if (Win32.GetDpiForMonitor(hMonitor, Win32.MonitorDpiType.MDT_EFFECTIVE_DPI, out uint dpiX, out uint dpiY) == 0 && dpiX > 0 && dpiY > 0)
                {
                    dpiScaleX = dpiX / 96.0;
                    dpiScaleY = dpiY / 96.0;
                }
            }
            catch
            {
            }

            if (dpiScaleX <= 0) dpiScaleX = 1.0;
            if (dpiScaleY <= 0) dpiScaleY = 1.0;

            int workWidthPx = Math.Max(1, mi.rcWork.Right - mi.rcWork.Left);
            int workHeightPx = Math.Max(1, mi.rcWork.Bottom - mi.rcWork.Top);

            return new MonitorMetrics(
                mi.rcWork.Left,
                mi.rcWork.Top,
                workWidthPx,
                workHeightPx,
                dpiScaleX,
                dpiScaleY);
        }

        public static int GetMaxPreviewDecodeDimension()
        {
            Win32.GetCursorPos(out Win32.POINT pt);
            IntPtr hMonitor = Win32.MonitorFromPoint(pt, Win32.MONITOR_DEFAULTTONEAREST);
            var mi = new Win32.MONITORINFO { cbSize = (uint)Marshal.SizeOf<Win32.MONITORINFO>() };

            if (hMonitor != IntPtr.Zero && Win32.GetMonitorInfo(hMonitor, ref mi))
            {
                int physW = Math.Max(0, mi.rcMonitor.Right - mi.rcMonitor.Left);
                int physH = Math.Max(0, mi.rcMonitor.Bottom - mi.rcMonitor.Top);
                return ComputePreviewDecodeDimension(Math.Max(physW, physH));
            }

            return ComputePreviewDecodeDimension(1920);
        }

        public static int ComputePreviewDecodeDimension(int maxMonitorPhysicalAxis)
            => Math.Clamp(maxMonitorPhysicalAxis, 2560, 4096);

        public static double ComputePdfRenderScale(double dpiScale)
            => Math.Clamp(2.0 * Math.Max(1.0, dpiScale / 1.25), 2.0, 3.0);

        public static (double LeftOffsetDip, double TopOffsetDip, double WidthDip, double MaxHeightDip) ComputeSpotlightBounds(MonitorMetrics m)
        {
            double widthDip = m.WorkWidthDip < 712 ? Math.Max(420, m.WorkWidthDip - 32) : 680.0;
            double maxHeightDip = Math.Clamp(m.WorkHeightDip * 0.72, 360, 560);
            double leftOffsetDip = Math.Max(0, (m.WorkWidthDip - widthDip) / 2.0);
            double topOffsetDip = Math.Clamp(m.WorkHeightDip * 0.16, 16, Math.Max(16, m.WorkHeightDip - maxHeightDip - 24));
            return (leftOffsetDip, topOffsetDip, widthDip, maxHeightDip);
        }

        public static (double LeftOffsetDip, double TopOffsetDip, double WidthDip, double HeightDip) ComputeSettingsBounds(MonitorMetrics m)
        {
            double widthDip = m.WorkWidthDip < 560
                ? Math.Max(360, m.WorkWidthDip * 0.96)
                : Math.Clamp(708.0, 560.0, Math.Max(560.0, m.WorkWidthDip * 0.94));
            double heightDip = m.WorkHeightDip < 460
                ? Math.Max(320, m.WorkHeightDip * 0.94)
                : Math.Clamp(758.0, 460.0, Math.Max(460.0, m.WorkHeightDip * 0.92));
            double leftOffsetDip = Math.Max(0, (m.WorkWidthDip - widthDip) / 2.0);
            double topOffsetDip = Math.Max(0, (m.WorkHeightDip - heightDip) / 2.0);
            return (leftOffsetDip, topOffsetDip, widthDip, heightDip);
        }

        public static (int X, int Y, int WidthPx, int HeightPx) ComputePhysicalRect(
            MonitorMetrics m,
            double leftOffsetDip,
            double topOffsetDip,
            double widthDip,
            double heightDip)
        {
            double scaleX = m.DpiScaleX > 0 ? m.DpiScaleX : 1.0;
            double scaleY = m.DpiScaleY > 0 ? m.DpiScaleY : 1.0;

            int x = m.WorkLeftPx + (int)Math.Round(leftOffsetDip * scaleX);
            int y = m.WorkTopPx + (int)Math.Round(topOffsetDip * scaleY);
            int widthPx = Math.Max(1, (int)Math.Round(widthDip * scaleX));
            int heightPx = Math.Max(1, (int)Math.Round(heightDip * scaleY));
            return (x, y, widthPx, heightPx);
        }

        public static void PositionWindowOnMonitor(
            Window window,
            IntPtr hwnd,
            MonitorMetrics m,
            double leftOffsetDip,
            double topOffsetDip,
            double widthDip,
            double heightDip,
            bool setSize = true)
        {
            var rect = ComputePhysicalRect(m, leftOffsetDip, topOffsetDip, widthDip, heightDip);

            if (hwnd != IntPtr.Zero)
            {
                uint flags = Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | (setSize ? 0u : Win32.SWP_NOSIZE);
                Win32.SetWindowPos(
                    hwnd,
                    IntPtr.Zero,
                    rect.X,
                    rect.Y,
                    setSize ? rect.WidthPx : 0,
                    setSize ? rect.HeightPx : 0,
                    flags);
            }
            else
            {
                double scaleX = m.DpiScaleX > 0 ? m.DpiScaleX : 1.0;
                double scaleY = m.DpiScaleY > 0 ? m.DpiScaleY : 1.0;

                window.Left = (m.WorkLeftPx / scaleX) + leftOffsetDip;
                window.Top = (m.WorkTopPx / scaleY) + topOffsetDip;
                if (setSize)
                {
                    window.Width = widthDip;
                    window.Height = heightDip;
                }
            }
        }
    }
}
