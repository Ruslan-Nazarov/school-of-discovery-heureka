using System;
using System.Collections.Generic;
using System.Linq;
using Discovery.Agents;
using Discovery.Content;
using Discovery.Desktop.Audio;
using Discovery.DiscoveryEngine.Evaluation;
using Discovery.DiscoveryEngine.Modeling;
using Discovery.DiscoveryEngine.Statistics;
using Discovery.Domain.Models;
using Discovery.Domain.Random;
using Discovery.Domain.Units;
using Discovery.Exports;
using Discovery.History;
using Discovery.Instruments;
using Discovery.Persistence;
using Discovery.Physics;

namespace Discovery.Desktop.Services;

/// <summary>
/// Central application controller mediating UI commands, undo/redo setup history,
/// simulation time ticks, offline/LLM research cycles, persistence, and exports.
/// </summary>
public sealed class WorkshopController
{
    public PhysicalTruthEngine PhysicsEngine { get; } = new();
    public InstrumentCatalog InstrumentCatalog { get; } = new();
    public HistoricalCatalog HistoricalCatalog { get; } = new();
    public ExperimentCatalog ExperimentCatalog { get; } = new();
    public HistoryFirewall HistoryFirewall { get; }
    public TimelineBranchTracker Timeline { get; } = new();
    public SqliteProjectRepository Repository { get; }
    public CredentialStore CredentialStore { get; }
    public ProceduralSoundEngine SoundEngine { get; } = new();
    public LlmResearcherAdapter LlmAdapter { get; } = new();

    public InstrumentEngine InstrumentEngine { get; private set; }
    public DiscoveryEvaluator Evaluator { get; private set; }
    public WorldRandomStreams RngStreams { get; private set; }
    public ProjectSaveState CurrentProject { get; private set; }
    public ExperimentScenarioSpec CurrentScenario { get; private set; }
    public UserSettingsData Settings { get; set; }

    public Dictionary<string, Quantity> CurrentParameters { get; } = new(StringComparer.Ordinal);
    public string SelectedInstrumentId { get; set; } = "clock_17c_reconstruction_01";
    public int SelectedRepeats { get; set; } = 3;
    public int SelectedCycles { get; set; } = 3;
    public bool UseHistoricalDisplayUnits { get; set; } = false;
    public List<CandidateModelFit> CurrentFits { get; } = [];
    public PredictionEvaluation? LastEvaluation { get; set; }
    public BlindScientistAgent ActiveAgent { get; private set; }
    public DebateOutcome? LastDebate { get; set; }
    public string LastStatusMessage { get; set; } = "Мастерская готова к работе.";
    public string LastAgentRationale { get; set; } = "Сделайте серию измерений или запустите автономного ИИ-учёного.";

    private readonly Stack<Dictionary<string, Quantity>> _undoStack = new();
    private readonly Stack<Dictionary<string, Quantity>> _redoStack = new();

    public double SimTimeSeconds { get; set; } = 0.0;
    public bool IsPlaying { get; set; } = true;
    public double PlaybackSpeed { get; set; } = 1.0;

    public WorkshopController(string? workspaceDir = null)
    {
        HistoryFirewall = new HistoryFirewall(HistoricalCatalog);
        Repository = new SqliteProjectRepository(workspaceDir);
        CredentialStore = new CredentialStore(workspaceDir is null ? null : System.IO.Path.Combine(workspaceDir, "vault"));
        Settings = Repository.LoadUserSettings();
        LlmAdapter.OnlineOptInEnabled = Settings.CloudLlmOptIn;
        SoundEngine.SoundEnabled = Settings.SoundEnabled;
        SoundEngine.Volume = Settings.MasterVolume;
        SoundEngine.SonificationEnabled = Settings.SonificationEnabled;

        InstrumentEngine = new InstrumentEngine(PhysicsEngine, InstrumentCatalog, HistoryFirewall);
        Evaluator = new DiscoveryEvaluator();
        RngStreams = new WorldRandomStreams(101);
        ActiveAgent = new BlindScientistAgent();
        CurrentScenario = ExperimentCatalog.GetByCode("E01");
        CurrentProject = new ProjectSaveState();

        StartNewExpedition("E01", 1600, strictHistory: true, counterfactual: false, seed: 101,
            DifficultyLayer.Investigation, GameMode.Researcher, AutonomyMode.AutonomousLimited, 9.80665, true);
    }

