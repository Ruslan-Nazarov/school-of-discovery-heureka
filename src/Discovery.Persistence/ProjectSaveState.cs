using System;
using System.Collections.Generic;
using Discovery.Agents;
using Discovery.Domain.Models;

namespace Discovery.Persistence;

public sealed class ProjectSaveState
{
    public string SchemaVersion { get; set; } = "1.0.0";
    public string ProjectId { get; set; } = Guid.NewGuid().ToString("D");
    public string ProjectName { get; set; } = "Исследование маятника";
    public string BranchName { get; set; } = "main";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public WorldConfig World { get; set; } = new();
    public List<ApparatusItemPlacement> Apparatus { get; set; } = [];
    public List<CalibrationRecord> Calibrations { get; set; } = [];
    public List<ObservationRecord> Observations { get; set; } = [];
    public List<HypothesisRecord> Hypotheses { get; set; } = [];
    public List<PredictionRecord> Predictions { get; set; } = [];
    public List<PredictionEvaluation> Evaluations { get; set; } = [];
    public List<DiscoveryPublication> Discoveries { get; set; } = [];
    public List<AgentEpistemicState> Agents { get; set; } = [];
    public List<PlayerDiaryEntry> DiaryEntries { get; set; } = [];
    public List<HintUsageEntry> HintHistory { get; set; } = [];
    public List<EventEnvelope> Events { get; set; } = [];
}

public sealed record ProjectSummaryInfo(
    string ProjectId,
    string ProjectName,
    string ScenarioId,
    int EraYear,
    string BranchName,
    DateTimeOffset UpdatedAt,
    int ObservationCount,
    int DiscoveryCount);

public sealed record UserSettingsData
{
    public string Language { get; set; } = "ru";
    public string Theme { get; set; } = "dark";
    public string GraphicsPreset { get; set; } = "Medium";
    public double UiScale { get; set; } = 1.0;
    public bool SoundEnabled { get; set; } = true;
    public double MasterVolume { get; set; } = 0.7;
    public bool SonificationEnabled { get; set; } = false;
    public bool ReducedMotion { get; set; } = false;
    public bool TelemetryEnabled { get; set; } = false; // strictly off by default
    public bool CloudLlmOptIn { get; set; } = false;    // strictly off by default
    public string LlmEndpointUrl { get; set; } = "";
    public string LlmModelName { get; set; } = "";
}
