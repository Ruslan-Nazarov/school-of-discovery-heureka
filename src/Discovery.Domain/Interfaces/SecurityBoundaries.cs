using System.Collections.Generic;
using Discovery.Domain.Models;
using Discovery.Domain.Random;

namespace Discovery.Domain.Interfaces;

/// <summary>
/// Internal physics oracle boundary. Only accessible to the laboratory simulator and InstrumentEngine.
/// Research agents MUST NOT hold a reference to IPhysicalOracle.
/// </summary>
public interface IPhysicalOracle
{
    PhysicalTruthRunResult ExecuteTruthSimulation(
        ExperimentSetupRequest request,
        WorldConfig world,
        Pcg32Rng environmentRng);

    VisualApparatusState ComputeVisualFrame(
        string experimentCode,
        double simTimeSeconds,
        IReadOnlyDictionary<string, double> parametersSi,
        WorldConfig world);

    void ValidateDomain(
        string experimentCode,
        IReadOnlyDictionary<string, double> parametersSi);
}

/// <summary>
/// Measurement boundary exposed to both the user and autonomous research agents.
/// Agents only observe measured quantities with instrument noise, bias, and quantization.
/// </summary>
public interface IMeasurementService
{
    IReadOnlyList<ObservationRecord> ExecuteExperimentAndMeasure(
        ExperimentSetupRequest request,
        WorldConfig world,
        WorldRandomStreams rngStreams);

    CalibrationRecord CalibrateInstrument(
        string instrumentId,
        double referenceTrueValueSi,
        WorldConfig world,
        WorldRandomStreams rngStreams);

    IReadOnlyList<string> GetPermittedInstrumentIds(string scenarioId, WorldConfig world);
}

public interface IModelEvaluation
{
    PredictionRecord CommitPrediction(
        string hypothesisId,
        string testPlanId,
        string authorId,
        IReadOnlyList<PredictionPoint> points,
        string currentRunBarrierId);

    PredictionEvaluation EvaluatePrediction(
        PredictionRecord prediction,
        IReadOnlyList<ObservationRecord> heldOutObservations,
        double acceptanceThresholdZ = 3.0);
}

public sealed record HistoricalAvailabilityDecision(
    bool Allowed,
    bool RequiresCounterfactualFlag,
    bool InventedByDate,
    bool PublishedByDate,
    bool AvailableToAgent,
    string ExplanationRu,
    IReadOnlyList<string> EvidenceCardIds);

public interface IHistoricalAvailability
{
    HistoricalAvailabilityDecision CheckInstrumentAvailability(
        string instrumentId,
        int eraYear,
        bool strictHistory,
        bool counterfactualAllowed,
        WorldConfig? world = null);
}
