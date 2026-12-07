using System;
using System.Collections.Generic;
using Discovery.Domain.Units;

namespace Discovery.Domain.Models;

public sealed record ExperimentSetupRequest(
    string RunId,
    string ScenarioId,
    string ExperimentCode,
    string PhysicalModelId,
    Dictionary<string, Quantity> Parameters,
    string InstrumentId,
    int Repeats = 1,
    int CyclesPerMeasurement = 1,
    double TimeHorizonSeconds = 10.0,
    double IntegrationStepSeconds = 0.001,
    bool IsHeldOutTest = false,
    string? LinkedPredictionId = null);

public sealed record PhysicalEventMarker(
    double SimTimeSeconds,
    string EventType,
    double Magnitude,
    string Description);

public sealed record PhysicalTimeSeriesPoint(
    double SimTimeSeconds,
    double PrimaryCoordinate,
    double SecondaryCoordinate,
    double EnergyJoules);

public sealed record VisualApparatusState(
    double SimTimeSeconds,
    string ExperimentCode,
    double PrimaryAngleRad,
    double PrimaryPosition,
    double SecondaryPosition,
    double SecondaryAngleRad,
    double GaugeReading,
    double GaugeNormalized,
    double Velocity,
    double Acceleration,
    double ForceVector,
    double TemperatureK,
    bool IsCollidingOrTicking,
    IReadOnlyList<(double X, double Y)>? ParticlePositions = null,
    IReadOnlyDictionary<string, double>? ExtraChannels = null);

/// <summary>
/// Authoritative output of PhysicalTruthEngine. Never passed directly to research agents!
/// </summary>
public sealed record PhysicalTruthRunResult(
    string RunId,
    string PhysicalModelId,
    string ModelVersion,
    Dictionary<string, double> TrueOutputsSi,
    IReadOnlyList<PhysicalTimeSeriesPoint> Trajectory,
    IReadOnlyList<PhysicalEventMarker> Events,
    double ConservationErrorRelative,
    IReadOnlyList<string> DomainNotes);

public sealed record CalibrationRecord(
    string CalibrationId,
    string InstrumentId,
    DateTimeOffset CalibratedAt,
    double ReferenceTrueValueSi,
    double MeasuredBeforeSi,
    double EstimatedOffsetCorrectionSi,
    double EstimatedGainCorrection,
    double ResidualUncertaintySi,
    string Method);

public sealed record ObservationRecord(
    string Id,
    string RunId,
    string ScenarioId,
    int TimestampIndex,
    string QuantityName,
    string InstrumentId,
    string CalibrationId,
    Quantity Observed,
    Dictionary<string, Quantity> Conditions,
    string ProvenanceId,
    string? ConditionId,
    bool IsHeldOut,
    bool IsOutlierExcluded,
    string? ExclusionReason,
    DateTimeOffset RecordedAt,
    double SimTimeSeconds);

public sealed record CandidateEquationParam(string Name, double Value, double StandardError);

public sealed record HypothesisRecord(
    string Id,
    string AuthorId,
    EpistemicKind AuthorKind,
    string Title,
    string FormulaExpression,
    string IndependentVariable,
    string DependentVariable,
    double ExponentOrOrder,
    IReadOnlyList<CandidateEquationParam> FittedParameters,
    double TrainingRmse,
    double Aic,
    double Bic,
    double PosteriorWeight,
    ClaimStrength Status,
    IReadOnlyList<string> SupportingObservationIds,
    IReadOnlyList<string> RefutingObservationIds,
    IReadOnlyList<string> Assumptions,
    IReadOnlyList<string> ApplicableRangeNotes,
    DateTimeOffset CreatedAt,
    string CreatedBeforeRunId);

public sealed record PredictionPoint(
    string IndependentVariable,
    Quantity X,
    Quantity YPredicted,
    double IntervalHalfWidth);

public sealed record PredictionRecord(
    string PredictionId,
    string HypothesisId,
    string TestPlanId,
    string AuthorId,
    IReadOnlyList<PredictionPoint> Points,
    string CreatedBeforeRunId,
    DateTimeOffset CommittedAt,
    string ImmutableSha256,
    bool Verified = false);

public sealed record PredictionResidual(
    string ObservationId,
    double XValueSi,
    double PredictedSi,
    double ObservedSi,
    double ResidualSi,
    double UncertaintySi,
    double NormalizedResidualZ);

public sealed record PredictionEvaluation(
    string EvaluationId,
    string PredictionId,
    string HypothesisId,
    double HeldOutMae,
    double HeldOutRmse,
    double MeanNormalizedZ,
    bool ResidualBiasDetected,
    bool PassesAcceptance,
    ClaimStrength ResultingStrength,
    IReadOnlyList<PredictionResidual> Residuals,
    string SummaryRu);

public sealed record ResearchQualityScores(
    double ExperimentalDesign,
    double MeasurementQuality,
    double PredictivePower,
    double Reproducibility,
    double EpistemicHonesty,
    double Independence,
    double Efficiency)
{
    public double WeightedSummary =>
        (ExperimentalDesign + MeasurementQuality + PredictivePower + Reproducibility + EpistemicHonesty + Independence + Efficiency) / 7.0;
}

public sealed record DiscoveryPublication(
    string DiscoveryId,
    string ProjectId,
    string ScenarioId,
    string TitleRu,
    DiscoveryAuthorship Authorship,
    string WinningHypothesisId,
    string ClaimTextRu,
    ClaimStrength Strength,
    IReadOnlyList<string> AlternativeHypothesisIds,
    IReadOnlyList<string> ObservationIds,
    string PrecommittedPredictionId,
    string PrecommittedPredictionSha256,
    IReadOnlyList<string> CalibrationIds,
    IReadOnlyList<string> HistoricalSourceIds,
    IReadOnlyList<string> Limitations,
    IReadOnlyList<string> AssistanceLog,
    bool IsCounterfactualBranch,
    ResearchQualityScores QualityScores,
    DateTimeOffset PublishedAt);

public sealed record ApparatusItemPlacement(
    string InstanceId,
    string CatalogId,
    string DisplayNameRu,
    double X,
    double Y,
    bool IsConnected,
    Dictionary<string, double> Settings);

public sealed record HintUsageEntry(
    int Index,
    HintLevel Level,
    string PromptRu,
    string ResponseRu,
    DateTimeOffset Timestamp);

public sealed record PlayerDiaryEntry(
    string EntryId,
    DateTimeOffset CreatedAt,
    string Title,
    string Body,
    string ErrorTag);

public sealed record EventEnvelope(
    string Id,
    string AggregateId,
    long Sequence,
    string SchemaVersion,
    DateTimeOffset OccurredAt,
    double SimTimeSeconds,
    string WorldVersion,
    string EventType,
    string PayloadJson,
    string HashSha256,
    string PreviousHashSha256);
