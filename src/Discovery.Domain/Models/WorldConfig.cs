using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Discovery.Domain.Models;

/// <summary>
/// Canonical world configuration. HiddenParameters belong strictly to the PhysicalTruthEngine
/// and must never be serialized into agent epistemic memory or prompts.
/// </summary>
public sealed class WorldConfig
{
    public string WorldId { get; set; } = $"world_{Guid.NewGuid():N}"[..16];
    public string ProjectId { get; set; } = Guid.NewGuid().ToString("D");
    public string ProjectName { get; set; } = "Новая экспедиция";
    public string ScenarioId { get; set; } = "E01_pendulum_1600";
    public int EraYear { get; set; } = 1600;
    public bool StrictHistory { get; set; } = true;
    public bool CounterfactualBranch { get; set; } = false;
    public bool AllowModernMetrology { get; set; } = false;
    public DifficultyLayer Difficulty { get; set; } = DifficultyLayer.Investigation;
    public GameMode Mode { get; set; } = GameMode.Researcher;
    public AutonomyMode Autonomy { get; set; } = AutonomyMode.AutonomousLimited;
    public ulong Seed { get; set; } = 101;
    public string PhysicsModelVersion { get; set; } = "1.0.0";
    public string PrngAlgorithm { get; set; } = "pcg32-v1";
    public bool ResourceScarcityEnabled { get; set; } = true;
    public ResourceBudget Budget { get; set; } = new();

    /// <summary>
    /// Authoritative physical constants (e.g. gravity = 9.80665, hidden_damping = 0.01).
    /// Hidden from BlindScientistAgent and LLM tools.
    /// </summary>
    public Dictionary<string, double> HiddenParameters { get; set; } = new(StringComparer.Ordinal)
    {
        ["gravity"] = 9.80665
    };

    /// <summary>
    /// User/Director overrides or scenario-exposed conditions.
    /// </summary>
    public Dictionary<string, double> EnvironmentParameters { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Director-level locks or unlocks of historical instruments.
    /// </summary>
    public HashSet<string> LockedInstrumentIds { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> UnlockedCounterfactualInstrumentIds { get; set; } = new(StringComparer.Ordinal);
}

public sealed class ResourceBudget
{
    public double LabHoursRemaining { get; set; } = 40.0;
    public double LabHoursMax { get; set; } = 40.0;
    public double FundsRemaining { get; set; } = 250.0;
    public double FundsMax { get; set; } = 250.0;
    public double Reputation { get; set; } = 50.0;
    public double ResearcherAttention { get; set; } = 100.0;
    public int MaxAutonomousExperiments { get; set; } = 25;
}
