using System;
using System.Collections.Generic;
using Discovery.Domain;
using Discovery.Domain.Interfaces;
using Discovery.Domain.Models;
using Discovery.Domain.Random;
using Discovery.Physics.Models;
using Discovery.Physics.Models.Experiments;

namespace Discovery.Physics;

/// <summary>
/// Authoritative, FPS-independent, UI-independent physical truth engine implementing IPhysicalOracle.
/// Contains all 24 validated scientific experiment models (E01..E24).
/// </summary>
public sealed class PhysicalTruthEngine : IPhysicalOracle
{
    private readonly Dictionary<string, IPhysicalExperimentModel> _modelsByCode;

    public PhysicalTruthEngine()
    {
        IPhysicalExperimentModel[] models =
        [
            new NonlinearPendulumModel(),
            new InclinedPlaneModel(),
            new FreeFallModel(),
            new LeverMomentsModel(),
            new FrictionModel(),
            new HydrostaticPressureModel(),
            new CommunicatingVesselsModel(),
            new BuoyancyArchimedesModel(),
            new GasCompressionModel(),
            new PendulumClockEscapementModel(),
            new TriboelectricChargingModel(),
            new ElectrostaticCoulombModel(),
            new ThinLensOpticsModel(),
            new ReflectionRefractionModel(),
            new HookesLawSpringModel(),
            new SpringOscillatorModel(),
            new ElectricCircuitModel(),
            new CalorimetryModel(),
            new JouleHeatEquivalentModel(),
            new BrownianMotion2DModel(),
            new NewtonsCoolingModel(),
            new PhotometryInverseSquareModel(),
            new SyntheticDiscriminationModel(),
            new BlindCalibrationProcessModel()
        ];

        _modelsByCode = new Dictionary<string, IPhysicalExperimentModel>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in models)
        {
            _modelsByCode[m.ExperimentCode] = m;
        }
    }

    public IReadOnlyCollection<IPhysicalExperimentModel> Models => _modelsByCode.Values;

    public IPhysicalExperimentModel GetModel(string experimentCode)
    {
        if (!_modelsByCode.TryGetValue(experimentCode, out var model))
        {
            throw new ModelOutOfDomainException($"Неизвестный код научной модели эксперимента: '{experimentCode}'.");
        }
        return model;
    }

    public PhysicalTruthRunResult ExecuteTruthSimulation(
        ExperimentSetupRequest request,
        WorldConfig world,
        Pcg32Rng environmentRng)
    {
        var model = GetModel(request.ExperimentCode);
        var pSi = NormalizeParametersToSi(request);
        return model.Simulate(request, pSi, world, environmentRng);
    }

    public VisualApparatusState ComputeVisualFrame(
        string experimentCode,
        double simTimeSeconds,
        IReadOnlyDictionary<string, double> parametersSi,
        WorldConfig world)
    {
        var model = GetModel(experimentCode);
        return model.ComputeVisualFrame(simTimeSeconds, parametersSi, world);
    }

    public void ValidateDomain(string experimentCode, IReadOnlyDictionary<string, double> parametersSi)
    {
        var model = GetModel(experimentCode);
        model.ValidateDomain(parametersSi, new WorldConfig());
    }

    private static Dictionary<string, double> NormalizeParametersToSi(ExperimentSetupRequest request)
    {
        var pSi = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, qty) in request.Parameters)
        {
            pSi[key] = qty.ToSiValue();
        }
        return pSi;
    }
}
