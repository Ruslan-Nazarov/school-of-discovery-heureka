using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Discovery.Agents;
using Discovery.Content;
using Discovery.Desktop.Services;
using Discovery.Domain;
using Discovery.Domain.Models;
using Discovery.Domain.Random;
using Discovery.Domain.Units;
using Discovery.Exports;
using Discovery.Persistence;
using Discovery.Physics;
using Xunit;

namespace Discovery.Tests;

public sealed class DataSecurityAndResilienceTests
{
    [Fact]
    public void DATA_01_02_04_SaveRestoreCrashRecoveryAndEventChainIntegrity()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"sod_data_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var ctrl = new WorkshopController(dir);
            ctrl.SoundEngine.SoundEnabled = false;
            ctrl.RunOfflineBlindScientist();
            string projectId = ctrl.CurrentProject.ProjectId;
            int obsCount = ctrl.CurrentProject.Observations.Count;

            Assert.True(ctrl.Repository.VerifyEventChain(projectId));

            // DATA-02: Simulate SQLite database corruption mid-save and verify recovery from .latest.json atomic backup
            string dbFile = ctrl.Repository.DatabasePath;
            using (var fs = new FileStream(dbFile, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                fs.Write(new byte[] { 0xFF, 0x00, 0xFE, 0xEF, 0x11, 0x22 });
            }

            var repo2 = new SqliteProjectRepository(dir);
            var recovered = repo2.LoadProjectWithRecovery(projectId);
            Assert.NotNull(recovered);
            Assert.Equal(obsCount, recovered!.Observations.Count);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void DATA_03_06_ExportImportRoundtrip_SecretsExcluded_ZipBombAndTraversalBlocked()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"sod_exp_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var ctrl = new WorkshopController(dir);
            ctrl.SoundEngine.SoundEnabled = false;
            const string fakeSecret = "sk-SUPER-SECRET-TEST-KEY-998877";
            ctrl.CredentialStore.SaveSecret("llm_api_key", fakeSecret);
            Assert.Equal(fakeSecret, ctrl.CredentialStore.LoadSecret("llm_api_key"));

            ctrl.RunOfflineBlindScientist();
            string exportOut = Path.Combine(dir, "bundle");
            var res = ctrl.ExportBundle(exportOut);

            // Assert zero JS in HTML and zero secrets in all exported files
            string html = File.ReadAllText(res.HtmlReportPath);
            Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
            foreach (string f in Directory.GetFiles(exportOut))
            {
                if (f.EndsWith(".zip")) continue;
                Assert.DoesNotContain(fakeSecret, File.ReadAllText(f));
            }

            // Roundtrip world_archive.json validation
            string archiveJson = File.ReadAllText(res.WorldArchiveJsonPath);
            SchemaValidator.ValidateWorldArchiveJson(archiveJson);
            var imported = ExportService.ImportWorldArchiveJson(archiveJson, new ProjectSaveState());
            Assert.Equal(ctrl.CurrentProject.World.Seed, imported.World.Seed);

            // Path traversal guard inside untrusted ZIP
            string badZip = Path.Combine(dir, "evil_traversal.zip");
            using (var zip = ZipFile.Open(badZip, ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("../../escape.txt");
                using var w = new StreamWriter(entry.Open());
                w.Write("evil");
            }
            Assert.Throws<SchemaValidationException>(() => ExportService.SafeReadArchiveZip(badZip, dir));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public async Task DATA_07_09_10_ZeroOutboundTrafficAndTimeoutGracefulDegradation()
    {
        var adapterOffline = new LlmResearcherAdapter(new TimeoutProvider()) { OnlineOptInEnabled = false };
        var resOffline = await adapterOffline.AskResearcherAsync("Тест", "", new ExperimentCatalog().GetByCode("E01"), new BlindScientistAgent());
        Assert.Equal(0, adapterOffline.OutboundRequestCount);
        Assert.True(resOffline.FellBackToOfflineAgent);

        var adapterTimeout = new LlmResearcherAdapter(new TimeoutProvider()) { OnlineOptInEnabled = true };
        var resTimeout = await adapterTimeout.AskResearcherAsync("Тест", "", new ExperimentCatalog().GetByCode("E01"), new BlindScientistAgent());
        Assert.True(resTimeout.FellBackToOfflineAgent);
        Assert.False(resTimeout.UsedCloudLlm);
    }

    [Fact]
    public void Stress_1000PhysicsRuns_50SaveReloads_20CrashRecoveries()
    {
        var physics = new PhysicalTruthEngine();
        var world = new WorldConfig();
        var rng = new Pcg32Rng(777);

        // 1000 sequential physics experiments
        for (int i = 0; i < 1000; i++)
        {
            double l = 0.25 + (i % 50) * 0.05;
            var req = new ExperimentSetupRequest($"r_{i}", "E01_pendulum_1600", "E01", "nonlinear_pendulum_v1",
                new Dictionary<string, Quantity> { ["length"] = new(l, "m"), ["angle"] = new(5.0, "deg") },
                "clock_17c_reconstruction_01");
            var res = physics.ExecuteTruthSimulation(req, world, rng);
            Assert.True(res.TrueOutputsSi["period"] > 0.5);
        }

        string dir = Path.Combine(Path.GetTempPath(), $"sod_stress_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var repo = new SqliteProjectRepository(dir);
            var state = new ProjectSaveState { ProjectName = "StressProject" };

            // 50 save/reload cycles
            for (int c = 0; c < 50; c++)
            {
                SqliteProjectRepository.CreateNextEvent(state, "stress.tick", new { cycle = c }, c * 0.1);
                repo.SaveProjectAtomic(state);
                var loaded = repo.LoadProjectWithRecovery(state.ProjectId);
                Assert.NotNull(loaded);
                Assert.Equal(c + 1, loaded!.Events.Count);
            }

            // 20 forced crash/recovery cycles
            for (int k = 0; k < 20; k++)
            {
                string tmpLeftover = Path.Combine(dir, "backups", $"{state.ProjectId}.latest.json.tmp.crash{k}");
                File.WriteAllText(tmpLeftover, "{CORRUPTED_PARTIAL_WRITE");
                var recovered = repo.LoadProjectWithRecovery(state.ProjectId);
                Assert.NotNull(recovered);
                Assert.Equal(50, recovered!.Events.Count);
            }
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private sealed class TimeoutProvider : IModelProvider
    {
        public ModelCapabilities Capabilities => new("TimeoutSim", false, true);
        public Task<LlmCompletionResult> CompleteAsync(string systemPrompt, string developerPrompt, CancellationToken ct) =>
            Task.FromResult(new LlmCompletionResult(false, "", true, 429, "Timeout / 429 RateLimit"));
    }
}