    public void StartNewExpedition(
        string experimentCode,
        int eraYear,
        bool strictHistory,
        bool counterfactual,
        ulong seed,
        DifficultyLayer difficulty,
        GameMode mode,
        AutonomyMode autonomy,
        double directorGravity = 9.80665,
        bool resourceScarcity = true,
        string? customProjectName = null)
    {
        CurrentScenario = ExperimentCatalog.GetByCode(experimentCode);
        RngStreams = new WorldRandomStreams(seed);
        Evaluator = new DiscoveryEvaluator();
        InstrumentEngine = new InstrumentEngine(PhysicsEngine, InstrumentCatalog, HistoryFirewall);
        ActiveAgent = new BlindScientistAgent(displayNameRu: "Слепой алго-учёный");

        var world = new WorldConfig
        {
            ProjectName = customProjectName ?? $"{CurrentScenario.Code}: {CurrentScenario.TitleRu} ({eraYear})",
            ScenarioId = CurrentScenario.Id,
            EraYear = eraYear,
            StrictHistory = strictHistory,
            CounterfactualBranch = counterfactual,
            Difficulty = difficulty,
            Mode = mode,
            Autonomy = autonomy,
            Seed = seed,
            ResourceScarcityEnabled = resourceScarcity,
            HiddenParameters = new Dictionary<string, double>(StringComparer.Ordinal)
            {
                ["gravity"] = directorGravity,
                ["e23_a"] = 12.0,
                ["e23_b"] = 3.5,
                ["e23_regime"] = 0.0
            }
        };

        CurrentProject = new ProjectSaveState
        {
            ProjectId = world.ProjectId,
            ProjectName = world.ProjectName,
            World = world,
            Agents = [ActiveAgent.State]
        };

        ResetParametersToScenarioDefaults();
        SelectDefaultPermittedInstrument();
        CurrentFits.Clear();
        LastEvaluation = null;
        LastDebate = null;
        SimTimeSeconds = 0.0;
        _undoStack.Clear();
        _redoStack.Clear();

        CurrentProject.Apparatus.Clear();
        double slotX = 36;
        foreach (string appId in CurrentScenario.ApparatusCatalogIds.Take(4))
        {
            CurrentProject.Apparatus.Add(new ApparatusItemPlacement(
                $"app_{CurrentProject.ProjectId[..Math.Min(8, CurrentProject.ProjectId.Length)]}_{CurrentProject.Apparatus.Count + 1}",
                appId,
                appId.Replace('_', ' '),
                slotX, 315, true, new Dictionary<string, double>()));
            slotX += 116;
        }

        Timeline.SeedVerifiedHistory(HistoricalCatalog, eraYear);
        SqliteProjectRepository.CreateNextEvent(CurrentProject, "expedition.created",
            new { CurrentScenario.Code, eraYear, seed, strictHistory, counterfactual });
        Repository.SaveProjectAtomic(CurrentProject);
        LastStatusMessage = $"Экспедиция '{CurrentProject.ProjectName}' создана (Seed {seed}).";
    }

    public void ResetParametersToScenarioDefaults()
    {
        CurrentParameters.Clear();
        foreach (var v in CurrentScenario.ControllableVariables)
            CurrentParameters[v.Name] = new Quantity(v.DefaultValue, v.Unit, 0.0, "ui_default");
    }

    public void SetParameterWithUndo(string name, double value, string unit)
    {
        _undoStack.Push(CurrentParameters.ToDictionary(kv => kv.Key, kv => kv.Value));
        _redoStack.Clear();
        CurrentParameters[name] = new Quantity(value, unit, 0.0, "user_input");
    }

