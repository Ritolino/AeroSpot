using System;
using System.IO;
using AeroSpot.Worker;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AeroSpot.Tests
{
    [TestClass]
    public class PreviewWindowStateMachineTests
    {
        [TestMethod]
        public void StateMachine_TransitionsCleanly_OnRapidToggles()
        {
            StaTestRunner.Run(() =>
            {
                var win = new PreviewWindow();
                Assert.AreEqual(PreviewWindow.PreviewState.Hidden, win.CurrentState);
                Assert.IsFalse(win.IsPreviewVisible);

                string tempFile = Path.Combine(Path.GetTempPath(), $"state_machine_test_{Guid.NewGuid():N}.txt");
                File.WriteAllText(tempFile, "Hello Preview State Machine");

                try
                {
                    // 1. Simula 10 chiamate rapide consecutive a ShowPreviewForFileAsync (come premere Spazio ripetutamente)
                    for (int i = 0; i < 10; i++)
                    {
                        _ = win.ShowPreviewForFileAsync(tempFile, isFromSpotlight: false);
                    }

                    // Alla fine, HidePreview() deve sempre riportare lo stato a Hidden in modo deterministico
                    win.HidePreview();
                    Assert.AreEqual(PreviewWindow.PreviewState.Hidden, win.CurrentState);
                    Assert.IsFalse(win.IsPreviewVisible);
                }
                finally
                {
                    win.HidePreview();
                    if (File.Exists(tempFile)) File.Delete(tempFile);
                }
            });
        }

        [TestMethod]
        public void StateMachine_HidePreview_CancelsInFlightLoading()
        {
            StaTestRunner.Run(() =>
            {
                var win = new PreviewWindow();

                string tempFile = Path.Combine(Path.GetTempPath(), $"state_cancel_test_{Guid.NewGuid():N}.txt");
                File.WriteAllText(tempFile, "Testing cancellation");

                try
                {
                    // Avvia il caricamento
                    _ = win.ShowPreviewForFileAsync(tempFile, isFromSpotlight: false);

                    // Chiudi immediatamente prima che il task completi
                    win.HidePreview();

                    Assert.AreEqual(PreviewWindow.PreviewState.Hidden, win.CurrentState);
                    Assert.IsFalse(win.IsPreviewVisible);
                }
                finally
                {
                    win.HidePreview();
                    if (File.Exists(tempFile)) File.Delete(tempFile);
                }
            });
        }

        [TestMethod]
        public void PreviewWindow_AlwaysOnTop_ConfigurationAffectsTopmostOnDeactivated()
        {
            StaTestRunner.Run(() =>
            {
                var win = new PreviewWindow();
                try
                {
                    // Case 1: QuickLookAlwaysOnTop = false -> OnDeactivated turns Topmost off
                    var configDefault = new AeroSpot.Core.Config.AppConfig { QuickLookAlwaysOnTop = false };
                    win.UpdateConfig(configDefault);
                    win.Topmost = true;

                    var onDeactivatedMethod = typeof(PreviewWindow).GetMethod("OnDeactivated", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    Assert.IsNotNull(onDeactivatedMethod);
                    onDeactivatedMethod.Invoke(win, new object[] { EventArgs.Empty });

                    Assert.IsFalse(win.Topmost, "Quando QuickLookAlwaysOnTop è false, Topmost deve essere rilasciato alla deattivazione.");

                    // Case 2: QuickLookAlwaysOnTop = true -> OnDeactivated retains Topmost = true
                    var configPinned = new AeroSpot.Core.Config.AppConfig { QuickLookAlwaysOnTop = true };
                    win.UpdateConfig(configPinned);
                    Assert.IsTrue(win.Topmost, "UpdateConfig con QuickLookAlwaysOnTop = true deve impostare Topmost = true.");

                    onDeactivatedMethod.Invoke(win, new object[] { EventArgs.Empty });
                    Assert.IsTrue(win.Topmost, "Quando QuickLookAlwaysOnTop è true, Topmost deve rimanere true anche dopo OnDeactivated.");
                }
                finally
                {
                    win.HidePreview();
                }
            });
        }

        [TestMethod]
        public void ShouldNavigateExplorerOnArrowKey_OnlyYieldsToViewerWhenFocusedOrZoomed()
        {
            var arrows = new[]
            {
                System.Windows.Input.Key.Left,
                System.Windows.Input.Key.Right,
                System.Windows.Input.Key.Up,
                System.Windows.Input.Key.Down
            };

            // 1. Unclicked Markdown/HTML/Spreadsheet/Text preview: all arrows navigate folder
            foreach (var key in arrows)
            {
                Assert.IsTrue(PreviewWindow.ShouldNavigateExplorerOnArrowKey(
                    key, isFlowDocFocused: false, isTextBoxFocused: false, isSpreadsheetFocused: false, isPdfZoomed: false),
                    $"Expected {key} to navigate Explorer when no inner viewer has focus.");
            }

            // 2. Clicked Markdown/HTML FlowDocument: Up/Down scroll document, Left/Right still navigate files
            Assert.IsFalse(PreviewWindow.ShouldNavigateExplorerOnArrowKey(
                System.Windows.Input.Key.Up, isFlowDocFocused: true, isTextBoxFocused: false, isSpreadsheetFocused: false, isPdfZoomed: false));
            Assert.IsFalse(PreviewWindow.ShouldNavigateExplorerOnArrowKey(
                System.Windows.Input.Key.Down, isFlowDocFocused: true, isTextBoxFocused: false, isSpreadsheetFocused: false, isPdfZoomed: false));
            Assert.IsTrue(PreviewWindow.ShouldNavigateExplorerOnArrowKey(
                System.Windows.Input.Key.Left, isFlowDocFocused: true, isTextBoxFocused: false, isSpreadsheetFocused: false, isPdfZoomed: false));
            Assert.IsTrue(PreviewWindow.ShouldNavigateExplorerOnArrowKey(
                System.Windows.Input.Key.Right, isFlowDocFocused: true, isTextBoxFocused: false, isSpreadsheetFocused: false, isPdfZoomed: false));

            // 3. Clicked TextBox / Spreadsheet / Zoomed PDF: arrows stay inside control
            foreach (var key in arrows)
            {
                Assert.IsFalse(PreviewWindow.ShouldNavigateExplorerOnArrowKey(
                    key, isFlowDocFocused: false, isTextBoxFocused: true, isSpreadsheetFocused: false, isPdfZoomed: false));
                Assert.IsFalse(PreviewWindow.ShouldNavigateExplorerOnArrowKey(
                    key, isFlowDocFocused: false, isTextBoxFocused: false, isSpreadsheetFocused: true, isPdfZoomed: false));
                Assert.IsFalse(PreviewWindow.ShouldNavigateExplorerOnArrowKey(
                    key, isFlowDocFocused: false, isTextBoxFocused: false, isSpreadsheetFocused: false, isPdfZoomed: true));
            }
        }
    }
}
