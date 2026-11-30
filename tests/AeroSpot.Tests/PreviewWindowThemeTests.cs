using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using AeroSpot.Worker;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AeroSpot.Tests
{
    [TestClass]
    public class PreviewWindowThemeTests
    {
        private static Color ColorFromHex(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is T typed)
                {
                    yield return typed;
                }

                foreach (T nested in FindVisualChildren<T>(child))
                {
                    yield return nested;
                }
            }
        }

        [TestMethod]
        public void PreviewWindow_InstantiatesInSta_AndAppliesGraphiteTokensAndSharedContextMenu()
        {
            StaTestRunner.Run(() =>
            {
                var window = new PreviewWindow();
                try
                {
                    var shadowBorder = window.Content as Border;
                    Assert.IsNotNull(shadowBorder, "PreviewWindow.Content must be the outer shadow Border.");

                    var windowBorder = shadowBorder.Child as Border;
                    Assert.IsNotNull(windowBorder, "Shadow Border must wrap the main Graphite window Border.");

                    var bgBrush = windowBorder.Background as SolidColorBrush;
                    var borderBrush = windowBorder.BorderBrush as SolidColorBrush;
                    Assert.IsNotNull(bgBrush);
                    Assert.IsNotNull(borderBrush);
                    Assert.AreEqual(ColorFromHex("#1E1E1E"), bgBrush.Color, "PreviewWindow outer Background must match BgWindowBrush (#1E1E1E).");
                    Assert.AreEqual(ColorFromHex("#3D3D42"), borderBrush.Color, "PreviewWindow outer BorderBrush must match BorderWindowBrush (#3D3D42).");

                    var outerGrid = windowBorder.Child as Grid;
                    Assert.IsNotNull(outerGrid);
                    var clippedGrid = outerGrid.Children.OfType<Grid>().FirstOrDefault(g => g.ClipToBounds);
                    Assert.IsNotNull(clippedGrid, "Clipped content Grid must exist.");

                    Border? header = clippedGrid.Children.OfType<Border>().FirstOrDefault(b => Grid.GetRow(b) == 0);
                    Border? footer = clippedGrid.Children.OfType<Border>().FirstOrDefault(b => Grid.GetRow(b) == 2);
                    Assert.IsNotNull(header, "Header Border at Grid.Row=0 must exist.");
                    Assert.IsNotNull(footer, "Footer Border at Grid.Row=2 must exist.");

                    Assert.AreEqual(ColorFromHex("#181818"), ((SolidColorBrush)header.Background).Color, "Header Background must match BgChromeBrush (#181818).");
                    Assert.AreEqual(ColorFromHex("#303034"), ((SolidColorBrush)header.BorderBrush).Color, "Header BorderBrush must match BorderSubtleBrush (#303034).");
                    Assert.AreEqual(ColorFromHex("#181818"), ((SolidColorBrush)footer.Background).Color, "Footer Background must match BgChromeBrush (#181818).");
                    Assert.AreEqual(ColorFromHex("#303034"), ((SolidColorBrush)footer.BorderBrush).Color, "Footer BorderBrush must match BorderSubtleBrush (#303034).");

                    var themeDict = window.Resources.MergedDictionaries
                        .FirstOrDefault(d => d.Source != null && d.Source.OriginalString.Contains("AeroSpotTheme.xaml", StringComparison.OrdinalIgnoreCase));
                    Assert.IsNotNull(themeDict, "PreviewWindow must merge AeroSpotTheme.xaml in isolated STA context.");

                    var localTypeKeys = window.Resources.Keys.Cast<object>().OfType<Type>().ToList();
                    Assert.DoesNotContain(typeof(ContextMenu), localTypeKeys, "PreviewWindow must not define a local ContextMenu style.");
                    Assert.DoesNotContain(typeof(Separator), localTypeKeys, "PreviewWindow must not define a local Separator style.");
                    Assert.DoesNotContain(typeof(MenuItem), localTypeKeys, "PreviewWindow must not define a local MenuItem style.");

                    Assert.AreSame(themeDict[typeof(ContextMenu)], window.TryFindResource(typeof(ContextMenu)),
                        "PreviewWindow must resolve the shared AeroSpotTheme ContextMenu style without a local override.");
                    Assert.AreSame(themeDict[typeof(Separator)], window.TryFindResource(typeof(Separator)),
                        "PreviewWindow must resolve the shared AeroSpotTheme Separator style without a local override.");
                    Assert.AreSame(themeDict[typeof(MenuItem)], window.TryFindResource(typeof(MenuItem)),
                        "PreviewWindow must resolve the shared AeroSpotTheme MenuItem style without a local override.");
                }
                finally
                {
                    window.HidePreview();
                }
            });
        }

        [TestMethod]
        public void PreviewWindow_AppleVideoSlider_RendersActiveBlueTrackAndThumbFeedback()
        {
            StaTestRunner.Run(() =>
            {
                var window = new PreviewWindow();
                try
                {
                    Slider slider = window.VolumeSlider;
                    slider.Value = 0.5;
                    Assert.IsTrue(slider.ApplyTemplate(), "AppleVideoSlider template failed to apply.");

                    slider.Measure(new Size(55, 18));
                    slider.Arrange(new Rect(0, 0, 55, 18));
                    slider.UpdateLayout();

                    var track = slider.Template.FindName("PART_Track", slider) as Track;
                    Assert.IsNotNull(track, "AppleVideoSlider must define PART_Track.");
                    Assert.IsNotNull(track.DecreaseRepeatButton, "PART_Track must expose DecreaseRepeatButton.");
                    track.DecreaseRepeatButton.ApplyTemplate();

                    slider.UpdateLayout();

                    Border? activeTrackBar = FindVisualChildren<Border>(track.DecreaseRepeatButton)
                        .FirstOrDefault(b =>
                            b.Background is SolidColorBrush sb &&
                            sb.Color == ColorFromHex("#38BDF8"));

                    Assert.IsNotNull(activeTrackBar, "DecreaseRepeatButton must render an active AccentBrightBrush (#38BDF8) track Border.");
                    Assert.AreEqual(4.0, activeTrackBar.Height, 1e-6, "Active track Border height must be 4px.");
                    Assert.AreEqual(new CornerRadius(2, 0, 0, 2), activeTrackBar.CornerRadius, "Active track CornerRadius must be (2,0,0,2).");
                    Assert.IsGreaterThan(0.0, activeTrackBar.ActualWidth, "Active track width at Value=0.5 must be > 0.");
                    Assert.IsLessThan(55.0, activeTrackBar.ActualWidth, "Active track width at Value=0.5 must be < 55.");

                    Assert.IsNotNull(track.Thumb, "PART_Track must expose Thumb.");
                    track.Thumb.ApplyTemplate();
                    var thumbDot = track.Thumb.Template.FindName("ThumbDot", track.Thumb) as Ellipse;
                    Assert.IsNotNull(thumbDot, "AppleSliderThumb must define ThumbDot Ellipse.");
                    Assert.IsInstanceOfType<ScaleTransform>(thumbDot.RenderTransform, "ThumbDot must use a ScaleTransform for hover/drag feedback.");

                    bool hasHoverTrigger = track.Thumb.Template.Triggers.OfType<Trigger>()
                        .Any(t => t.Property == UIElement.IsMouseOverProperty && Equals(t.Value, true));
                    bool hasDragTrigger = track.Thumb.Template.Triggers.OfType<Trigger>()
                        .Any(t => t.Property == Thumb.IsDraggingProperty && Equals(t.Value, true));
                    Assert.IsTrue(hasHoverTrigger, "AppleSliderThumb must define an IsMouseOver trigger.");
                    Assert.IsTrue(hasDragTrigger, "AppleSliderThumb must define an IsDragging trigger.");

                    var darkProgressStyle = window.TryFindResource("DarkProgressBarStyle") as Style;
                    Assert.IsNotNull(darkProgressStyle);
                    Assert.AreSame(darkProgressStyle, window.VideoConversionProgress.Style,
                        "VideoConversionProgress must use DarkProgressBarStyle.");
                    Assert.AreEqual(4.0, window.VideoConversionProgress.Height, 1e-6);
                    Assert.AreEqual(ColorFromHex("#38BDF8"), ((SolidColorBrush)window.VideoConversionProgress.Foreground).Color);
                }
                finally
                {
                    window.HidePreview();
                }
            });
        }
    }
}
