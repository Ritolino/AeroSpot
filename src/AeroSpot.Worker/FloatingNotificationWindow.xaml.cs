using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using AeroSpot.Core.Native;

namespace AeroSpot.Worker
{
    public partial class FloatingNotificationWindow : Window
    {
        private DispatcherTimer? _autoCloseTimer;
        private string? _targetFilePath;
        private Action? _customAction;
        private readonly IntPtr _targetMonitor;
        private volatile bool _isClosed;

        public FloatingNotificationWindow()
        {
            InitializeComponent();
            TxtTitle.Text = AeroSpot.Core.Localization.LocalizationService.Get("Notification_Processing");
            TxtDetail.Text = AeroSpot.Core.Localization.LocalizationService.Get("Notification_Initializing");
            BtnShowInFolder.Content = AeroSpot.Core.Localization.LocalizationService.Get("Notification_OpenFolder");

            _autoCloseTimer = new DispatcherTimer();
            _autoCloseTimer.Tick += AutoCloseTimer_Tick;

            // Individua e blocca il monitor su cui si trova attualmente il puntatore
            Win32.GetCursorPos(out Win32.POINT cursorPt);
            _targetMonitor = Win32.MonitorFromPoint(cursorPt, Win32.MONITOR_DEFAULTTONEAREST);

            Loaded += OnLoaded;
            SizeChanged += (_, _) => PositionInBottomRight();
        }

