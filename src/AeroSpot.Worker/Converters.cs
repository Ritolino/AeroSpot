using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace AeroSpot.Worker
{
    public sealed class InverseBooleanToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool b)
            {
                return b ? Visibility.Collapsed : Visibility.Visible;
            }
            return Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    /// <summary>
    /// Converte ViewportSize per WPF Track in modo da garantire una dimensione minima reale del Thumb
    /// (WPF Track ignora Thumb.MinHeight/MinWidth e usa solo ~8px di sistema, tagliando il Thumb con LayoutClip).
    /// </summary>
    public sealed class MinThumbViewportConverter : IMultiValueConverter
    {
        public double MinThumbLength { get; set; } = 44.0;

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values == null || values.Length < 6)
            {
                return double.NaN;
            }

            if (values[0] is not double viewportSize ||
                values[1] is not double maximum ||
                values[2] is not double minimum ||
                values[3] is not double actualHeight ||
                values[4] is not double actualWidth ||
                values[5] is not Orientation orientation)
            {
                return double.NaN;
            }

            if (double.IsNaN(viewportSize) || double.IsInfinity(viewportSize) || viewportSize <= 0)
            {
                return viewportSize;
            }

            double range = maximum - minimum;
            double trackLength = orientation == Orientation.Vertical ? actualHeight : actualWidth;
            double minLen = MinThumbLength;

            if (range <= 0 || trackLength <= minLen)
            {
                return viewportSize;
            }

            // Formula esatta inversa di WPF Track: thumbLength = trackLength * V / (range + V)
            double minViewport = (minLen * range) / (trackLength - minLen);
            return Math.Max(viewportSize, minViewport);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
