using System;
using System.Collections.Generic;
using Discovery.Domain.Models;

namespace Discovery.Agents;

public sealed record AgentTemperament(
    string NameRu,
    double Patience,
    double RiskTolerance,
    double ExperimentFrequency,
    double PrecisionPreference);

public sealed record AgentDecisionStep(
    int StepIndex,
    DateTimeOffset Timestamp,
    AgentLifecycleState State,
    string ActionKind,
    string ReasonRu,
    IReadOnlyList<string> EvidenceIds);

public sealed class AgentEpistemicState
{
    public string AgentId { get; init; } = "blind_student_01";
    public string DisplayNameRu { get; set; } = "Алго-исследователь «Кеплер-1»";
    public AutonomyMode Mode { get; set; } = AutonomyMode.AutonomousLimited;
    public int EraYear { get; set; } = 1600;
    public AgentTemperament Temperament { get; init; } = new("Методичный", 0.8, 0.3, 0.7, 0.9);
    public AgentLifecycleState LifecycleState { get; set; } = AgentLifecycleState.Idle;
    public string StatusReasonRu { get; set; } = "Готов к исследованию.";

    public List<ObservationRecord> KnownObservations { get; } = [];
    public List<HypothesisRecord> Hypotheses { get; } = [];
    public List<PredictionRecord> Predictions { get; } = [];
    public List<string> ToolHistory { get; } = [];
    public List<string> ExperimentsRequested { get; } = [];
    public List<AgentDecisionStep> DecisionTrace { get; } = [];
    public List<string> Warnings { get; } = [];
    public string MemorySummaryVersion { get; } = "1.0.0";
}