        private void AutoCloseTimer_Tick(object? sender, EventArgs e)
        {
            _autoCloseTimer?.Stop();
            if (!_isClosed)
            {
                Close();
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _isClosed = true;
            _autoCloseTimer?.Stop();
            base.OnClosed(e);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            PositionInBottomRight();
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            UpdateLayout();
            PositionInBottomRight();
        }

        private bool TryGetTargetMonitorMetrics(out Win32.RECT workRect, out double dpiScaleX, out double dpiScaleY)
        {
            // Keep self-contained (shared with AeroSpot.Tools without linking MonitorDpiHelper.cs)
            // while matching MonitorDpiHelper.GetMonitorMetrics semantics.
            var mi = new Win32.MONITORINFO { cbSize = (uint)Marshal.SizeOf<Win32.MONITORINFO>() };
            IntPtr hMon = _targetMonitor;
            if (hMon == IntPtr.Zero)
            {
                Win32.GetCursorPos(out Win32.POINT pt);
                hMon = Win32.MonitorFromPoint(pt, Win32.MONITOR_DEFAULTTONEAREST);
            }

            dpiScaleX = 1.0;
            dpiScaleY = 1.0;

            if (hMon != IntPtr.Zero && Win32.GetMonitorInfo(hMon, ref mi))
            {
                try
                {
                    if (Win32.GetDpiForMonitor(hMon, Win32.MonitorDpiType.MDT_EFFECTIVE_DPI, out uint dpiX, out uint dpiY) == 0 && dpiX > 0 && dpiY > 0)
                    {
                        dpiScaleX = dpiX / 96.0;
                        dpiScaleY = dpiY / 96.0;
                    }
                    else
                    {
                        IntPtr hWnd = new WindowInteropHelper(this).Handle;
                        PresentationSource? source = PresentationSource.FromVisual(this) ?? (hWnd != IntPtr.Zero ? HwndSource.FromHwnd(hWnd) : null);
                        if (source?.CompositionTarget != null)
                        {
                            dpiScaleX = source.CompositionTarget.TransformToDevice.M11;
                            dpiScaleY = source.CompositionTarget.TransformToDevice.M22;
                        }
                    }
                }
                catch
                {
                }

                if (dpiScaleX <= 0) dpiScaleX = 1.0;
                if (dpiScaleY <= 0) dpiScaleY = 1.0;

                workRect = mi.rcWork;
                return true;
            }

            workRect = default;
            return false;
        }

        public void PositionInBottomRight()
        {
            try
            {
                if (TryGetTargetMonitorMetrics(out Win32.RECT workRect, out double dpiScaleX, out double dpiScaleY))
                {
                    int marginX = (int)Math.Round(16 * dpiScaleX);
                    int marginY = (int)Math.Round(16 * dpiScaleY);

                    IntPtr hWnd = new WindowInteropHelper(this).Handle;
                    if (hWnd != IntPtr.Zero && Win32.GetWindowRect(hWnd, out Win32.RECT winRect))
                    {
                        int physW = winRect.Right - winRect.Left;
                        int physH = winRect.Bottom - winRect.Top;

                        if (physW > 0 && physH > 0)
                        {
                            int targetX = Math.Max(workRect.Left + marginX, workRect.Right - physW - marginX);
                            int targetY = Math.Max(workRect.Top + marginY, workRect.Bottom - physH - marginY);

                            Win32.SetWindowPos(
                                hWnd,
                                IntPtr.Zero,
                                targetX,
                                targetY,
                                0,
                                0,
                                Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
                            return;
                        }
                    }

                    // Fallback pre-rendering con stima in DIPs
                    double workRightDip = workRect.Right / dpiScaleX;
                    double workBottomDip = workRect.Bottom / dpiScaleY;
                    double w = ActualWidth > 0 ? ActualWidth : 340;
                    double h = ActualHeight > 0 ? ActualHeight : 110;
                    Left = Math.Max(workRect.Left / dpiScaleX + 16, workRightDip - w - 16);
                    Top = Math.Max(workRect.Top / dpiScaleY + 16, workBottomDip - h - 16);
                    return;
                }
            }
            catch { }

            var workArea = SystemParameters.WorkArea;
            double fw = ActualWidth > 0 ? ActualWidth : 340;
            double fh = ActualHeight > 0 ? ActualHeight : 110;
            Left = Math.Max(workArea.Left + 16, workArea.Right - fw - 16);
            Top = Math.Max(workArea.Top + 16, workArea.Bottom - fh - 16);
        }

        private void RunOnUi(Action action)
        {
            if (_isClosed) return;

            if (Dispatcher.CheckAccess())
            {
                if (!_isClosed) action();
                return;
            }

            _ = Dispatcher.InvokeAsync(() =>
            {
                if (_isClosed) return;
                action();
            });
        }

        public void UpdateProgress(double percentage, string detailText, string? title = null, string? icon = null)
        {
            RunOnUi(() =>
            {
                _autoCloseTimer?.Stop();
                if (title != null) TxtTitle.Text = title;
                if (icon != null) TxtIcon.Text = icon;
                TxtDetail.Text = detailText;

                ProgressContainer.Visibility = Visibility.Visible;
                BtnShowInFolder.Visibility = Visibility.Collapsed;
                ProgressBar.IsIndeterminate = percentage < 0;
                if (percentage >= 0)
                {
                    ProgressBar.Value = Math.Clamp(percentage, 0, 100);
                }

                UpdateLayout();
                PositionInBottomRight();
            });
        }

        public void SetAction(string title, string detailText, string actionButtonText, Action onActionClicked, string icon = "★", int autoCloseMs = 15000)
        {
            RunOnUi(() =>
            {
                _targetFilePath = null;
                _customAction = onActionClicked;
                TxtIcon.Text = icon;
                TxtTitle.Text = title;
                TxtDetail.Text = detailText;
                ProgressContainer.Visibility = Visibility.Collapsed;
                BtnShowInFolder.Content = actionButtonText;
                BtnShowInFolder.Visibility = Visibility.Visible;

                UpdateLayout();
                PositionInBottomRight();
                if (autoCloseMs > 0)
                {
                    ScheduleAutoClose(autoCloseMs);
                }
            });
        }

        public void SetSuccess(string title, string detailText, string? resultFilePath = null, int autoCloseMs = 4000)
        {
            RunOnUi(() =>
            {
                _customAction = null;
                TxtIcon.Text = "✓";
                TxtTitle.Text = title;
                TxtDetail.Text = detailText;
                ProgressContainer.Visibility = Visibility.Visible;
                ProgressBar.IsIndeterminate = false;
                ProgressBar.Value = 100;
                ProgressBar.Foreground = System.Windows.Media.Brushes.MediumSeaGreen;

                _targetFilePath = resultFilePath;
                if (!string.IsNullOrEmpty(resultFilePath) && File.Exists(resultFilePath))
                {
                    BtnShowInFolder.Content = AeroSpot.Core.Localization.LocalizationService.Get("Notification_OpenFolder");
                    BtnShowInFolder.Visibility = Visibility.Visible;
                }
                else
                {
                    BtnShowInFolder.Visibility = Visibility.Collapsed;
                }

                UpdateLayout();
                PositionInBottomRight();
                ScheduleAutoClose(autoCloseMs);
            });
        }

        public void SetError(string title, string errorMessage)
        {
            RunOnUi(() =>
            {
                _customAction = null;
                TxtIcon.Text = "⚠️";
                TxtTitle.Text = title;
                TxtDetail.Text = errorMessage;
                ProgressContainer.Visibility = Visibility.Visible;
                ProgressBar.IsIndeterminate = false;
                ProgressBar.Value = 100;
                ProgressBar.Foreground = System.Windows.Media.Brushes.Crimson;
                BtnShowInFolder.Visibility = Visibility.Collapsed;

                UpdateLayout();
                PositionInBottomRight();
                ScheduleAutoClose(5000);
            });
        }

        private void ScheduleAutoClose(int milliseconds)
        {
            if (_isClosed || _autoCloseTimer == null) return;
            _autoCloseTimer.Stop();
            _autoCloseTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
            _autoCloseTimer.Start();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            _autoCloseTimer?.Stop();
            Close();
        }

        private void BtnShowInFolder_Click(object sender, RoutedEventArgs e)
        {
            if (_customAction != null)
            {
                _autoCloseTimer?.Stop();
                var action = _customAction;
                _customAction = null;
                BtnShowInFolder.Visibility = Visibility.Collapsed;
                action.Invoke();
                return;
            }

            if (!string.IsNullOrEmpty(_targetFilePath) && File.Exists(_targetFilePath))
            {
                try
                {
                    Process.Start("explorer.exe", $"/select,\"{_targetFilePath}\"");
                }
                catch { }
            }
            Close();
        }

        public static FloatingNotificationWindow Spawn(string initialTitle, string initialIcon = "✨")
        {
            var win = new FloatingNotificationWindow();
            win.TxtTitle.Text = initialTitle;
            win.TxtIcon.Text = initialIcon;
            win.PositionInBottomRight();
            win.Show();
            win.PositionInBottomRight();
            return win;
        }
    }
}