    public bool Undo()
    {
        if (_undoStack.Count == 0) return false;
        _redoStack.Push(CurrentParameters.ToDictionary(kv => kv.Key, kv => kv.Value));
        var prev = _undoStack.Pop();
        CurrentParameters.Clear();
        foreach (var kv in prev) CurrentParameters[kv.Key] = kv.Value;
        LastStatusMessage = "Отменено последнее изменение параметров.";
        return true;
    }

    public bool Redo()
    {
        if (_redoStack.Count == 0) return false;
        _undoStack.Push(CurrentParameters.ToDictionary(kv => kv.Key, kv => kv.Value));
        var next = _redoStack.Pop();
        CurrentParameters.Clear();
        foreach (var kv in next) CurrentParameters[kv.Key] = kv.Value;
        LastStatusMessage = "Повторено изменение параметров.";
        return true;
    }

    public IReadOnlyList<InstrumentProfile> GetPermittedInstruments()
    {
        var ids = InstrumentEngine.GetPermittedInstrumentIds(CurrentScenario.Id, CurrentProject.World);
        return ids.Select(id => InstrumentCatalog.Get(id)).ToList();
    }

    private void SelectDefaultPermittedInstrument()
    {
        var permitted = GetPermittedInstruments();
        foreach (string rec in CurrentScenario.RecommendedInstruments)
        {
            if (permitted.Any(p => p.Id == rec)) { SelectedInstrumentId = rec; return; }
        }
        SelectedInstrumentId = permitted.FirstOrDefault(p => p.MeasuredQuantityName == CurrentScenario.DependentVar)?.Id
                               ?? permitted.FirstOrDefault()?.Id ?? "clock_17c_reconstruction_01";
    }

    public VisualApparatusState GetVisualState(bool heavyComparison = false)
    {
        var pSi = CurrentParameters.ToDictionary(kv => kv.Key, kv => kv.Value.ToSiValue());
        if (heavyComparison && pSi.ContainsKey("mass")) pSi["mass"] *= 5.0;
        return PhysicsEngine.ComputeVisualFrame(CurrentScenario.Code, SimTimeSeconds, pSi, CurrentProject.World);
    }

    public IReadOnlyList<ObservationRecord> MeasureOnce(bool isHeldOut = false)
    {
        string runId = $"run_{CurrentProject.Observations.Count + 1:D4}";
        var req = new ExperimentSetupRequest(
            runId,
            CurrentScenario.Id,
            CurrentScenario.Code,
            CurrentScenario.ScientificModelId,
            new Dictionary<string, Quantity>(CurrentParameters),
            SelectedInstrumentId,
            SelectedRepeats,
            SelectedCycles,
            IsHeldOutTest: isHeldOut);

        var obs = InstrumentEngine.ExecuteExperimentAndMeasure(req, CurrentProject.World, RngStreams);
        CurrentProject.Observations.AddRange(obs);
        Evaluator.RegisterObservedRun(runId);

        if (!isHeldOut) RefitHypothesesFromObservations();

        SqliteProjectRepository.CreateNextEvent(CurrentProject, "measurement.recorded",
            new { runId, count = obs.Count, SelectedInstrumentId, isHeldOut }, SimTimeSeconds);
        Repository.SaveProjectAtomic(CurrentProject);

        double mean = obs.Average(o => o.Observed.ToSiValue());
        string soundId = CurrentScenario.SoundEventId;
        SoundEngine.TriggerEvent(soundId, $"Измерение ({obs.Count} повт.): среднее = {mean:G5} {obs[0].Observed.Unit}", Math.Clamp(mean / 10.0, 0, 1));
        LastStatusMessage = $"Записано {obs.Count} наблюдений ({SelectedInstrumentId}): среднее {mean:G5} {obs[0].Observed.Unit}.";
        return obs;
    }

