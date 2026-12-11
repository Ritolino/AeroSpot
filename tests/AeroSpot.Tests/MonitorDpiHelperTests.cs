using System;
using System.IO;
using System.Windows.Media;
using AeroSpot.Core.Search;
using AeroSpot.Worker.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AeroSpot.Tests
{
    [TestClass]
    public class MonitorDpiHelperTests
    {
        [TestMethod]
        public void ComputePhysicalRect_MixedDpiDualMonitor_PlacesCenteredWindowInsideTargetMonitor()
        {
            // Monitor 1 (Left, Primary): 1920x1080 @ 100%
            // Monitor 2 (Right, Secondary 4K): 3840x2160 @ 200%, starts at physical X=1920
            var secondaryRight4K = new MonitorMetrics(
                WorkLeftPx: 1920,
                WorkTopPx: 0,
                WorkWidthPx: 3840,
                WorkHeightPx: 2080,
                DpiScaleX: 2.0,
                DpiScaleY: 2.0);

            var bounds = MonitorDpiHelper.ComputeSpotlightBounds(secondaryRight4K);
            Assert.AreEqual(680.0, bounds.WidthDip, 0.001);

            var rect = MonitorDpiHelper.ComputePhysicalRect(
                secondaryRight4K,
                bounds.LeftOffsetDip,
                bounds.TopOffsetDip,
                bounds.WidthDip,
                bounds.MaxHeightDip);

            // Must land inside [1920, 5760], NOT inside primary monitor [0, 1920)
            Assert.IsTrue(rect.X >= 1920 && rect.X + rect.WidthPx <= 1920 + 3840,
                $"Expected physical rect inside secondary 4K monitor [1920..5760], got X={rect.X}, W={rect.WidthPx}");

            // Negative-coordinate left monitor (-3840x2160 @ 200%)
            var leftNegative4K = new MonitorMetrics(-3840, 0, 3840, 2080, 2.0, 2.0);
            var negBounds = MonitorDpiHelper.ComputeSpotlightBounds(leftNegative4K);
            var negRect = MonitorDpiHelper.ComputePhysicalRect(
                leftNegative4K,
                negBounds.LeftOffsetDip,
                negBounds.TopOffsetDip,
                negBounds.WidthDip,
                negBounds.MaxHeightDip);

            Assert.IsTrue(negRect.X >= -3840 && negRect.X + negRect.WidthPx <= 0,
                $"Expected physical rect inside negative monitor [-3840..0], got X={negRect.X}, W={negRect.WidthPx}");
        }

        [TestMethod]
        public void ComputeSpotlightBounds_AllResolutionsAndDpis_Keeps680WidthOnStandardWideAndFitsWorkArea()
        {
            var standardAndWide = new[]
            {
                new MonitorMetrics(0, 0, 1920, 1040, 1.0, 1.0),   // 1080p @ 100%
                new MonitorMetrics(0, 0, 1920, 1040, 1.25, 1.25), // 1080p @ 125%
                new MonitorMetrics(0, 0, 1920, 1020, 1.5, 1.5),   // 1080p @ 150%
                new MonitorMetrics(0, 0, 2560, 1400, 1.0, 1.0),   // 1440p @ 100%
                new MonitorMetrics(0, 0, 2560, 1400, 1.25, 1.25), // 1440p @ 125%
                new MonitorMetrics(0, 0, 2560, 1400, 1.5, 1.5),   // 1440p @ 150%
                new MonitorMetrics(0, 0, 3840, 2080, 1.5, 1.5),   // 4K @ 150%
                new MonitorMetrics(0, 0, 3840, 2080, 1.75, 1.75), // 4K @ 175%
                new MonitorMetrics(0, 0, 3840, 2080, 2.0, 2.0),   // 4K @ 200%
                new MonitorMetrics(0, 0, 3440, 1400, 1.0, 1.0),   // 21:9 Ultrawide @ 100%
                new MonitorMetrics(0, 0, 5120, 1400, 1.0, 1.0),   // 32:9 Super Ultrawide @ 100%
                new MonitorMetrics(0, 0, 1080, 1880, 1.0, 1.0),   // Portrait 1080x1920 @ 100%
            };

            foreach (var m in standardAndWide)
            {
                var b = MonitorDpiHelper.ComputeSpotlightBounds(m);
                Assert.AreEqual(680.0, b.WidthDip, 0.001, $"Expected fixed 680 DIP on {m}");
                Assert.IsLessThanOrEqualTo(m.WorkHeightDip + 0.01, b.TopOffsetDip + b.MaxHeightDip,
                    $"Spotlight overflowed vertically on {m}: Top={b.TopOffsetDip}, MaxH={b.MaxHeightDip}, WorkH={m.WorkHeightDip}");
            }

            // Very narrow portrait screen (e.g. 900px wide @ 150% => 600 DIP) clamps safely
            var narrowPortrait = new MonitorMetrics(0, 0, 900, 1600, 1.5, 1.5);
            var narrowBounds = MonitorDpiHelper.ComputeSpotlightBounds(narrowPortrait);
            Assert.IsTrue(narrowBounds.WidthDip < 680.0 && narrowBounds.WidthDip >= 420.0);
        }

        [TestMethod]
        public void ComputeSettingsBounds_1080pAt150Percent_PreventsVerticalFooterClipping()
        {
            // 1920x1020 work area @ 150% => 1280x680 DIP
            var m1080p150 = new MonitorMetrics(0, 0, 1920, 1020, 1.5, 1.5);
            var settingsBounds = MonitorDpiHelper.ComputeSettingsBounds(m1080p150);

            Assert.AreEqual(708.0, settingsBounds.WidthDip, 0.01);
            Assert.IsLessThanOrEqualTo(630.0, settingsBounds.HeightDip,
                $"Settings height on 1080p@150% should fit comfortably without footer clipping, got {settingsBounds.HeightDip}");
            Assert.IsGreaterThanOrEqualTo(0.0, settingsBounds.TopOffsetDip);
        }

        [TestMethod]
        public void EffectiveContentWidthDip_Ultrawide21x9And32x9_CapsDocumentLayoutWidth()
        {
            var standard16x9 = new MonitorMetrics(0, 0, 2560, 1400, 1.0, 1.0);
            Assert.IsFalse(standard16x9.IsUltrawide);
            Assert.AreEqual(2560.0, standard16x9.EffectiveContentWidthDip, 0.01);

            var uw21x9 = new MonitorMetrics(0, 0, 3440, 1400, 1.0, 1.0);
            Assert.IsTrue(uw21x9.IsUltrawide);
            Assert.IsLessThan(uw21x9.WorkWidthDip, uw21x9.EffectiveContentWidthDip);

            var suw32x9 = new MonitorMetrics(0, 0, 5120, 1400, 1.0, 1.0);
            Assert.IsTrue(suw32x9.IsUltrawide);
            Assert.IsLessThan(2800.0, suw32x9.EffectiveContentWidthDip);
        }

        [TestMethod]
        public void PreviewDecodeAndPdfScale_AdaptToMonitorResolutionAndDpi()
        {
            Assert.AreEqual(2560, MonitorDpiHelper.ComputePreviewDecodeDimension(1920));
            Assert.AreEqual(2560, MonitorDpiHelper.ComputePreviewDecodeDimension(2560));
            Assert.AreEqual(3840, MonitorDpiHelper.ComputePreviewDecodeDimension(3840));
            Assert.AreEqual(4096, MonitorDpiHelper.ComputePreviewDecodeDimension(5120));

            Assert.AreEqual(2.0, MonitorDpiHelper.ComputePdfRenderScale(1.0), 0.001);
            Assert.AreEqual(2.0, MonitorDpiHelper.ComputePdfRenderScale(1.25), 0.001);
            Assert.AreEqual(2.4, MonitorDpiHelper.ComputePdfRenderScale(1.5), 0.001);
            Assert.AreEqual(3.0, MonitorDpiHelper.ComputePdfRenderScale(2.0), 0.001);
        }

        [TestMethod]
        public void AppManifests_AllExecutablesDeclarePerMonitorV2()
        {
            string[] projects = { "AeroSpot.Host", "AeroSpot.Worker", "AeroSpot.Tools" };
            foreach (string proj in projects)
            {
                string manifestPath = Path.Combine(TestEnvironment.RepoRoot, "src", proj, "app.manifest");
                Assert.IsTrue(File.Exists(manifestPath), $"Missing app.manifest for {proj}");

                string content = File.ReadAllText(manifestPath);
                Assert.IsTrue(content.Contains("<dpiAwareness", StringComparison.Ordinal) &&
                              content.Contains("PerMonitorV2", StringComparison.Ordinal),
                    $"{proj}/app.manifest must declare PerMonitorV2");

                string csprojPath = Path.Combine(TestEnvironment.RepoRoot, "src", proj, $"{proj}.csproj");
                string csproj = File.ReadAllText(csprojPath);
                Assert.IsTrue(csproj.Contains("<ApplicationManifest>app.manifest</ApplicationManifest>", StringComparison.Ordinal),
                    $"{proj}.csproj must reference app.manifest");
            }
        }

        [TestMethod]
        public void IconService_BuiltInIcons_ReturnFrozenVectorDrawingImage()
        {
            StaTestRunner.Run(() =>
            {
                ImageSource?[] icons =
                {
                    IconService.GetCalculatorIcon(),
                    IconService.GetConversionIcon(),
                    IconService.GetAeroSpotSettingsIcon(),
                    IconService.GetSettingsIcon(),
                    IconService.GetSearchIcon()
                };

                foreach (var icon in icons)
                {
                    Assert.IsNotNull(icon, "Built-in vector icon must not be null.");
                    Assert.IsInstanceOfType<DrawingImage>(icon, "Built-in icon must be resolution-independent DrawingImage.");
                    Assert.IsTrue(icon.IsFrozen, "Built-in DrawingImage must be frozen for thread-safe caching.");
                }
            });
        }

        [TestMethod]
        public void SqliteIndexDatabase_ShrinkMemory_ExecutesCleanly()
        {
            string tempDb = Path.Combine(Path.GetTempPath(), $"AeroSpot_ShrinkTest_{Guid.NewGuid():N}.db");
            try
            {
                using var db = new SqliteIndexDatabase(tempDb);
                db.ShrinkMemory();
            }
            finally
            {
                try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
                try { if (File.Exists(tempDb + "-wal")) File.Delete(tempDb + "-wal"); } catch { }
                try { if (File.Exists(tempDb + "-shm")) File.Delete(tempDb + "-shm"); } catch { }
            }
        }
    }
}
