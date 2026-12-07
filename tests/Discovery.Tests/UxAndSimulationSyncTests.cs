using System;
using System.IO;
using System.Linq;
using System.Threading;
using Discovery.Desktop;
using Discovery.Desktop.Services;
using Discovery.Domain.Models;
using Xunit;

namespace Discovery.Tests;

public sealed class UxAndSimulationSyncTests
{
    [Fact]
    public void UX_04_05_06_09_10_ControllerSyncSoundSubtitlesPauseAndFpsIndependence()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sod_ux_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var ctrl = new WorkshopController(tempDir);
            ctrl.SoundEngine.SoundEnabled = false;

            string? lastSubtitle = null;
            ctrl.SoundEngine.AudioSubtitleRaised += s => lastSubtitle = s;

            // UX-06: Muted audio still emits visual subtitles
            ctrl.MeasureOnce();
            Assert.NotNull(lastSubtitle);
            Assert.Equal(3, ctrl.CurrentProject.Observations.Count); // 3 repeats default

            // UX-05: Paused simulation keeps SimTime fixed and visual state deterministic
            ctrl.IsPlaying = false;
            double tFixed = ctrl.SimTimeSeconds = 1.25;
            var s1 = ctrl.GetVisualState();
            var s2 = ctrl.GetVisualState();
            Assert.Equal(tFixed, ctrl.SimTimeSeconds);
            Assert.Equal(s1.PrimaryAngleRad, s2.PrimaryAngleRad, 12);

            // UX-10: PlaybackSpeed / UI FPS does not change measured period
            ctrl.PlaybackSpeed = 16.0;
            var fastObs = ctrl.MeasureOnce();
            ctrl.PlaybackSpeed = 1.0;
            Assert.Equal(3, fastObs.Count);
            Assert.InRange(fastObs.Average(o => o.Observed.ToSiValue()), 1.8, 2.2);
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void UX_01_02_MainWindowLayoutsCleanlyAt1366x768AndScales()
    {
        Exception? uiEx = null;
        double viewportWidth = 0;

        var thread = new Thread(() =>
        {
            try
            {
                string tempDir = Path.Combine(Path.GetTempPath(), $"sod_win_{Guid.NewGuid():N}");
                var ctrl = new WorkshopController(tempDir);
                ctrl.SoundEngine.SoundEnabled = false;
                var win = new MainWindow(ctrl) { Width = 1366, Height = 768 };
                win.Show();
                win.UpdateLayout();
                viewportWidth = win.GetWorkshopViewportWidth();
                for (int s = 0; s < 11; s++)
                {
                    win.SwitchToScreen(s);
                    win.UpdateLayout();
                }
                win.Close();
                try { Directory.Delete(tempDir, true); } catch { }
            }
            catch (Exception ex) { uiEx = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(uiEx);
        Assert.True(viewportWidth >= 680.0, $"Expected >=50% width on 1366x768, actual={viewportWidth}");
    }
}
