using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Resources;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AeroSpot.Worker;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AeroSpot.Tests
{
    [TestClass]
    public class FloatingNotificationWindowTests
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

        private static string ResolveAeroSpotToolsDllPath()
        {
            string repoRoot = TestEnvironment.RepoRoot;
            string[] configs = AppContext.BaseDirectory.Contains("\\Debug\\", StringComparison.OrdinalIgnoreCase)
                ? new[] { "Debug", "Release" }
                : new[] { "Release", "Debug" };

            foreach (string config in configs)
            {
                string candidate = Path.Combine(
                    repoRoot,
                    "src",
                    "AeroSpot.Tools",
                    "bin",
                    "x64",
                    config,
                    "net10.0-windows10.0.19041.0",
                    "AeroSpot.Tools.dll");

                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            Assert.Fail($"Compiled AeroSpot.Tools.dll not found under src\\AeroSpot.Tools\\bin\\x64\\{{Release,Debug}}\\net10.0-windows10.0.19041.0.");
            return string.Empty;
        }

        [TestMethod]
        public void FloatingNotificationWindow_WorkerContext_AppliesGraphiteThemeAndPreservesProgressForeground()
        {
            StaTestRunner.Run(() =>
            {
                var toast = new FloatingNotificationWindow();
                try
                {
                    Assert.IsFalse(toast.Resources.Contains("ToastBtnStyle"),
                        "Legacy ToastBtnStyle must be removed in favor of AeroSpotTheme button styles.");
                    Assert.IsNotEmpty(toast.Resources.MergedDictionaries,
                        "FloatingNotificationWindow must merge Themes/AeroSpotTheme.xaml in Window.Resources.");

                    var rootBorder = toast.FindName("RootBorder") as Border;
                    Assert.IsNotNull(rootBorder);
                    Assert.AreEqual(ColorFromHex("#1C1C1E"), ((SolidColorBrush)rootBorder.Background).Color,
                        "RootBorder.Background must match BgPopupBrush (#1C1C1E).");
                    Assert.AreEqual(ColorFromHex("#3D3D42"), ((SolidColorBrush)rootBorder.BorderBrush).Color,
                        "RootBorder.BorderBrush must match BorderWindowBrush (#3D3D42).");

                    var txtTitle = toast.FindName("TxtTitle") as TextBlock;
                    var txtDetail = toast.FindName("TxtDetail") as TextBlock;
                    Assert.IsNotNull(txtTitle);
                    Assert.IsNotNull(txtDetail);
                    Assert.AreEqual(ColorFromHex("#F5F5F7"), ((SolidColorBrush)txtTitle.Foreground).Color);
                    Assert.AreEqual(ColorFromHex("#A1A1A6"), ((SolidColorBrush)txtDetail.Foreground).Color);

                    Button? closeBtn = FindLogicalChildren<Button>(toast)
                        .FirstOrDefault(b => string.Equals(b.Content?.ToString(), "✕", StringComparison.Ordinal));
                    Assert.IsNotNull(closeBtn, "Close button '✕' must exist.");
                    var ghostStyle = toast.TryFindResource("GhostButtonStyle") as Style;
                    Assert.IsNotNull(ghostStyle);
                    Assert.AreSame(ghostStyle, closeBtn.Style, "Close button must use GhostButtonStyle.");
                    Assert.AreEqual(20.0, closeBtn.Width, 1e-6);
                    Assert.AreEqual(20.0, closeBtn.Height, 1e-6);
                    Assert.AreEqual(new Thickness(0), closeBtn.Padding, "Close button must override GhostButtonStyle padding with 0.");

                    var btnShowInFolder = toast.FindName("BtnShowInFolder") as Button;
                    Assert.IsNotNull(btnShowInFolder);
                    var secondaryStyle = toast.TryFindResource("SecondaryButtonStyle") as Style;
                    Assert.IsNotNull(secondaryStyle);
                    Assert.AreSame(secondaryStyle, btnShowInFolder.Style, "BtnShowInFolder must use SecondaryButtonStyle.");
                    Assert.AreEqual(new Thickness(10, 5, 10, 5), btnShowInFolder.Padding);
                    Assert.AreEqual(12.0, btnShowInFolder.FontSize, 1e-6);
                    Assert.AreEqual(new Thickness(8, 0, 0, 0), btnShowInFolder.Margin);

                    var progressBar = toast.FindName("ProgressBar") as ProgressBar;
                    Assert.IsNotNull(progressBar);
                    var darkProgressStyle = toast.TryFindResource("DarkProgressBarStyle") as Style;
                    Assert.IsNotNull(darkProgressStyle);
                    Assert.AreSame(darkProgressStyle, progressBar.Style, "ProgressBar must use DarkProgressBarStyle.");
                    Assert.AreEqual(4.0, progressBar.Height, 1e-6);
                    Assert.AreEqual(ColorFromHex("#38BDF8"), ((SolidColorBrush)progressBar.Foreground).Color);

                    Assert.IsTrue(progressBar.ApplyTemplate(), "ProgressBar DarkProgressBarStyle template failed to apply.");
                    progressBar.Measure(new Size(300, 4));
                    progressBar.Arrange(new Rect(0, 0, 300, 4));
                    progressBar.UpdateLayout();

                    var indicator = progressBar.Template.FindName("PART_Indicator", progressBar) as Border;
                    Assert.IsNotNull(indicator, "DarkProgressBarStyle must define PART_Indicator.");

                    toast.SetSuccess("Ok", "Done");
                    Assert.AreSame(Brushes.MediumSeaGreen, progressBar.Foreground, "SetSuccess must set ProgressBar.Foreground to MediumSeaGreen.");
                    Assert.AreSame(Brushes.MediumSeaGreen, indicator.Background, "PART_Indicator.Background must reflect MediumSeaGreen.");

                    toast.SetError("Err", "Fail");
                    Assert.AreSame(Brushes.Crimson, progressBar.Foreground, "SetError must set ProgressBar.Foreground to Crimson.");
                    Assert.AreSame(Brushes.Crimson, indicator.Background, "PART_Indicator.Background must reflect Crimson.");
                }
                finally
                {
                    toast.Close();
                }
            });
        }

        [TestMethod]
        public void FloatingNotificationWindow_AeroSpotToolsDll_LoadsCompiledBamlWithoutAppXaml()
        {
            string toolsDllPath = ResolveAeroSpotToolsDllPath();

            // Verify embedded BAML resources inside AeroSpot.Tools.g.resources
            Assembly toolsAsm = Assembly.LoadFrom(toolsDllPath);
            using Stream? gResStream = toolsAsm.GetManifestResourceStream("AeroSpot.Tools.g.resources");
            Assert.IsNotNull(gResStream, "AeroSpot.Tools.g.resources manifest stream must exist.");

            using var reader = new ResourceReader(gResStream);
            var resourceKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var enumerator = reader.GetEnumerator();
            while (enumerator.MoveNext())
            {
                if (enumerator.Key is string key)
                {
                    resourceKeys.Add(key);
                }
            }

            Assert.Contains("themes/aerospottheme.baml", resourceKeys, "AeroSpot.Tools must embed themes/aerospottheme.baml.");
            Assert.Contains("floatingnotificationwindow.baml", resourceKeys, "AeroSpot.Tools must embed floatingnotificationwindow.baml.");

            StaTestRunner.Run(() =>
            {
                Type? toolsToastType = toolsAsm.GetType("AeroSpot.Worker.FloatingNotificationWindow", throwOnError: true);
                Assert.IsNotNull(toolsToastType);

                var toolsToast = (Window)Activator.CreateInstance(toolsToastType)!;
                try
                {
                    Assert.IsNotEmpty(toolsToast.Resources.MergedDictionaries,
                        "Standalone AeroSpot.Tools FloatingNotificationWindow must merge Themes/AeroSpotTheme.xaml.");

                    var rootBorder = toolsToast.FindName("RootBorder") as Border;
                    Assert.IsNotNull(rootBorder);
                    Assert.AreEqual(ColorFromHex("#1C1C1E"), ((SolidColorBrush)rootBorder.Background).Color);
                    Assert.AreEqual(ColorFromHex("#3D3D42"), ((SolidColorBrush)rootBorder.BorderBrush).Color);

                    var progressBar = toolsToast.FindName("ProgressBar") as ProgressBar;
                    Assert.IsNotNull(progressBar);
                    Assert.IsTrue(progressBar.ApplyTemplate(), "AeroSpot.Tools ProgressBar template failed to apply.");

                    MethodInfo setSuccess = toolsToastType.GetMethod("SetSuccess", BindingFlags.Public | BindingFlags.Instance)!;
                    setSuccess.Invoke(toolsToast, new object?[] { "Ok", "Done", null, 4000 });
                    Assert.AreSame(Brushes.MediumSeaGreen, progressBar.Foreground);

                    MethodInfo setError = toolsToastType.GetMethod("SetError", BindingFlags.Public | BindingFlags.Instance)!;
                    setError.Invoke(toolsToast, new object?[] { "Err", "Fail" });
                    Assert.AreSame(Brushes.Crimson, progressBar.Foreground);
                }
                finally
                {
                    toolsToast.Close();
                }
            });
        }
    }
}
