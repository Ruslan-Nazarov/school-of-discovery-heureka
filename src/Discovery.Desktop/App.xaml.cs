using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Discovery.Desktop.Services;

namespace Discovery.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string[] args = e.Args;
        if (args.Length >= 2 && args[0].Equals("--verify-all", StringComparison.OrdinalIgnoreCase))
        {
            string outDir = Path.GetFullPath(args[1]);
            RunHeadlessVerification(outDir);
            Shutdown(0);
            return;
        }

        bool smokeExit = args.Any(a => a.Equals("--smoke-exit", StringComparison.OrdinalIgnoreCase));
        var win = new MainWindow();
        MainWindow = win;
        win.Show();

        if (smokeExit)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                win.Close();
                Shutdown(0);
            };
            timer.Start();
        }
    }

    private static void RunHeadlessVerification(string outDir)
    {
        Directory.CreateDirectory(outDir);
        string screensDir = Path.Combine(outDir, "screens");
        string expDir = Path.Combine(outDir, "experiments");
        Directory.CreateDirectory(screensDir);
        Directory.CreateDirectory(expDir);

        string tempDbRoot = Path.Combine(outDir, "sandbox_workspace");
        var controller = new WorkshopController(tempDbRoot);
        controller.SoundEngine.SoundEnabled = false;

        var win = new MainWindow(controller);
        win.Width = 1366;
        win.Height = 768;
        win.Show();
        DoEvents();

        // Capture all 11 UI screens at 1366x768 to verify UX-01 and screen completeness
        var screenShots = new List<string>();
        for (int i = 0; i < 11; i++)
        {
            win.SwitchToScreen(i);
            DoEvents();
            string png = Path.Combine(screensDir, $"screen_{i:D2}.png");
            SaveControlPng(win, png);
            screenShots.Add(png);
        }

        // Exercise ALL 24 experiments E01..E24 with blind agent, export CSV/HTML/replay, and capture PNG
        win.SwitchToScreen(2); // Workshop screen
        var expManifest = new List<object>();
        foreach (var spec in controller.ExperimentCatalog.All)
        {
            controller.StartNewExpedition(spec.Code, spec.EraYear, spec.StrictHistoryDefault, counterfactual: !spec.StrictHistoryDefault,
                seed: 101, Discovery.Domain.Models.DifficultyLayer.Investigation,
                Discovery.Domain.Models.GameMode.Researcher, Discovery.Domain.Models.AutonomyMode.AutonomousLimited);
            controller.SimTimeSeconds = 0.65;
            var agentRes = controller.RunOfflineBlindScientist();

            string singleExpDir = Path.Combine(expDir, spec.Code);
            var exported = controller.ExportBundle(singleExpDir);
            File.WriteAllText(Path.Combine(singleExpDir, "replay_events.json"),
                JsonSerializer.Serialize(controller.CurrentProject.Events, new JsonSerializerOptions { WriteIndented = true }));

            win.RefreshAllBindings();
            DoEvents();
            string expPng = Path.Combine(singleExpDir, $"{spec.Code}_workshop.png");
            SaveControlPng(win, expPng);

            expManifest.Add(new
            {
                spec.Code,
                spec.TitleRu,
                spec.EraYear,
                spec.IsCampaignMission,
                Observations = agentRes.TrainingObservations.Count + agentRes.HeldOutObservations.Count,
                FinalStrength = agentRes.FinalStrength.ToString(),
                WinnerFormula = agentRes.BestHypothesis?.FormulaExpression,
                HeldOutMae = agentRes.HeldOutEvaluation?.HeldOutMae,
                Screenshot = expPng,
                CsvPath = exported.CsvPath,
                HtmlPath = exported.HtmlReportPath
            });
        }

        // Run 20-seed Benchmark B01 and Science Oracle measurements
        var b01 = Discovery.Agents.AgentBenchmarkRunner.RunBenchmarkB01(controller.PhysicsEngine, 20);
        var worldStd = new Discovery.Domain.Models.WorldConfig();
        var rngEnv = new Discovery.Domain.Random.Pcg32Rng(101);
        double t3 = controller.PhysicsEngine.ExecuteTruthSimulation(
            new Discovery.Domain.Models.ExperimentSetupRequest("sci1", "E01_pendulum_1600", "E01", "nonlinear_pendulum_v1",
                new Dictionary<string, Discovery.Domain.Units.Quantity> { ["length"] = new(1.0, "m"), ["angle"] = new(3.0, "deg") },
                "clock_17c_reconstruction_01"), worldStd, rngEnv).TrueOutputsSi["period"];
        double t60 = controller.PhysicsEngine.ExecuteTruthSimulation(
            new Discovery.Domain.Models.ExperimentSetupRequest("sci4", "E01_pendulum_1600", "E01", "nonlinear_pendulum_v1",
                new Dictionary<string, Discovery.Domain.Units.Quantity> { ["length"] = new(1.0, "m"), ["angle"] = new(60.0, "deg") },
                "clock_17c_reconstruction_01"), worldStd, rngEnv).TrueOutputsSi["period"];
        double tL4 = controller.PhysicsEngine.ExecuteTruthSimulation(
            new Discovery.Domain.Models.ExperimentSetupRequest("sci2", "E01_pendulum_1600", "E01", "nonlinear_pendulum_v1",
                new Dictionary<string, Discovery.Domain.Units.Quantity> { ["length"] = new(4.0, "m"), ["angle"] = new(3.0, "deg") },
                "clock_17c_reconstruction_01"), worldStd, rngEnv).TrueOutputsSi["period"];
        double tIdeal = 2.0 * Math.PI * Math.Sqrt(1.0 / 9.80665);

        File.WriteAllText(Path.Combine(outDir, "benchmarks_and_science.json"),
            JsonSerializer.Serialize(new
            {
                science_numbers = new
                {
                    t_3deg_s = t3,
                    t_ideal_small_angle_s = tIdeal,
                    sci01_rel_error_pct = Math.Abs(t3 - tIdeal) / tIdeal * 100.0,
                    t_L4_s = tL4,
                    sci02_ratio_L4_over_L1 = tL4 / t3,
                    t_60deg_s = t60,
                    sci04_increase_pct = (t60 / t3 - 1.0) * 100.0
                },
                benchmark_b01 = b01
            }, new JsonSerializerOptions { WriteIndented = true }));

        File.WriteAllText(Path.Combine(outDir, "verification_manifest.json"),
            JsonSerializer.Serialize(new
            {
                verified_at = DateTimeOffset.UtcNow,
                resolution = "1366x768",
                screens_captured = screenShots.Count,
                experiments_verified = expManifest.Count,
                experiments = expManifest
            }, new JsonSerializerOptions { WriteIndented = true }));

        win.Close();
    }

    private static void SaveControlPng(FrameworkElement element, string path)
    {
        int width = Math.Max(800, (int)Math.Ceiling(element.ActualWidth));
        int height = Math.Max(600, (int)Math.Ceiling(element.ActualHeight));
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }

    private static void DoEvents()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
            new DispatcherOperationCallback(_ => { frame.Continue = false; return null; }), null);
        Dispatcher.PushFrame(frame);
    }
}
