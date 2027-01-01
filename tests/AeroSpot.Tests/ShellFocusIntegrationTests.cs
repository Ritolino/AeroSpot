using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using AeroSpot.Core.Config;
using AeroSpot.Host.Services;
using AeroSpot.Worker.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AeroSpot.Tests
{
    [TestClass]
    public class ShellFocusIntegrationTests
    {
        [TestMethod]
        public async Task WorkerManager_ShowPreviewAsync_LaunchesWorkerAndSendsIpc()
        {
            var config = AppConfig.Load();
            config.WorkerIdleTimeoutSeconds = 4; // Breve timeout per il test

            string pipeName = $"AeroSpot_TestPipe_Shell_{Guid.NewGuid():N}";
            using var manager = new WorkerManager(config, pipeName);
            try
            {
                string sampleFile = Path.Combine(AppContext.BaseDirectory, "AeroSpot.Core.dll");
                Assert.IsTrue(File.Exists(sampleFile), "Sample file for preview must exist.");

                // 1. Prima chiamata: avvio a freddo e invio comando
                var swCold = Stopwatch.StartNew();
                bool coldResult = await manager.ShowPreviewAsync(sampleFile);
                swCold.Stop();

                Assert.IsTrue(coldResult, "ShowPreviewAsync (Cold) must return true.");
                Assert.IsTrue(manager.IsWorkerRunning, "Worker process must be running.");
                Assert.IsTrue(manager.IsIpcConnected, "IPC must be connected.");

                // 2. Seconda chiamata: avvio a caldo
                var swWarm = Stopwatch.StartNew();
                bool warmResult = await manager.ShowPreviewAsync(sampleFile);
                swWarm.Stop();

                Assert.IsTrue(warmResult, "ShowPreviewAsync (Warm) must return true.");
                Assert.IsLessThan(1500L, swWarm.ElapsedMilliseconds, $"Warm IPC dispatch should complete under 1500ms, actual: {swWarm.ElapsedMilliseconds}ms");
            }
            finally
            {
                // Arresto pulito garantito anche in caso di fallimento assert
                await manager.StopWorkerAsync(3000);
                Assert.IsFalse(manager.IsWorkerRunning, "Worker must stop cleanly.");
            }
        }

        [TestMethod]
        public async Task PreviewLoader_FolderPreview_ReturnsFolderMetadata()
        {
            string projectDir = TestEnvironment.RepoRoot;
            Assert.IsTrue(Directory.Exists(projectDir));

            var model = await PreviewLoader.LoadAsync(projectDir);

            Assert.AreEqual(PreviewType.Generic, model.Type);
            Assert.IsTrue(model.IsFolder, "model.IsFolder deve essere true per le cartelle.");
            Assert.IsTrue(model.Subtitle == "Cartella di file" || model.Subtitle == "File folder");
            Assert.IsTrue(model.DetailsText.Contains("Percorso:") || model.DetailsText.Contains("Path:"));

            // Test del calcolo asincrono dimensioni cartella
            using var cts = new System.Threading.CancellationTokenSource();
            var sizeResult = await PreviewLoader.CalculateDirectorySizeAsync(projectDir, cts.Token);
            Assert.IsTrue(sizeResult.HasValue);
#pragma warning disable MSTEST0037
            Assert.IsTrue(sizeResult.Value.TotalBytes > 0, "TotalBytes deve essere maggiore di zero.");
            Assert.IsTrue(sizeResult.Value.FileCount > 0, "FileCount deve essere maggiore di zero.");
#pragma warning restore MSTEST0037
        }

        [TestMethod]
        public void PreviewLoader_VideoPreview_IdentifiesVideoFormats()
        {
            Assert.IsTrue(PreviewLoader.IsVideoExtension(".mp4"));
            Assert.IsTrue(PreviewLoader.IsVideoExtension(".mkv"));
            Assert.IsTrue(PreviewLoader.IsVideoExtension(".avi"));
            Assert.IsTrue(PreviewLoader.IsVideoExtension(".mov"));
            Assert.IsTrue(PreviewLoader.IsVideoExtension(".h264"));
            Assert.IsTrue(PreviewLoader.IsVideoExtension(".h265"));
            Assert.IsFalse(PreviewLoader.IsVideoExtension(".txt"));
        }
    }
}
