using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Xml.Linq;
using AeroSpot.Worker;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AeroSpot.Tests
{
    [TestClass]
    public class AeroSpotThemeTests
    {
        private static readonly Uri ThemePackUri = new(
            "pack://application:,,,/AeroSpot.Worker;component/Themes/AeroSpotTheme.xaml",
            UriKind.Absolute);

        private static ResourceDictionary LoadThemeStandalone()
        {
            return new ResourceDictionary { Source = ThemePackUri };
        }

        [TestMethod]
        public void AeroSpotTheme_LoadsCleanly_AndExposesAll18GraphiteBrushes()
        {
            StaTestRunner.Run(() =>
            {
                var theme = LoadThemeStandalone();

                var expectedBrushes = new (string Key, string Hex)[]
                {
                    ("BgDeepBrush", "#141414"),
                    ("BgWindowBrush", "#1E1E1E"),
                    ("BgChromeBrush", "#181818"),
                    ("BgCardBrush", "#242426"),
                    ("BgPopupBrush", "#1C1C1E"),
                    ("BgHoverBrush", "#2E2E32"),
                    ("BgPressedBrush", "#36363B"),
                    ("BorderSubtleBrush", "#303034"),
                    ("BorderWindowBrush", "#3D3D42"),
                    ("BorderControlBrush", "#3E3E44"),
                    ("TextPrimaryBrush", "#F5F5F7"),
                    ("TextSecondaryBrush", "#A1A1A6"),
                    ("TextMutedBrush", "#6E6E73"),
                    ("AccentBrush", "#0284C7"),
                    ("AccentBrightBrush", "#38BDF8"),
                    ("AccentPressedBrush", "#0369A1"),
                    ("DangerBrush", "#EF4444"),
                    ("DangerHoverBgBrush", "#2AEF4444")
                };

                Assert.HasCount(18, expectedBrushes);

                foreach (var (key, hex) in expectedBrushes)
                {
                    Assert.IsTrue(theme.Contains(key), $"Missing brush resource '{key}' in AeroSpotTheme.xaml.");
                    var brush = theme[key] as SolidColorBrush;
                    Assert.IsNotNull(brush, $"Resource '{key}' must be a SolidColorBrush.");
                    Assert.IsTrue(brush.IsFrozen, $"Brush '{key}' must be frozen (po:Freeze=\"True\").");

                    var expectedColor = (Color)ColorConverter.ConvertFromString(hex)!;
                    Assert.AreEqual(expectedColor, brush.Color, $"Brush '{key}' color mismatch. Expected {hex}, got {brush.Color}.");
                }

                Assert.IsTrue(theme.Contains("MinThumbViewportConverter"), "Missing MinThumbViewportConverter resource.");
                var converter = theme["MinThumbViewportConverter"] as MinThumbViewportConverter;
                Assert.IsNotNull(converter, "MinThumbViewportConverter must resolve to AeroSpot.Worker.MinThumbViewportConverter.");
                Assert.AreEqual(44.0, converter.MinThumbLength, 1e-9);
            });
        }

        [TestMethod]
        public void AeroSpotTheme_ExposesAllRequiredKeyedAndImplicitStyles()
        {
            StaTestRunner.Run(() =>
            {
                var theme = LoadThemeStandalone();

                var expectedKeyedStyles = new (string Key, Type TargetType)[]
                {
                    ("SlimDarkScrollBarThumb", typeof(Thumb)),
                    ("SlimDarkScrollBar", typeof(ScrollBar)),
                    ("ToggleSwitchStyle", typeof(CheckBox)),
                    ("DarkCheckBoxStyle", typeof(CheckBox)),
                    ("DarkComboBoxStyle", typeof(ComboBox)),
                    ("PrimaryButtonStyle", typeof(Button)),
                    ("SecondaryButtonStyle", typeof(Button)),
                    ("GhostButtonStyle", typeof(Button)),
                    ("DangerButtonStyle", typeof(Button)),
                    ("SuccessButtonStyle", typeof(Button)),
                    ("InfoCircleButtonStyle", typeof(Button)),
                    ("DarkTextBoxStyle", typeof(TextBox)),
                    ("DarkProgressBarStyle", typeof(ProgressBar))
                };

                Assert.HasCount(13, expectedKeyedStyles);

                foreach (var (key, targetType) in expectedKeyedStyles)
                {
                    Assert.IsTrue(theme.Contains(key), $"Missing keyed style '{key}'.");
                    var style = theme[key] as Style;
                    Assert.IsNotNull(style, $"Keyed resource '{key}' must be a Style.");
                    Assert.AreEqual(targetType, style.TargetType, $"Style '{key}' TargetType mismatch.");
                }

                var expectedImplicitTypes = new[]
                {
                    typeof(CheckBox),
                    typeof(ComboBoxItem),
                    typeof(Button),
                    typeof(ContextMenu),
                    typeof(Separator),
                    typeof(MenuItem)
                };

                Assert.HasCount(6, expectedImplicitTypes);

                foreach (var implicitType in expectedImplicitTypes)
                {
                    Assert.IsTrue(theme.Contains(implicitType), $"Missing implicit style for '{implicitType.Name}'.");
                    var style = theme[implicitType] as Style;
                    Assert.IsNotNull(style, $"Implicit resource for '{implicitType.Name}' must be a Style.");
                    Assert.AreEqual(implicitType, style.TargetType, $"Implicit style TargetType mismatch for '{implicitType.Name}'.");
                }

                var implicitCheckBoxStyle = (Style)theme[typeof(CheckBox)];
                var darkCheckBoxStyle = (Style)theme["DarkCheckBoxStyle"];
                Assert.AreSame(darkCheckBoxStyle, implicitCheckBoxStyle.BasedOn,
                    "Implicit CheckBox style must be BasedOn DarkCheckBoxStyle.");

                Assert.IsTrue(theme.Contains(MenuItem.SeparatorStyleKey),
                    "MenuItem.SeparatorStyleKey must be defined for ContextMenu separators.");

                Assert.IsFalse(theme.Contains(typeof(TextBox)),
                    "DarkTextBoxStyle must remain keyed-only and must NOT be an implicit TextBox style.");
            });
        }

        [TestMethod]
        public void DarkProgressBarStyle_BindsPartIndicatorToForeground_AndSupportsIndeterminate()
        {
            StaTestRunner.Run(() =>
            {
                var theme = LoadThemeStandalone();
                var style = (Style)theme["DarkProgressBarStyle"];

                var pb = new ProgressBar
                {
                    Style = style,
                    Width = 200,
                    Height = 6,
                    Minimum = 0,
                    Maximum = 100,
                    Value = 50,
                    Foreground = Brushes.MediumSeaGreen
                };

                Assert.IsTrue(pb.ApplyTemplate(), "DarkProgressBarStyle template failed to apply.");
                pb.Measure(new Size(200, 6));
                pb.Arrange(new Rect(0, 0, 200, 6));
                pb.UpdateLayout();

                var indicator = pb.Template.FindName("PART_Indicator", pb) as Border;
                Assert.IsNotNull(indicator, "DarkProgressBarStyle must define PART_Indicator as a Border.");
                Assert.AreSame(Brushes.MediumSeaGreen, indicator.Background,
                    "PART_Indicator.Background must bind to ProgressBar.Foreground.");

                pb.Foreground = Brushes.Crimson;
                Assert.AreSame(Brushes.Crimson, indicator.Background,
                    "PART_Indicator.Background must update dynamically via TemplateBinding Foreground.");

                var glowRect = pb.Template.FindName("PART_GlowRect", pb) as Border;
                Assert.IsNotNull(glowRect, "DarkProgressBarStyle must define PART_GlowRect.");
                Assert.AreEqual(Visibility.Collapsed, glowRect.Visibility);

                pb.IsIndeterminate = true;
                pb.Measure(new Size(200, 6));
                pb.Arrange(new Rect(0, 0, 200, 6));
                pb.UpdateLayout();

                Assert.AreEqual(Visibility.Visible, glowRect.Visibility,
                    "PART_GlowRect must become Visible when IsIndeterminate is true.");
            });
        }

        [TestMethod]
        public void AeroSpotTheme_ControlTemplates_ApplyWithoutRuntimeErrors()
        {
            StaTestRunner.Run(() =>
            {
                var theme = LoadThemeStandalone();

                var toggle = new CheckBox
                {
                    Style = (Style)theme["ToggleSwitchStyle"],
                    IsChecked = true,
                    Content = "Keep Warm"
                };
                Assert.IsTrue(toggle.ApplyTemplate(), "ToggleSwitchStyle template failed to apply.");
                toggle.Measure(new Size(200, 30));
                toggle.Arrange(new Rect(0, 0, 200, 30));
                var knobTransform = toggle.Template.FindName("KnobTransform", toggle) as TranslateTransform;
                Assert.IsNotNull(knobTransform, "ToggleSwitchStyle must expose KnobTransform.");

                var darkCheckBox = new CheckBox
                {
                    Style = (Style)theme["DarkCheckBoxStyle"],
                    IsChecked = true,
                    Content = "Remember Size"
                };
                Assert.IsTrue(darkCheckBox.ApplyTemplate(), "DarkCheckBoxStyle template failed to apply.");
                var checkMark = darkCheckBox.Template.FindName("CheckMark", darkCheckBox) as System.Windows.Shapes.Path;
                Assert.IsNotNull(checkMark, "DarkCheckBoxStyle must expose CheckMark.");
                Assert.AreEqual(Visibility.Visible, checkMark.Visibility);

                var combo = new ComboBox
                {
                    Style = (Style)theme["DarkComboBoxStyle"],
                    Resources = theme
                };
                combo.Items.Add(new ComboBoxItem { Content = "English", IsSelected = true });
                Assert.IsTrue(combo.ApplyTemplate(), "DarkComboBoxStyle template failed to apply.");
                var dropDownBorder = combo.Template.FindName("DropDownBorder", combo) as Border;
                Assert.IsNotNull(dropDownBorder, "DarkComboBoxStyle must expose DropDownBorder.");

                var textBox = new TextBox
                {
                    Style = (Style)theme["DarkTextBoxStyle"],
                    Text = "Sample"
                };
                Assert.IsTrue(textBox.ApplyTemplate(), "DarkTextBoxStyle template failed to apply.");
                Assert.IsNotNull(textBox.Template.FindName("PART_ContentHost", textBox));

                foreach (string btnKey in new[]
                {
                    "PrimaryButtonStyle",
                    "SecondaryButtonStyle",
                    "GhostButtonStyle",
                    "DangerButtonStyle",
                    "SuccessButtonStyle",
                    "InfoCircleButtonStyle"
                })
                {
                    var btn = new Button { Style = (Style)theme[btnKey], Content = "Action" };
                    Assert.IsTrue(btn.ApplyTemplate(), $"Button style '{btnKey}' template failed to apply.");
                }

                var menuItem = new MenuItem
                {
                    Style = (Style)theme[typeof(MenuItem)],
                    Header = "Delete",
                    Tag = "Danger"
                };
                Assert.IsTrue(menuItem.ApplyTemplate(), "Implicit MenuItem style template failed to apply.");
                var dangerBrush = (SolidColorBrush)theme["DangerBrush"];
                Assert.AreEqual(dangerBrush.Color, ((SolidColorBrush)menuItem.Foreground).Color,
                    "MenuItem with Tag=\"Danger\" must apply DangerBrush foreground.");
            });
        }

        [TestMethod]
        public void EnsureSharedScrollBarResources_LoadsThemeCleanly_AndIsIdempotent()
        {
            StaTestRunner.Run(() =>
            {
                var targetResources = new ResourceDictionary();

                App.EnsureSharedScrollBarResources(targetResources);

                Assert.HasCount(1, targetResources.MergedDictionaries,
                    "EnsureSharedScrollBarResources should merge AeroSpotTheme.xaml once.");
                Assert.IsInstanceOfType(targetResources["SlimDarkScrollBar"], typeof(Style));
                Assert.IsInstanceOfType(targetResources["BgWindowBrush"], typeof(SolidColorBrush));
                Assert.IsInstanceOfType(targetResources["ToggleSwitchStyle"], typeof(Style));

                App.EnsureSharedScrollBarResources(targetResources);

                Assert.HasCount(1, targetResources.MergedDictionaries,
                    "Repeated calls to EnsureSharedScrollBarResources must remain idempotent.");
            });
        }

        [TestMethod]
        public void SolutionProjects_ReferenceZeroThirdPartyUiLibraries()
        {
            string repoRoot = TestEnvironment.RepoRoot;
            string slnPath = Path.Combine(repoRoot, "AeroSpot.sln");
            Assert.IsTrue(File.Exists(slnPath), $"AeroSpot.sln not found at '{slnPath}'.");

            string slnText = File.ReadAllText(slnPath);
            var csprojMatches = Regex.Matches(slnText, "\"([^\"]+\\.csproj)\"", RegexOptions.IgnoreCase);
            var csprojPaths = csprojMatches
                .Select(m => Path.GetFullPath(Path.Combine(repoRoot, m.Groups[1].Value)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            Assert.IsGreaterThanOrEqualTo(5, csprojPaths.Count, $"Expected at least 5 projects in AeroSpot.sln, found {csprojPaths.Count}.");

            string[] bannedUiLibraries =
            {
                "MahApps",
                "MaterialDesign",
                "HandyControl",
                "FluentWPF",
                "ModernWpf",
                "Wpf.Ui",
                "WPF-UI",
                "DevExpress",
                "Telerik",
                "Syncfusion",
                "Infragistics",
                "Actipro",
                "Avalonia",
                "AdonisUI",
                "Panuon",
                "Emoji.Wpf",
                "Hardcodet.NotifyIcon",
                "Extended.Wpf.Toolkit",
                "Xceed"
            };

            foreach (string csprojPath in csprojPaths)
            {
                Assert.IsTrue(File.Exists(csprojPath), $"Project file missing: '{csprojPath}'.");
                var doc = XDocument.Load(csprojPath);

                var packageRefs = doc.Descendants("PackageReference")
                    .Select(e => e.Attribute("Include")?.Value ?? string.Empty);
                var assemblyRefs = doc.Descendants("Reference")
                    .Select(e => e.Attribute("Include")?.Value ?? string.Empty);

                foreach (string refName in packageRefs.Concat(assemblyRefs))
                {
                    if (string.Equals(refName, "SharpVectors.Wpf", StringComparison.OrdinalIgnoreCase))
                    {
                        continue; // Legitimate SVG rendering library used for QuickLook previews
                    }

                    foreach (string banned in bannedUiLibraries)
                    {
                        Assert.IsFalse(
                            refName.Contains(banned, StringComparison.OrdinalIgnoreCase),
                            $"Disallowed third-party UI library '{refName}' found in '{Path.GetFileName(csprojPath)}'.");
                    }
                }
            }

            // Verify AeroSpotTheme.xaml uses only standard WPF XML namespaces and AeroSpot.Worker local namespace
            string themePath = Path.Combine(repoRoot, "src", "AeroSpot.Worker", "Themes", "AeroSpotTheme.xaml");
            Assert.IsTrue(File.Exists(themePath), $"AeroSpotTheme.xaml missing at '{themePath}'.");
            var themeDoc = XDocument.Load(themePath);
            var root = themeDoc.Root ?? throw new InvalidOperationException("AeroSpotTheme.xaml has no root element.");

            foreach (var attr in root.Attributes().Where(a => a.IsNamespaceDeclaration))
            {
                string ns = attr.Value;
                bool isAllowed =
                    ns.StartsWith("http://schemas.microsoft.com/winfx/2006/xaml", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ns, "http://schemas.openxmlformats.org/markup-compatibility/2006", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ns, "clr-namespace:AeroSpot.Worker", StringComparison.Ordinal);

                Assert.IsTrue(isAllowed, $"Unexpected XML namespace '{ns}' in AeroSpotTheme.xaml.");
            }

            // Verify AeroSpot.Tools links Converters.cs & Themes/AeroSpotTheme.xaml without referencing AeroSpot.Worker.csproj
            string toolsCsprojPath = Path.Combine(repoRoot, "src", "AeroSpot.Tools", "AeroSpot.Tools.csproj");
            var toolsDoc = XDocument.Load(toolsCsprojPath);
            var toolsProjectRefs = toolsDoc.Descendants("ProjectReference")
                .Select(e => e.Attribute("Include")?.Value ?? string.Empty)
                .ToList();
            Assert.IsFalse(toolsProjectRefs.Any(p => p.Contains("AeroSpot.Worker.csproj", StringComparison.OrdinalIgnoreCase)),
                "AeroSpot.Tools.csproj must not reference AeroSpot.Worker.csproj directly.");

            Assert.IsTrue(
                toolsDoc.Descendants("Compile").Any(e =>
                    string.Equals(e.Attribute("Include")?.Value, @"..\AeroSpot.Worker\Converters.cs", StringComparison.OrdinalIgnoreCase)),
                "AeroSpot.Tools.csproj must link ..\\AeroSpot.Worker\\Converters.cs.");

            Assert.IsTrue(
                toolsDoc.Descendants("Page").Any(e =>
                    string.Equals(e.Attribute("Include")?.Value, @"..\AeroSpot.Worker\Themes\AeroSpotTheme.xaml", StringComparison.OrdinalIgnoreCase)),
                "AeroSpot.Tools.csproj must link ..\\AeroSpot.Worker\\Themes\\AeroSpotTheme.xaml.");
        }
    }
}