    public CalibrationRecord CalibrateSelectedInstrument()
    {
        var profile = InstrumentCatalog.Get(SelectedInstrumentId);
        double refVal = Math.Clamp(1.0, profile.MinRangeSi + 0.05, profile.MaxRangeSi * 0.5);
        var cal = InstrumentEngine.CalibrateInstrument(SelectedInstrumentId, refVal, CurrentProject.World, RngStreams);
        CurrentProject.Calibrations.Add(cal);
        SqliteProjectRepository.CreateNextEvent(CurrentProject, "instrument.calibrated",
            new { cal.CalibrationId, cal.InstrumentId, cal.EstimatedOffsetCorrectionSi }, SimTimeSeconds);
        Repository.SaveProjectAtomic(CurrentProject);
        SoundEngine.TriggerEvent("stopwatch_beep", $"Прибор {profile.NameRu} откалиброван (смещение {cal.EstimatedOffsetCorrectionSi:G4}).");
        LastStatusMessage = $"Калибровка завершена: смещение = {cal.EstimatedOffsetCorrectionSi:G4} {profile.SiUnit}.";
        return cal;
    }

    public void RefitHypothesesFromObservations()
    {
        var trainObs = CurrentProject.Observations.Where(o => !o.IsHeldOut && !o.IsOutlierExcluded && o.Conditions.ContainsKey(CurrentScenario.IndependentVar)).ToList();
        if (trainObs.Count < 2) return;

        var pts = trainObs.Select(o => (
            o.Conditions[CurrentScenario.IndependentVar].ToSiValue(),
            o.Observed.ToSiValue(),
            Math.Max(o.Observed.ToSiUncertainty(), 1e-6),
            o.Id)).ToList();

        var fits = HypothesisCandidateGenerator.FitCandidates(
            pts,
            CurrentScenario.IndependentVar,
            CurrentScenario.DependentVar,
            "workshop_fitter",
            EpistemicKind.AlgorithmicHypothesis,
            $"after_{trainObs.Count}",
            includeNegativeExponents: true,
            includeAffineAndSaturating: CurrentScenario.Code is "E11" or "E21" or "E23");

        CurrentFits.Clear();
        CurrentFits.AddRange(fits);
        CurrentProject.Hypotheses.Clear();
        CurrentProject.Hypotheses.AddRange(fits.Select(f => f.Record));
    }

    public PredictionRecord CommitCurrentPrediction()
    {
        if (CurrentFits.Count == 0)
            throw new InvalidOperationException("Сначала соберите >= 2 измерений для формирования гипотез.");

        var best = CurrentFits[0];
        var xSpec = CurrentScenario.ControllableVariables.First(v => v.Name == CurrentScenario.IndependentVar);
        double xMin = new Quantity(xSpec.Minimum, xSpec.Unit).ToSiValue();
        double xMax = new Quantity(xSpec.Maximum, xSpec.Unit).ToSiValue();
        double[] targets = [xMin + 0.23 * (xMax - xMin), xMin + 0.58 * (xMax - xMin), xMin + 0.87 * (xMax - xMin)];
        string xUnitSi = UnitConverter.GetCanonicalSiUnit(new Quantity(xSpec.DefaultValue, xSpec.Unit).Dimension);
        string yUnitSi = CurrentProject.Observations[0].Observed.Unit;

        var predPts = targets.Select(tx => new PredictionPoint(
            xSpec.Name,
            new Quantity(tx, xUnitSi),
            new Quantity(best.PredictFn(tx), yUnitSi, best.Rmse),
            Math.Max(best.Rmse * 2.5, 0.02))).ToList();

        string barrier = $"heldout_manual_{CurrentProject.Predictions.Count + 1}";
        var rec = Evaluator.CommitPrediction(best.Record.Id, barrier, "user_and_fitter", predPts, barrier);
        CurrentProject.Predictions.Add(rec);
        SqliteProjectRepository.CreateNextEvent(CurrentProject, "prediction.committed", new { rec.PredictionId, rec.ImmutableSha256 }, SimTimeSeconds);
        Repository.SaveProjectAtomic(CurrentProject);
        LastStatusMessage = $"Прогноз зафиксирован ДО контрольного опыта (SHA-256: {rec.ImmutableSha256[..12]}...).";
        return rec;
    }

