namespace Discovery.Domain.Models;

public enum GameMode
{
    Researcher,
    Student,
    Director,
    AiObserver,
    DisputeCurator
}

public enum DifficultyLayer
{
    Curiosity,
    Practice,
    Investigation,
    Professional
}

public enum AutonomyMode
{
    Collaborative,
    AutonomousLimited,
    Dispute,
    Reconstructor
}

public enum ClaimStrength
{
    Unknown,
    Tentative,
    Supported,
    StrongInModel,
    Inconclusive
}

public enum EpistemicKind
{
    HistoricalFact,
    SimulatedMeasurement,
    ModelPrediction,
    AlgorithmicHypothesis,
    LlmOpinion,
    UserHypothesis,
    DiscoveryClaim
}

public enum HistoricalConfidence
{
    Confirmed,
    DisputedDateOrAttribution,
    PlausibleReconstruction,
    ArtisticFiction,
    CounterfactualHistory
}

public enum EvidenceLevel
{
    Primary,
    Academic,
    Museum,
    Secondary,
    Reconstruction
}

public enum BiasModelKind
{
    None,
    Additive,
    Multiplicative,
    Drift
}

public enum AgentLifecycleState
{
    Idle,
    Observe,
    Hypothesize,
    Plan,
    AwaitApproval,
    Measure,
    Evaluate,
    Revise,
    Publish,
    Blocked,
    BudgetExceeded,
    ToolError,
    InsufficientEvidence
}

public enum InstrumentStatus
{
    Disconnected,
    Ready,
    Measuring,
    OutOfRange,
    CalibrationError,
    Broken
}

public enum DiscoveryAuthorship
{
    User,
    AlgorithmicAgent,
    LlmAssisted,
    Joint
}

public enum HintLevel
{
    None = 0,
    GuidingQuestion = 1,
    SuggestVariable = 2,
    SuggestDiscriminatingExperiment = 3,
    RevealCalculation = 4
}
