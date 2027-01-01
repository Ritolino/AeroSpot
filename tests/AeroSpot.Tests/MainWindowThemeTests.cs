using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using AeroSpot.Worker;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AeroSpot.Tests
{
    [TestClass]
    public class MainWindowThemeTests
    {
        private static Color ColorFromHex(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;

        private static IEnumerable<T> FindLogicalChildren<T>(DependencyObject? root) where T : DependencyObject
        {
            if (root == null) yield break;

            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is DependencyObject dep)
                {
                    if (dep is T typed)
                    {
                        yield return typed;
                    }

                    foreach (T nested in FindLogicalChildren<T>(dep))
                    {
                        yield return nested;
                    }
                }
            }
        }

        [TestMethod]
        public void MainWindow_InstantiatesInStaWithoutAppXaml_AndAppliesGraphiteTokens()
        {
            StaTestRunner.Run(() =>
            {
                var window = new MainWindow();
                try
                {
                    var shadowBorder = window.Content as Border;
                    Assert.IsNotNull(shadowBorder, "MainWindow.Content must be the outer shadow Border.");

                    var windowBorder = shadowBorder.Child as Border;
                    Assert.IsNotNull(windowBorder, "Shadow Border must wrap the main Graphite window Border.");

                    var bgBrush = windowBorder.Background as SolidColorBrush;
                    var borderBrush = windowBorder.BorderBrush as SolidColorBrush;
                    Assert.IsNotNull(bgBrush);
                    Assert.IsNotNull(borderBrush);
                    Assert.AreEqual(ColorFromHex("#1E1E1E"), bgBrush.Color, "MainWindow outer Background must match BgWindowBrush (#1E1E1E).");
                    Assert.AreEqual(ColorFromHex("#3D3D42"), borderBrush.Color, "MainWindow outer BorderBrush must match BorderWindowBrush (#3D3D42).");

                    var rootGrid = windowBorder.Child as Grid;
                    Assert.IsNotNull(rootGrid, "MainWindow inner Border must contain the root Grid.");

                    Rectangle? divider = rootGrid.Children.OfType<Rectangle>().FirstOrDefault(r => Grid.GetRow(r) == 2);
                    Assert.IsNotNull(divider, "Divider Rectangle at Grid.Row=2 must exist.");
                    var dividerFill = divider.Fill as SolidColorBrush;
                    Assert.IsNotNull(dividerFill);
                    Assert.AreEqual(ColorFromHex("#303034"), dividerFill.Color, "Divider Fill must match BorderSubtleBrush (#303034).");

                    Border? footer = rootGrid.Children.OfType<Border>().FirstOrDefault(b => Grid.GetRow(b) == 4);
                    Assert.IsNotNull(footer, "Footer Border at Grid.Row=4 must exist.");
                    var footerBg = footer.Background as SolidColorBrush;
                    var footerBorder = footer.BorderBrush as SolidColorBrush;
                    Assert.IsNotNull(footerBg);
                    Assert.IsNotNull(footerBorder);
                    Assert.AreEqual(ColorFromHex("#181818"), footerBg.Color, "Footer Background must match BgChromeBrush (#181818).");
                    Assert.AreEqual(ColorFromHex("#303034"), footerBorder.Color, "Footer BorderBrush must match BorderSubtleBrush (#303034).");

                    var caretBrush = window.SearchBox.CaretBrush as SolidColorBrush;
                    Assert.IsNotNull(caretBrush);
                    Assert.AreEqual(ColorFromHex("#38BDF8"), caretBrush.Color, "SearchBox.CaretBrush must match AccentBrightBrush (#38BDF8).");
                }
                finally
                {
                    window.ViewModel.Dispose();
                    window.Hide();
                }
            });
        }

        [TestMethod]
        public void MainWindow_ContextMenu_UsesSharedThemeAndDangerTag()
        {
            StaTestRunner.Run(() =>
            {
                var window = new MainWindow();
                try
                {
                    var themeDict = window.Resources.MergedDictionaries
                        .FirstOrDefault(d => d.Source != null && d.Source.OriginalString.Contains("AeroSpotTheme.xaml", StringComparison.OrdinalIgnoreCase));
                    Assert.IsNotNull(themeDict, "MainWindow must merge AeroSpotTheme.xaml in isolated STA context.");

                    var localTypeKeys = window.Resources.Keys.Cast<object>().OfType<Type>().ToList();
                    Assert.DoesNotContain(typeof(ContextMenu), localTypeKeys, "MainWindow must not define a local ContextMenu style.");
                    Assert.DoesNotContain(typeof(Separator), localTypeKeys, "MainWindow must not define a local Separator style.");
                    Assert.DoesNotContain(typeof(MenuItem), localTypeKeys, "MainWindow must not define a local MenuItem style.");

                    Assert.AreSame(themeDict[typeof(ContextMenu)], window.TryFindResource(typeof(ContextMenu)),
                        "MainWindow must resolve the shared AeroSpotTheme ContextMenu style without a local override.");
                    Assert.AreSame(themeDict[typeof(Separator)], window.TryFindResource(typeof(Separator)),
                        "MainWindow must resolve the shared AeroSpotTheme Separator style without a local override.");
                    Assert.AreSame(themeDict[typeof(MenuItem)], window.TryFindResource(typeof(MenuItem)),
                        "MainWindow must resolve the shared AeroSpotTheme MenuItem style without a local override.");

                    Assert.AreEqual("Danger", window.MenuRecycleFile.Tag as string,
                        "MenuRecycleFile must use Tag=\"Danger\" for destructive styling.");
                    Assert.AreEqual(DependencyProperty.UnsetValue, window.MenuRecycleFile.ReadLocalValue(Control.ForegroundProperty),
                        "MenuRecycleFile must not hardcode a local Foreground overriding Tag=\"Danger\" hover triggers.");

                    // Verify shared MenuItem style resolves when parented/loaded via window resources
                    var sharedMenuItemStyle = window.TryFindResource(typeof(MenuItem)) as Style;
                    Assert.IsNotNull(sharedMenuItemStyle, "MainWindow must resolve shared MenuItem style from AeroSpotTheme.");
                    window.MenuRecycleFile.Style = sharedMenuItemStyle;
                    Assert.IsTrue(window.MenuRecycleFile.ApplyTemplate(), "MenuRecycleFile template failed to apply.");

                    var fgBrush = window.MenuRecycleFile.Foreground as SolidColorBrush;
                    Assert.IsNotNull(fgBrush);
                    Assert.AreEqual(ColorFromHex("#EF4444"), fgBrush.Color,
                        "MenuRecycleFile with Tag=\"Danger\" must resolve DangerBrush (#EF4444).");
                }
                finally
                {
                    window.ViewModel.Dispose();
                    window.Hide();
                }
            });
        }

        [TestMethod]
        public void MainWindow_FilterPillsAndReindexButton_ApplyGraphiteAndAccentBrushes()
        {
            StaTestRunner.Run(() =>
            {
                var window = new MainWindow();
                try
                {
                    Button[] inactiveInitial =
                    {
                        window.FilterBtnApps,
                        window.FilterBtnPhotos,
                        window.FilterBtnDocs,
                        window.FilterBtnVideos,
                        window.FilterBtnAudio,
                        window.FilterBtnFolders,
                        window.FilterBtnSettings
                    };

                    AssertFilterPillActive(window.FilterBtnAll);
                    foreach (Button pill in inactiveInitial)
                    {
                        AssertFilterPillInactive(pill);
                    }

                    window.SetSelectedFilter("Immagine");
                    AssertFilterPillActive(window.FilterBtnPhotos);
                    AssertFilterPillInactive(window.FilterBtnAll);

                    var pillStyle = window.Resources["FilterPillButtonStyle"] as Style;
                    Assert.IsNotNull(pillStyle);
                    var templateSetter = pillStyle.Setters.OfType<Setter>().First(s => s.Property == Control.TemplateProperty);
                    var template = templateSetter.Value as ControlTemplate;
                    Assert.IsNotNull(template);

                    bool hasActiveHoverMultiTrigger = template.Triggers.OfType<MultiTrigger>().Any(mt =>
                        mt.Conditions.Any(c => c.Property == UIElement.IsMouseOverProperty && Equals(c.Value, true)) &&
                        mt.Conditions.Any(c => c.Property == Control.BorderThicknessProperty && Equals(c.Value, new Thickness(2.0))));
                    Assert.IsTrue(hasActiveHoverMultiTrigger,
                        "FilterPillButtonStyle must preserve accent background on hover when selected (BorderThickness=2).");

                    var reindexStyle = window.Resources["ReindexButtonStyle"] as Style;
                    Assert.IsNotNull(reindexStyle);
                    Assert.AreSame(reindexStyle, window.BtnReindexNow.Style);
                    var reindexBorder = window.BtnReindexNow.BorderBrush as SolidColorBrush;
                    var reindexFg = window.BtnReindexNow.Foreground as SolidColorBrush;
                    Assert.IsNotNull(reindexBorder);
                    Assert.IsNotNull(reindexFg);
                    Assert.AreEqual(ColorFromHex("#3E3E44"), reindexBorder.Color, "ReindexButtonStyle BorderBrush must match #3E3E44.");
                    Assert.AreEqual(ColorFromHex("#A1A1A6"), reindexFg.Color, "ReindexButtonStyle Foreground must match #A1A1A6.");
                }
                finally
                {
                    window.ViewModel.Dispose();
                    window.Hide();
                }
            });
        }

        private static void AssertFilterPillActive(Button btn)
        {
            Assert.AreEqual(ColorFromHex("#0284C7"), ((SolidColorBrush)btn.Background).Color, $"{btn.Name} active background mismatch.");
            Assert.AreEqual(ColorFromHex("#38BDF8"), ((SolidColorBrush)btn.BorderBrush).Color, $"{btn.Name} active border mismatch.");
            Assert.AreEqual(Colors.White, ((SolidColorBrush)btn.Foreground).Color, $"{btn.Name} active foreground mismatch.");
            Assert.AreEqual(new Thickness(2.0), btn.BorderThickness, $"{btn.Name} active border thickness mismatch.");
        }

        private static void AssertFilterPillInactive(Button btn)
        {
            Assert.AreEqual(ColorFromHex("#262629"), ((SolidColorBrush)btn.Background).Color, $"{btn.Name} inactive background mismatch.");
            Assert.AreEqual(ColorFromHex("#3A3A3F"), ((SolidColorBrush)btn.BorderBrush).Color, $"{btn.Name} inactive border mismatch.");
            Assert.AreEqual(ColorFromHex("#A1A1A6"), ((SolidColorBrush)btn.Foreground).Color, $"{btn.Name} inactive foreground mismatch.");
            Assert.AreEqual(new Thickness(1.0), btn.BorderThickness, $"{btn.Name} inactive border thickness mismatch.");
        }

        [TestMethod]
        public void MainWindow_ResetResultsScroll_ResetsSelectionAndScroll()
        {
            StaTestRunner.Run(() =>
            {
                var window = new AeroSpot.Worker.MainWindow();
                try
                {
                    Assert.IsNotEmpty(window.ViewModel.FilteredResults, "Dovrebbero esserci risultati nella lista.");

                    window.ViewModel.MoveSelectionDown();
                    window.ViewModel.MoveSelectionDown();
                    Assert.AreEqual(1, window.ViewModel.SelectedIndex, "L'indice selezionato dovrebbe essere 1 dopo due frecce giù.");

                    window.ViewModel.SearchText = string.Empty;
                    window.SearchBox.Text = string.Empty;
                    window.ViewModel.SelectedIndex = -1;
                    window.ViewModel.SelectedItem = null;
                    window.ResultsList.SelectedIndex = -1;
                    window.ResetResultsScroll();

                    Assert.AreEqual(-1, window.ViewModel.SelectedIndex, "Alla riapertura la selezione deve essere resettata a -1.");
                    Assert.IsNull(window.ViewModel.SelectedItem, "Alla riapertura SelectedItem deve essere null.");
                    Assert.AreEqual(-1, window.ResultsList.SelectedIndex, "ResultsList.SelectedIndex deve essere -1.");
                }
                finally
                {
                    window.ViewModel.Dispose();
                    window.Hide();
                }
            });
        }
    }
}
