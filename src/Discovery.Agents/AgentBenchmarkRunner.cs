using System;
using System.Collections.Generic;
using System.Linq;
using Discovery.Content;
using Discovery.DiscoveryEngine.Evaluation;
using Discovery.DiscoveryEngine.Modeling;
using Discovery.Domain.Interfaces;
using Discovery.Domain.Models;
using Discovery.Domain.Random;
using Discovery.Domain.Units;
using Discovery.History;
using Discovery.Instruments;

namespace Discovery.Agents;

public sealed record SeedBenchmarkRow(
    ulong Seed,
    double HiddenGravity,
    double WinningExponent,
    double HeldOutMae,
    double RandomBaselineMae,
    int ObservationsUsed,
    double UsefulExperimentFraction,
    ClaimStrength Strength,
    bool CorrectSqrtWinner,
    bool FalseDiscovery);

public sealed record BenchmarkB01Summary(
    int SeedCount,
    double CorrectPredictionFraction,
    double FalseDiscoveryFraction,
    double MeanUsefulExperimentFraction,
    double MeanAgentHeldOutMae,
    double MeanRandomBaselineMae,
    IReadOnlyList<SeedBenchmarkRow> Rows);

/// <summary>
/// Executes Benchmark B01 across >=20 seeds comparing BlindScientistAgent vs RandomBaselineAgent (AI-10).
/// </summary>
public static class AgentBenchmarkRunner
{
    public static BenchmarkB01Summary RunBenchmarkB01(
        IPhysicalOracle oracle,
        int seedCount = 20)
    {
        var catalog = new ExperimentCatalog();
        var pendulumSpec = catalog.GetByCode("E01");
        var instCatalog = new InstrumentCatalog();
        var historyCatalog = new HistoricalCatalog();
        var firewall = new HistoryFirewall(historyCatalog);
        var rows = new List<SeedBenchmarkRow>(seedCount);

        for (int i = 0; i < seedCount; i++)
        {
            ulong seed = (ulong)(101 + i * 17);
            double hiddenG = 4.2 + (i % 7) * 1.45; // varied gravity 4.2..12.9 m/s^2

            var world = new WorldConfig
            {
                ScenarioId = pendulumSpec.Id,
                EraYear = 1600,
                StrictHistory = true,
                Seed = seed,
                ResourceScarcityEnabled = false,
                HiddenParameters = new Dictionary<string, double> { ["gravity"] = hiddenG }
            };

            // 1) Blind Scientist
            var rngA = new WorldRandomStreams(seed);
            var instEngineA = new InstrumentEngine(oracle, instCatalog, firewall);
            var evalA = new DiscoveryEvaluator();
            var gwA = new AgentToolGateway(instEngineA, evalA, instCatalog, world, rngA, firewall);
            var agent = new BlindScientistAgent($"blind_{i:D2}");
            var result = agent.RunAutonomousCycle(gwA, pendulumSpec, "clock_17c_reconstruction_01", 5, 3, checkConfoundingAndCalibrate: false);

            double winnerP = result.BestHypothesis?.ExponentOrOrder ?? double.NaN;
            double mae = result.HeldOutEvaluation?.HeldOutMae ?? double.NaN;
            bool correctWinner = Math.Abs(winnerP - 0.5) < 0.05 && (result.HeldOutEvaluation?.PassesAcceptance ?? false);
            bool falseDisc = result.FinalStrength is ClaimStrength.Supported or ClaimStrength.StrongInModel && Math.Abs(winnerP - 0.5) > 0.1;

            // 2) Random Baseline with same training observation budget
            double randMae = RunRandomBaseline(oracle, instCatalog, firewall, pendulumSpec, world, seed, result.TrainingObservations.Count, result.HeldOutObservations);

            int usefulObs = result.TrainingObservations.Select(o => o.Conditions["length"].Value).Distinct().Count();
            double usefulFrac = result.TrainingObservations.Count > 0 ? Math.Min(1.0, (double)usefulObs / 5.0) : 0.0;

            rows.Add(new SeedBenchmarkRow(
                seed, hiddenG, winnerP, mae, randMae,
                result.TrainingObservations.Count + result.HeldOutObservations.Count,
                usefulFrac, result.FinalStrength, correctWinner, falseDisc));
        }

        return new BenchmarkB01Summary(
            rows.Count,
            rows.Count(r => r.CorrectSqrtWinner) / (double)rows.Count,
            rows.Count(r => r.FalseDiscovery) / (double)rows.Count,
            rows.Average(r => r.UsefulExperimentFraction),
            rows.Average(r => r.HeldOutMae),
            rows.Average(r => r.RandomBaselineMae),
            rows);
    }

    private static double RunRandomBaseline(
        IPhysicalOracle oracle,
        InstrumentCatalog instCatalog,
        HistoryFirewall firewall,
        ExperimentScenarioSpec spec,
        WorldConfig world,
        ulong seed,
        int budgetCount,
        IReadOnlyList<ObservationRecord> targetHeldOut)
    {
        var rng = new WorldRandomStreams(seed + 9999UL);
        var inst = new InstrumentEngine(oracle, instCatalog, firewall);
        var randObs = new List<ObservationRecord>();
        for (int k = 0; k < Math.Max(3, budgetCount); k++)
        {
            double l = rng.Agent.NextUniform(0.2, 3.0);
            var req = new ExperimentSetupRequest(
                $"rand_{k}", spec.Id, spec.Code, spec.ScientificModelId,
                new Dictionary<string, Quantity>
                {
                    ["length"] = new(l, "m"),
                    ["mass"] = new(0.5, "kg"),
                    ["angle"] = new(5.0, "deg")
                },
                "clock_17c_reconstruction_01", 1, 1);
            randObs.AddRange(inst.ExecuteExperimentAndMeasure(req, world, rng));
        }

        var pts = randObs.Select(o => (o.Conditions["length"].ToSiValue(), o.Observed.ToSiValue(), 0.01, o.Id)).ToList();
        var fits = HypothesisCandidateGenerator.FitCandidates(pts, "length", "period", "random_baseline", EpistemicKind.AlgorithmicHypothesis, "rand_barrier");
        if (fits.Count == 0 || targetHeldOut.Count == 0) return double.NaN;

        // Random agent picks a random candidate index from top 3 rather than discriminating
        var picked = fits[Math.Min(fits.Count - 1, (int)(rng.Agent.NextUInt32() % 3))];
        return targetHeldOut.Average(h => Math.Abs(picked.PredictFn(h.Conditions["length"].ToSiValue()) - h.Observed.ToSiValue()));
    }
}