    public PredictionEvaluation RunHeldOutVerification()
    {
        var pred = CurrentProject.Predictions.LastOrDefault() ?? CommitCurrentPrediction();
        var xSpec = CurrentScenario.ControllableVariables.First(v => v.Name == CurrentScenario.IndependentVar);
        var heldObs = new List<ObservationRecord>();

        var savedParams = CurrentParameters.ToDictionary(kv => kv.Key, kv => kv.Value);
        foreach (var pt in pred.Points)
        {
            double valInSpecUnit = UnitConverter.Convert(pt.X.ToSiValue(), pt.X.Unit, xSpec.Unit);
            CurrentParameters[xSpec.Name] = new Quantity(valInSpecUnit, xSpec.Unit);
            heldObs.AddRange(MeasureOnce(isHeldOut: true));
        }
        CurrentParameters.Clear();
        foreach (var kv in savedParams) CurrentParameters[kv.Key] = kv.Value;

        var eval = Evaluator.EvaluatePrediction(pred, heldObs);
        LastEvaluation = eval;
        CurrentProject.Evaluations.Add(eval);
        if (CurrentFits.Count > 0)
        {
            CurrentProject.Hypotheses[0] = CurrentProject.Hypotheses[0] with { Status = eval.ResultingStrength };
        }
        LastStatusMessage = eval.SummaryRu;
        return eval;
    }

    public DiscoveryPublication PublishDiscovery()
    {
        if (CurrentProject.Hypotheses.Count == 0 || CurrentProject.Predictions.Count == 0 || LastEvaluation is null)
            throw new InvalidOperationException("Для публикации необходимы: гипотезы, предварительно зафиксированный прогноз и проверка на отложенных данных.");

        var win = CurrentProject.Hypotheses[0];
        var pred = CurrentProject.Predictions[^1];
        var scores = DiscoveryEvaluator.ComputeQualityScores(
            CurrentProject.Observations,
            CurrentProject.Hypotheses,
            LastEvaluation,
            CurrentProject.HintHistory,
            CurrentProject.Calibrations.Count > 0);

        var pub = new DiscoveryPublication(
            $"disc_{CurrentProject.Discoveries.Count + 1:D3}",
            CurrentProject.ProjectId,
            CurrentScenario.Id,
            $"Открытие ({CurrentScenario.Code}): {win.FormulaExpression}",
            DiscoveryAuthorship.AlgorithmicAgent,
            win.Id,
            $"{win.Title}: {win.FormulaExpression}. {LastEvaluation.SummaryRu}",
            LastEvaluation.ResultingStrength,
            CurrentProject.Hypotheses.Skip(1).Select(h => h.Id).ToList(),
            CurrentProject.Observations.Select(o => o.Id).ToList(),
            pred.PredictionId,
            pred.ImmutableSha256,
            CurrentProject.Calibrations.Select(c => c.CalibrationId).ToList(),
            CurrentScenario.HistoricalSourceIds,
            CurrentScenario.ModelLimits,
            CurrentProject.HintHistory.Select(h => $"{h.Level}: {h.ResponseRu}").ToList(),
            CurrentProject.World.CounterfactualBranch,
            scores,
            DateTimeOffset.UtcNow);

        CurrentProject.Discoveries.Add(pub);
        Timeline.RecordSimulationFact(CurrentScenario.EraYear, pub.TitleRu, pub.ClaimTextRu, CurrentProject.World.CounterfactualBranch);
        SqliteProjectRepository.CreateNextEvent(CurrentProject, "discovery.published", new { pub.DiscoveryId, pub.Strength }, SimTimeSeconds);
        Repository.SaveProjectAtomic(CurrentProject);
        SoundEngine.TriggerEvent("discovery_chime", $"Опубликовано: {pub.TitleRu}");
        LastStatusMessage = $"Публикация сохранена! Средний индекс качества: {scores.WeightedSummary:F1}/100.";
        return pub;
    }

