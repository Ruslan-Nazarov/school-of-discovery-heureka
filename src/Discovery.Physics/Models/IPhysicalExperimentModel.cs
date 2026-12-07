using System.Collections.Generic;
using Discovery.Domain.Models;
using Discovery.Domain.Random;

namespace Discovery.Physics.Models;

public interface IPhysicalExperimentModel
{
    string ExperimentCode { get; }
    string ModelId { get; }
    string ModelVersion { get; }
    IReadOnlyList<string> Assumptions { get; }

    void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world);

    PhysicalTruthRunResult Simulate(
        ExperimentSetupRequest request,
        IReadOnlyDictionary<string, double> pSi,
        WorldConfig world,
        Pcg32Rng envRng);

    VisualApparatusState ComputeVisualFrame(
        double simTimeSeconds,
        IReadOnlyDictionary<string, double> pSi,
        WorldConfig world);
}

internal static class ParamHelper
{
    public static double Get(IReadOnlyDictionary<string, double> p, string key, double fallback) =>
        p.TryGetValue(key, out double v) ? v : fallback;

    public static double GetGravity(IReadOnlyDictionary<string, double> p, WorldConfig world)
    {
        if (p.TryGetValue("gravity", out double gParam)) return gParam;
        if (world.HiddenParameters.TryGetValue("gravity", out double gHidden)) return gHidden;
        return 9.80665;
    }
}
