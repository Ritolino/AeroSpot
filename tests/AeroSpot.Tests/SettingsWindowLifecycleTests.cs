using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AeroSpot.Core.Localization;
using AeroSpot.Core.Search;
using AeroSpot.Worker;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AeroSpot.Tests
{
    [TestClass]
    public class SettingsWindowLifecycleTests
    {
        [TestMethod]
        public void SettingsWindow_ReloadSettings_ClearsStatusMessages()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SettingsWindow();
                try
                {
                    window.TxtStatus.Text = "✓ Impostazioni salvate correttamente";
                    Assert.IsFalse(string.IsNullOrEmpty(window.TxtStatus.Text));

                    // Calling ReloadSettings simulates reopening the window via ShowSettingsWindow
                    window.ReloadSettings();

                    Assert.AreEqual(string.Empty, window.TxtStatus.Text, "TxtStatus.Text should be cleared when ReloadSettings is called upon reopening.");
                }
                finally
                {
                    window.Hide();
                }
            });
        }

        [TestMethod]
        public void SettingsWindow_SelectTab_SwitchesSections()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SettingsWindow();
                try
                {
                    // Tab 0: Generali
                    window.SelectTab(0);
                    Assert.AreEqual(Visibility.Visible, window.GeneralSettingsPanel.Visibility);
                    Assert.AreEqual(Visibility.Collapsed, window.QuickLookSettingsPanel.Visibility);
                    Assert.AreEqual(Visibility.Collapsed, window.SpotSettingsPanel.Visibility);

                    // Tab 1: QuickLook
                    window.SelectTab(1);
                    Assert.AreEqual(Visibility.Collapsed, window.GeneralSettingsPanel.Visibility);
                    Assert.AreEqual(Visibility.Visible, window.QuickLookSettingsPanel.Visibility);
                    Assert.AreEqual(Visibility.Collapsed, window.SpotSettingsPanel.Visibility);

                    // Tab 2: Spot
                    window.SelectTab(2);
                    Assert.AreEqual(Visibility.Collapsed, window.GeneralSettingsPanel.Visibility);
                    Assert.AreEqual(Visibility.Collapsed, window.QuickLookSettingsPanel.Visibility);
                    Assert.AreEqual(Visibility.Visible, window.SpotSettingsPanel.Visibility);

                    // SelectTab by name string
                    window.SelectTab("quicklook");
                    Assert.AreEqual(Visibility.Visible, window.QuickLookSettingsPanel.Visibility);

                    window.SelectTab("spot");
                    Assert.AreEqual(Visibility.Visible, window.SpotSettingsPanel.Visibility);

                    window.SelectTab("general");
                    Assert.AreEqual(Visibility.Visible, window.GeneralSettingsPanel.Visibility);
                }
                finally
                {
                    window.Hide();
                }
            });
        }

        [TestMethod]
        public void SettingsSearchCatalog_IndexesThreeSettingsSections()
        {
            var generalResults = SettingsSearchCatalog.Search("generale", "it");
            Assert.IsTrue(generalResults.Any(r => r.Uri == "aerospot:settings:general"));

            var qlResults = SettingsSearchCatalog.Search("quicklook", "it");
            Assert.IsTrue(qlResults.Any(r => r.Uri == "aerospot:settings:quicklook"));

            var spotResults = SettingsSearchCatalog.Search("spotlight", "it");
            Assert.IsTrue(spotResults.Any(r => r.Uri == "aerospot:settings:spot"));

            var enGeneral = SettingsSearchCatalog.Search("general", "en");
            Assert.IsTrue(enGeneral.Any(r => r.Uri == "aerospot:settings:general"));
        }

        [TestMethod]
        public void AppConfig_QuickLookAlwaysOnTop_DefaultsToFalse()
        {
            var config = new AeroSpot.Core.Config.AppConfig();
            Assert.IsFalse(config.QuickLookAlwaysOnTop, "QuickLookAlwaysOnTop deve essere false di default per consentire il comportamento contestuale.");
        }

        [TestMethod]
        public void SettingsWindow_QuickLookAlwaysOnTop_LoadsAndBindsProperly()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SettingsWindow();
                try
                {
                    Assert.IsNotNull(window.ChkAlwaysOnTop, "ChkAlwaysOnTop deve essere presente in SettingsWindow.");
                    Assert.IsFalse(window.ChkAlwaysOnTop.IsChecked ?? false);
                }
                finally
                {
                    window.Hide();
                }
            });
        }

        [TestMethod]
        public void SettingsSearchCatalog_IndexesAlwaysOnTopKeywords()
        {
            var itResults = SettingsSearchCatalog.Search("primo piano", "it");
            Assert.IsTrue(itResults.Any(r => r.Uri == "aerospot:settings:quicklook"), "La ricerca 'primo piano' deve rimandare a quicklook.");

            var enResults = SettingsSearchCatalog.Search("always on top", "en");
            Assert.IsTrue(enResults.Any(r => r.Uri == "aerospot:settings:quicklook"), "La ricerca 'always on top' deve rimandare a quicklook.");
        }

        [TestMethod]
        public void AppConfig_DragDropMode_DefaultsAndRoundtripsJson()
        {
            var cfg = new AeroSpot.Core.Config.AppConfig();
            Assert.AreEqual(AeroSpot.Core.Config.SpotlightDragDropMode.WindowsDefault, cfg.DragDropMode);

            cfg.DragDropMode = AeroSpot.Core.Config.SpotlightDragDropMode.AlwaysCopy;
            string json = System.Text.Json.JsonSerializer.Serialize(cfg);
            var deserialized = System.Text.Json.JsonSerializer.Deserialize<AeroSpot.Core.Config.AppConfig>(json);
            Assert.IsNotNull(deserialized);
            Assert.AreEqual(AeroSpot.Core.Config.SpotlightDragDropMode.AlwaysCopy, deserialized.DragDropMode);

            cfg.DragDropMode = AeroSpot.Core.Config.SpotlightDragDropMode.AlwaysMove;
            json = System.Text.Json.JsonSerializer.Serialize(cfg);
            deserialized = System.Text.Json.JsonSerializer.Deserialize<AeroSpot.Core.Config.AppConfig>(json);
            Assert.IsNotNull(deserialized);
            Assert.AreEqual(AeroSpot.Core.Config.SpotlightDragDropMode.AlwaysMove, deserialized.DragDropMode);
        }

        [TestMethod]
        public void SettingsWindow_DragDropMode_BindsThreeOptions()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SettingsWindow();
                try
                {
                    Assert.IsNotNull(window.CmbDragDropMode, "CmbDragDropMode deve essere presente nella scheda Spot.");
                    Assert.AreEqual(3, window.CmbDragDropMode.Items.Count, "CmbDragDropMode deve contenere esattamente 3 opzioni.");
                }
                finally
                {
                    window.Hide();
                }
            });
        }

        [TestMethod]
        public void SettingsWindow_TabHeader_ExposesAnimatedIndicatorAndThreeColumns()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SettingsWindow();
                try
                {
                    Assert.IsNotNull(window.TabNavGrid);
                    Assert.HasCount(3, window.TabNavGrid.ColumnDefinitions);
                    Assert.IsNotNull(window.TabActiveIndicator);
                    Assert.IsFalse(window.TabActiveIndicator.IsHitTestVisible);
                    Assert.AreEqual(0, Grid.GetColumn(window.TabActiveIndicator));

                    var indicatorBrush = window.TabActiveIndicator.Background as SolidColorBrush;
                    Assert.IsNotNull(indicatorBrush);
                    Assert.AreEqual(Color.FromRgb(0x02, 0x84, 0xC7), indicatorBrush.Color);

                    Assert.IsNotNull(window.TabIndicatorTransform);
                    Assert.AreEqual(0.0, window.TabIndicatorTransform.X, 0.001);

                    Assert.AreEqual(Colors.Transparent, ((SolidColorBrush)window.TabBtnGeneral.Background).Color);
                    Assert.AreEqual(Colors.Transparent, ((SolidColorBrush)window.TabBtnQuickLook.Background).Color);
                    Assert.AreEqual(Colors.Transparent, ((SolidColorBrush)window.TabBtnSpot.Background).Color);

                    Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ((SolidColorBrush)window.TabBtnGeneral.Foreground).Color);
                    Assert.AreEqual(Color.FromRgb(0xA1, 0xA1, 0xA6), ((SolidColorBrush)window.TabBtnQuickLook.Foreground).Color);
                    Assert.AreEqual(Color.FromRgb(0xA1, 0xA1, 0xA6), ((SolidColorBrush)window.TabBtnSpot.Foreground).Color);
                }
                finally
                {
                    window.Hide();
                }
            });
        }

        [TestMethod]
        public void SettingsWindow_ToggleSwitchesAndCheckBoxes_UseExpectedThemeStyles()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SettingsWindow();
                try
                {
                    var toggleStyle = window.TryFindResource("ToggleSwitchStyle") as Style;
                    var darkCheckBoxStyle = window.TryFindResource("DarkCheckBoxStyle") as Style;
                    Assert.IsNotNull(toggleStyle, "ToggleSwitchStyle must be resolvable from SettingsWindow resources.");
                    Assert.IsNotNull(darkCheckBoxStyle, "DarkCheckBoxStyle must be resolvable from SettingsWindow resources.");

                    CheckBox[] toggles =
                    {
                        window.ChkStartWithWindows,
                        window.ChkKeepWorkerWarm,
                        window.ChkOpenFolderAfterConversion,
                        window.ChkIntegrateWindowsContextMenu,
                        window.ChkAlwaysOnTop,
                        window.ChkPrioritizeExactMatches
                    };

                    foreach (var toggle in toggles)
                    {
                        Assert.AreSame(toggleStyle, toggle.Style, $"{toggle.Name} must use ToggleSwitchStyle.");
                        Assert.IsTrue(toggle.ApplyTemplate(), $"{toggle.Name} ToggleSwitchStyle template failed to apply.");
                        Assert.IsNotNull(toggle.Template.FindName("KnobTransform", toggle), $"{toggle.Name} must expose KnobTransform.");
                    }

                    CheckBox[] quickLookCheckBoxes =
                    {
                        window.ChkRememberImages,
                        window.ChkRememberVideos,
                        window.ChkRememberAudio,
                        window.ChkRememberPdf,
                        window.ChkRememberDocs,
                        window.ChkRememberGeneric
                    };

                    foreach (var chk in quickLookCheckBoxes)
                    {
                        AssertEffectiveStyleResolvesToDarkCheckBox(chk, darkCheckBoxStyle, toggleStyle);
                    }
                }
                finally
                {
                    window.Hide();
                }
            });
        }

        [TestMethod]
        public void SettingsWindow_SelectTab_BeforeLoad_SnapsSynchronouslyWithoutAnimations()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SettingsWindow();
                try
                {
                    Assert.IsFalse(window.IsLoaded);
                    Assert.AreEqual(0.0, window.TabNavGrid.ActualWidth, 0.001);

                    window.SelectTab(1);
                    Assert.AreEqual(Visibility.Collapsed, window.GeneralSettingsPanel.Visibility);
                    Assert.AreEqual(Visibility.Visible, window.QuickLookSettingsPanel.Visibility);
                    Assert.AreEqual(Visibility.Collapsed, window.SpotSettingsPanel.Visibility);
                    Assert.AreEqual(Color.FromRgb(0xA1, 0xA1, 0xA6), ((SolidColorBrush)window.TabBtnGeneral.Foreground).Color);
                    Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ((SolidColorBrush)window.TabBtnQuickLook.Foreground).Color);
                    Assert.AreEqual(Color.FromRgb(0xA1, 0xA1, 0xA6), ((SolidColorBrush)window.TabBtnSpot.Foreground).Color);
                    Assert.IsFalse(DependencyPropertyHelper.GetValueSource(window.TabIndicatorTransform, TranslateTransform.XProperty).IsAnimated);
                    Assert.AreEqual(0.0, window.TabIndicatorTransform.X, 0.001);
                    Assert.AreEqual(1.0, window.QuickLookSettingsPanel.Opacity, 0.001);
                    Assert.IsFalse(DependencyPropertyHelper.GetValueSource(window.QuickLookSettingsPanel, UIElement.OpacityProperty).IsAnimated);
                    var qlTt = (TranslateTransform)window.QuickLookSettingsPanel.RenderTransform;
                    Assert.AreEqual(0.0, qlTt.X, 0.001);
                    Assert.IsFalse(DependencyPropertyHelper.GetValueSource(qlTt, TranslateTransform.XProperty).IsAnimated);

                    window.SelectTab(99);
                    Assert.AreEqual(Visibility.Visible, window.SpotSettingsPanel.Visibility);
                    Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ((SolidColorBrush)window.TabBtnSpot.Foreground).Color);

                    window.SelectTab(-1);
                    Assert.AreEqual(Visibility.Visible, window.GeneralSettingsPanel.Visibility);
                    Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ((SolidColorBrush)window.TabBtnGeneral.Foreground).Color);
                }
                finally
                {
                    window.Hide();
                }
            });
        }

        [TestMethod]
        public void SettingsWindow_SelectTab_WhenLoaded_AnimatesIndicatorAndDirectionalSlide_AndHandlesRapidSwitch()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SettingsWindow();
                ConfigureOffscreen(window);
                try
                {
                    // Pre-load selection should carry over on initial layout via TabNavGrid_SizeChanged
                    window.SelectTab(2);
                    window.Show();
                    FlushDispatcher(DispatcherPriority.Loaded);

                    Assert.IsTrue(window.IsLoaded);
                    Assert.IsGreaterThan(0.0, window.TabNavGrid.ActualWidth);
                    double expectedTab2X = 2.0 * (window.TabNavGrid.ActualWidth / 3.0);
                    Assert.AreEqual(expectedTab2X, window.TabIndicatorTransform.X, 0.01);

                    // Backward switch: 2 -> 1 (slideFrom = -18 -> 0)
                    window.SelectTab(1);
                    Assert.AreEqual(Visibility.Visible, window.QuickLookSettingsPanel.Visibility);
                    Assert.AreEqual(Visibility.Collapsed, window.SpotSettingsPanel.Visibility);
                    Assert.AreEqual(1.0, window.SpotSettingsPanel.Opacity, 0.001);
                    Assert.IsFalse(DependencyPropertyHelper.GetValueSource(window.SpotSettingsPanel, UIElement.OpacityProperty).IsAnimated);
                    var spotTt = (TranslateTransform)window.SpotSettingsPanel.RenderTransform;
                    Assert.AreEqual(0.0, spotTt.X, 0.001);
                    Assert.IsFalse(DependencyPropertyHelper.GetValueSource(spotTt, TranslateTransform.XProperty).IsAnimated);

                    var qlTt = (TranslateTransform)window.QuickLookSettingsPanel.RenderTransform;
                    Assert.IsLessThan(0.0, qlTt.X, "Backward tab switch should start slide from negative X.");
                    Assert.IsTrue(qlTt.HasAnimatedProperties, "QuickLookSettingsPanel TranslateTransform should have an active slide animation.");
                    Assert.IsTrue(window.QuickLookSettingsPanel.HasAnimatedProperties, "QuickLookSettingsPanel should have an active fade animation.");
                    Assert.IsTrue(window.TabIndicatorTransform.HasAnimatedProperties, "TabIndicatorTransform should have an active indicator animation.");

                    FlushDispatcher(DispatcherPriority.Render);
                    Assert.IsTrue(DependencyPropertyHelper.GetValueSource(qlTt, TranslateTransform.XProperty).IsAnimated);
                    Assert.IsTrue(DependencyPropertyHelper.GetValueSource(window.QuickLookSettingsPanel, UIElement.OpacityProperty).IsAnimated);
                    Assert.IsTrue(DependencyPropertyHelper.GetValueSource(window.TabIndicatorTransform, TranslateTransform.XProperty).IsAnimated);

                    // Forward switch: 1 -> 2 (slideFrom = +18 -> 0)
                    window.SelectTab(2);
                    Assert.AreEqual(Visibility.Visible, window.SpotSettingsPanel.Visibility);
                    Assert.AreEqual(Visibility.Collapsed, window.QuickLookSettingsPanel.Visibility);
                    Assert.AreEqual(1.0, window.QuickLookSettingsPanel.Opacity, 0.001);
                    Assert.IsFalse(window.QuickLookSettingsPanel.HasAnimatedProperties);
                    Assert.IsFalse(DependencyPropertyHelper.GetValueSource(window.QuickLookSettingsPanel, UIElement.OpacityProperty).IsAnimated);
                    Assert.AreEqual(0.0, qlTt.X, 0.001);
                    Assert.IsFalse(qlTt.HasAnimatedProperties);
                    Assert.IsFalse(DependencyPropertyHelper.GetValueSource(qlTt, TranslateTransform.XProperty).IsAnimated);

                    Assert.IsGreaterThan(0.0, spotTt.X, "Forward tab switch should start slide from positive X.");
                    Assert.IsTrue(spotTt.HasAnimatedProperties);

                    // Rapid switching: 2 -> 0 -> 1 -> 0 leaves only GeneralSettingsPanel visible and outgoing panels clean
                    window.SelectTab(0);
                    window.SelectTab(1);
                    window.SelectTab(0);

                    Assert.AreEqual(Visibility.Visible, window.GeneralSettingsPanel.Visibility);
                    Assert.AreEqual(Visibility.Collapsed, window.QuickLookSettingsPanel.Visibility);
                    Assert.AreEqual(Visibility.Collapsed, window.SpotSettingsPanel.Visibility);
                    Assert.AreEqual(1.0, window.QuickLookSettingsPanel.Opacity, 0.001);
                    Assert.AreEqual(1.0, window.SpotSettingsPanel.Opacity, 0.001);
                    Assert.IsFalse(window.QuickLookSettingsPanel.HasAnimatedProperties);
                    Assert.IsFalse(window.SpotSettingsPanel.HasAnimatedProperties);
                    Assert.IsFalse(DependencyPropertyHelper.GetValueSource(window.QuickLookSettingsPanel, UIElement.OpacityProperty).IsAnimated);
                    Assert.IsFalse(DependencyPropertyHelper.GetValueSource(window.SpotSettingsPanel, UIElement.OpacityProperty).IsAnimated);
                    Assert.AreEqual(0.0, qlTt.X, 0.001);
                    Assert.AreEqual(0.0, spotTt.X, 0.001);
                    Assert.IsFalse(qlTt.HasAnimatedProperties);
                    Assert.IsFalse(spotTt.HasAnimatedProperties);
                    Assert.IsFalse(DependencyPropertyHelper.GetValueSource(qlTt, TranslateTransform.XProperty).IsAnimated);
                    Assert.IsFalse(DependencyPropertyHelper.GetValueSource(spotTt, TranslateTransform.XProperty).IsAnimated);
                }
                finally
                {
                    window.Hide();
                }
            });
        }

        [TestMethod]
        public void SettingsWindow_TabNavGridSizeChanged_ClearsHoldEndAndRepositionsIndicator()
        {
            StaTestRunner.Run(() =>
            {
                var window = new SettingsWindow();
                ConfigureOffscreen(window);
                try
                {
                    window.Show();
                    FlushDispatcher(DispatcherPriority.Loaded);

                    window.SelectTab(2);
                    Assert.IsTrue(window.TabIndicatorTransform.HasAnimatedProperties);
                    FlushDispatcher(DispatcherPriority.Render);
                    Assert.IsTrue(DependencyPropertyHelper.GetValueSource(window.TabIndicatorTransform, TranslateTransform.XProperty).IsAnimated);

                    window.Width = 740;
                    window.UpdateLayout();
                    FlushDispatcher(DispatcherPriority.Render);

                    Assert.IsFalse(window.TabIndicatorTransform.HasAnimatedProperties,
                        "SizeChanged must clear any active/HoldEnd animation clock on TabIndicatorTransform.");
                    Assert.IsFalse(DependencyPropertyHelper.GetValueSource(window.TabIndicatorTransform, TranslateTransform.XProperty).IsAnimated,
                        "SizeChanged must clear any active/HoldEnd animation on TabIndicatorTransform.X.");
                    double expectedX = 2.0 * (window.TabNavGrid.ActualWidth / 3.0);
                    Assert.AreEqual(expectedX, window.TabIndicatorTransform.X, 0.01);
                }
                finally
                {
                    window.Hide();
                }
            });
        }

        [TestMethod]
        public void SettingsWindow_ItalianCustomExclusionBadge_FitsWithoutClippingOrOverlap()
        {
            StaTestRunner.Run(() =>
            {
                string previousLanguage = LocalizationService.CurrentLanguage;
                LocalizationService.Initialize("it");
                var window = new SettingsWindow();
                ConfigureOffscreen(window);
                try
                {
                    window.SelectTab(2);
                    window.Show();
                    FlushDispatcher(DispatcherPriority.Loaded);

                    const string customExclusion = "__test_custom_exclusion_badge__";
                    window.TxtCustomExclusion.Text = customExclusion;
                    window.BtnAddExclusion.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                    window.UpdateLayout();
                    FlushDispatcher(DispatcherPriority.Render);
                    window.UpdateLayout();

                    int customIndex = -1;
                    for (int i = 0; i < window.ListExclusions.Items.Count; i++)
                    {
                        if (window.ListExclusions.Items[i] is ExclusionItem item
                            && string.Equals(item.Name, customExclusion, StringComparison.Ordinal))
                        {
                            customIndex = i;
                            break;
                        }
                    }

                    Assert.IsGreaterThanOrEqualTo(0, customIndex, "Added custom exclusion item must exist in ListExclusions.");

                    var container = window.ListExclusions.ItemContainerGenerator.ContainerFromIndex(customIndex) as DependencyObject;
                    Assert.IsNotNull(container, "Custom exclusion item container must be generated.");

                    TextBlock? badgeTextBlock = FindVisualChildren<TextBlock>(container)
                        .FirstOrDefault(tb => tb.IsVisible && string.Equals(tb.Text, "Personalizzata", StringComparison.Ordinal));
                    Assert.IsNotNull(badgeTextBlock, "Visible Italian 'Personalizzata' badge TextBlock must be present.");

                    Border? badgeBorder = FindVisualParent<Border>(badgeTextBlock);
                    Assert.IsNotNull(badgeBorder, "Custom exclusion badge Border must wrap the 'Personalizzata' TextBlock.");

                    StackPanel? badgeRowPanel = FindVisualParent<StackPanel>(badgeBorder);
                    Assert.IsNotNull(badgeRowPanel, "Custom exclusion badge StackPanel must contain the badge and delete button.");

                    Button? deleteButton = FindVisualChildren<Button>(badgeRowPanel)
                        .FirstOrDefault(b => b.IsVisible && string.Equals(b.Content?.ToString(), "🗑", StringComparison.Ordinal));
                    Assert.IsNotNull(deleteButton, "Adjacent delete button must be present and visible.");

                    double innerBorderWidth = badgeBorder.ActualWidth - badgeBorder.BorderThickness.Left - badgeBorder.BorderThickness.Right;
                    Assert.IsLessThanOrEqualTo(innerBorderWidth, badgeTextBlock.DesiredSize.Width,
                        $"Badge TextBlock DesiredSize.Width ({badgeTextBlock.DesiredSize.Width:F2}) must fit inside Border inner width ({innerBorderWidth:F2}).");

                    Rect textBounds = badgeTextBlock.TransformToAncestor(badgeRowPanel)
                        .TransformBounds(new Rect(0, 0, badgeTextBlock.ActualWidth, badgeTextBlock.ActualHeight));
                    Rect borderBounds = badgeBorder.TransformToAncestor(badgeRowPanel)
                        .TransformBounds(new Rect(0, 0, badgeBorder.ActualWidth, badgeBorder.ActualHeight));
                    Rect deleteBounds = deleteButton.TransformToAncestor(badgeRowPanel)
                        .TransformBounds(new Rect(0, 0, deleteButton.ActualWidth, deleteButton.ActualHeight));

                    Assert.IsGreaterThanOrEqualTo(borderBounds.Left + badgeBorder.BorderThickness.Left - 0.01, textBounds.Left,
                        "Badge text must not overflow the left inner edge of the badge Border.");
                    Assert.IsLessThanOrEqualTo(borderBounds.Right - badgeBorder.BorderThickness.Right + 0.01, textBounds.Right,
                        "Badge text must not overflow the right inner edge of the badge Border.");
                    Assert.IsLessThanOrEqualTo(deleteBounds.Left + 0.01, borderBounds.Right,
                        $"Badge Border right ({borderBounds.Right:F2}) must not overlap delete button left ({deleteBounds.Left:F2}).");
                    Assert.IsLessThanOrEqualTo(deleteBounds.Left + 0.01, textBounds.Right,
                        $"Badge text right ({textBounds.Right:F2}) must not overlap delete button left ({deleteBounds.Left:F2}).");
                }
                finally
                {
                    window.Hide();
                    LocalizationService.Initialize(previousLanguage);
                }
            });
        }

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

        private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
        {
            while (child != null)
            {
                DependencyObject? parent = VisualTreeHelper.GetParent(child);
                if (parent is T typed)
                {
                    return typed;
                }
                child = parent;
            }
            return null;
        }

        private static void ConfigureOffscreen(SettingsWindow window)
        {
            window.ShowInTaskbar = false;
            window.Topmost = false;
            window.ShowActivated = false;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -32000;
            window.Top = -32000;
        }

        private static void FlushDispatcher(DispatcherPriority priority = DispatcherPriority.Loaded)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(priority, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }

        private static void AssertEffectiveStyleResolvesToDarkCheckBox(CheckBox chk, Style darkCheckBoxStyle, Style toggleSwitchStyle)
        {
            Assert.AreNotSame(toggleSwitchStyle, chk.Style, $"{chk.Name} must not use ToggleSwitchStyle.");
            bool resolvesToDark = ReferenceEquals(chk.Style, darkCheckBoxStyle)
                || (chk.Style == null && ReferenceEquals((chk.TryFindResource(typeof(CheckBox)) as Style)?.BasedOn, darkCheckBoxStyle));
            Assert.IsTrue(resolvesToDark, $"{chk.Name} must resolve to DarkCheckBoxStyle.");
            Assert.IsTrue(chk.ApplyTemplate(), $"{chk.Name} DarkCheckBoxStyle template failed to apply.");
            Assert.IsNotNull(chk.Template.FindName("CheckBoxBorder", chk), $"{chk.Name} must expose CheckBoxBorder.");
        }
    }
}