    public BlindDiscoveryResult RunOfflineBlindScientist(string? preferredInstrument = null)
    {
        var gw = new AgentToolGateway(InstrumentEngine, Evaluator, InstrumentCatalog, CurrentProject.World, RngStreams, HistoryFirewall);
        var res = ActiveAgent.RunAutonomousCycle(gw, CurrentScenario, preferredInstrument ?? SelectedInstrumentId);

        CurrentProject.Observations.AddRange(res.TrainingObservations.Concat(res.HeldOutObservations));
        CurrentProject.Hypotheses.Clear();
        CurrentProject.Hypotheses.AddRange(ActiveAgent.State.Hypotheses);
        if (res.PrecommittedPrediction is not null) CurrentProject.Predictions.Add(res.PrecommittedPrediction);
        if (res.HeldOutEvaluation is not null)
        {
            LastEvaluation = res.HeldOutEvaluation;
            CurrentProject.Evaluations.Add(res.HeldOutEvaluation);
        }
        RefitHypothesesFromObservations();
        LastAgentRationale = string.Join(" | ", res.FindingsAndLimitationsRu);
        LastStatusMessage = $"Алго-учёный завершил цикл ({res.FinalStrength}): {res.BestHypothesis?.FormulaExpression ?? "нет модели"}.";
        Repository.SaveProjectAtomic(CurrentProject);
        return res;
    }

    public DebateOutcome RunAgentDispute()
    {
        var gw = new AgentToolGateway(InstrumentEngine, Evaluator, InstrumentCatalog, CurrentProject.World, RngStreams, HistoryFirewall);
        if (CurrentProject.Observations.Count < 4)
        {
            RunOfflineBlindScientist();
        }
        var coord = new ScientificDebateCoordinator();
        var trainOnly = CurrentProject.Observations.Where(o => !o.IsHeldOut).Take(8).ToList();
        var outcome = coord.RunDispute(gw, CurrentScenario, trainOnly, 1.0, 0.5, executeDiscriminatingExperiment: true);
        LastDebate = outcome;
        LastAgentRationale = string.Join("\n", outcome.TranscriptRu);
        LastStatusMessage = $"Спор двух физиков завершён: {outcome.Status} (победитель: {outcome.WinningAgentId}).";
        return outcome;
    }

    public ExportResult ExportBundle(string outputDir) =>
        ExportService.ExportProjectBundle(CurrentProject, CurrentScenario, outputDir);

    public HintUsageEntry RequestHint(HintLevel level)
    {
        string resp = level switch
        {
            HintLevel.GuidingQuestion => $"Какой параметр вы оставляете постоянным, когда меняете '{CurrentScenario.IndependentVar}'?",
            HintLevel.SuggestVariable => $"Попробуйте провести 5 замеров по переменной '{CurrentScenario.IndependentVar}' во всём диапазоне.",
            HintLevel.SuggestDiscriminatingExperiment => "Сравните две конкурирующие гипотезы и выберите точку с наибольшим расхождением прогнозов.",
            HintLevel.RevealCalculation => $"[Раскрыто подсказкой] Кандидаты модели: {string.Join("; ", CurrentScenario.CandidateHypothesisTemplates)}.",
            _ => "Без подсказок."
        };
        var entry = new HintUsageEntry(CurrentProject.HintHistory.Count + 1, level, "Запрос подсказки", resp, DateTimeOffset.UtcNow);
        CurrentProject.HintHistory.Add(entry);
        Repository.SaveProjectAtomic(CurrentProject);
        return entry;
    }

    public DescriptiveSummary GetMeasurementSummary()
    {
        var vals = CurrentProject.Observations.Where(o => !o.IsOutlierExcluded).Select(o => o.Observed.ToSiValue()).ToList();
        return DescriptiveStats.Summarize(vals);
    }
}
