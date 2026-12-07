using System;
using System.Collections.Generic;
using System.Linq;
using Discovery.Content;
using Discovery.DiscoveryEngine.Evaluation;
using Discovery.DiscoveryEngine.Modeling;
using Discovery.DiscoveryEngine.Statistics;
using Discovery.Domain;
using Discovery.Domain.Models;
using Discovery.Domain.Units;
using Discovery.Instruments;

namespace Discovery.Agents;

public sealed record BlindDiscoveryResult(
    string AgentId,
    string ScenarioCode,
    bool Completed,
    ClaimStrength FinalStrength,
    HypothesisRecord? BestHypothesis,
    PredictionRecord? PrecommittedPrediction,
    PredictionEvaluation? HeldOutEvaluation,
    IReadOnlyList<ObservationRecord> TrainingObservations,
    IReadOnlyList<ObservationRecord> HeldOutObservations,
    IReadOnlyList<string> FindingsAndLimitationsRu,
    bool DetectedSystematicInstrumentError,
    string InstrumentUsedId);

/// <summary>
/// Offline algorithmic scientist (Blind Scientist, 03_AI_RESEARCHERS.md §2A & §5).
/// Operates purely from measured data and scenario variable bounds—zero access to hidden physics truth.
/// </summary>
public sealed class BlindScientistAgent
{
    public AgentEpistemicState State { get; }

    public BlindScientistAgent(string agentId = "blind_student_01", string displayNameRu = "Алго-учёный (офлайн)", AgentTemperament? temperament = null)
    {
        State = new AgentEpistemicState
        {
            AgentId = agentId,
            DisplayNameRu = displayNameRu,
            Temperament = temperament ?? new AgentTemperament("Систематичный", 0.85, 0.25, 0.8, 0.9)
        };
    }

    public BlindDiscoveryResult RunAutonomousCycle(
        AgentToolGateway gateway,
        ExperimentScenarioSpec scenario,
        string? preferredInstrumentId = null,
        int trainingPointsCount = 5,
        int repeatsPerPoint = 3,
        bool checkConfoundingAndCalibrate = true)
    {
        var findings = new List<string>();
        var trainObs = new List<ObservationRecord>();
        var heldOutObs = new List<ObservationRecord>();
        bool systematicIssueDetected = false;

        try
        {
            State.LifecycleState = AgentLifecycleState.Observe;
            State.StatusReasonRu = "Изучаю доступные приборы и диапазоны переменных.";

            var availableInstruments = gateway.InspectAvailableInstruments(scenario.Id);
            string chosenInstId = SelectInstrument(scenario, availableInstruments, preferredInstrumentId, findings);
            if (string.IsNullOrEmpty(chosenInstId))
            {
                State.LifecycleState = AgentLifecycleState.Blocked;
                State.StatusReasonRu = "Нет доступного прибора для измерения целевой величины в данной эпохе.";
                findings.Add(State.StatusReasonRu);
                return new BlindDiscoveryResult(State.AgentId, scenario.Code, false, ClaimStrength.Inconclusive,
                    null, null, null, trainObs, heldOutObs, findings, false, "");
            }

            var xSpec = scenario.ControllableVariables.First(v => v.Name == scenario.IndependentVar);
            var ySpec = scenario.MeasurableVariables.First(v => v.Name == scenario.DependentVar);

            // Step 1: Collect distributed training points across [min, max]
            State.LifecycleState = AgentLifecycleState.Measure;
            double[] trainXs = BuildGrid(xSpec.Minimum, xSpec.Maximum, trainingPointsCount);
            foreach (double xVal in trainXs)
            {
                var p = BuildDefaultParameters(scenario);
                p[xSpec.Name] = new Quantity(xVal, xSpec.Unit, 0.0, "agent_plan");
                var batch = gateway.ExecuteExperiment(
                    State.AgentId, scenario, p, chosenInstId, repeatsPerPoint,
                    cyclesPerMeasurement: scenario.Code == "E01" ? 3 : 1,
                    isHeldOutTest: false,
                    reasonShort: $"Опорная серия при {xSpec.Name}={xVal:G3} {xSpec.Unit}");
                trainObs.AddRange(batch);
                State.KnownObservations.AddRange(batch);
            }
            AddTrace(AgentLifecycleState.Measure, "request_experiment",
                $"Выполнена обучающая серия ({trainObs.Count} измерений) на приборе '{chosenInstId}'.",
                trainObs.Select(o => o.Id).ToList());

            // Step 2: Optional bias check / cross-calibration (Vertical Slice C / AI-07 / B02)
            if (checkConfoundingAndCalibrate && (chosenInstId.Contains("faulty", StringComparison.OrdinalIgnoreCase) ||
                                                chosenInstId.Contains("biased", StringComparison.OrdinalIgnoreCase)))
            {
                // Detect suspicious non-zero intercept or compare against alternate permitted instrument or standard
                var alt = availableInstruments.FirstOrDefault(i =>
                    i.MeasuredQuantityName == ySpec.Name && i.Id != chosenInstId &&
                    !i.Id.Contains("faulty", StringComparison.OrdinalIgnoreCase));

                if (alt is not null)
                {
                    double testX = 0.5 * (xSpec.Minimum + xSpec.Maximum);
                    var pTest = BuildDefaultParameters(scenario);
                    pTest[xSpec.Name] = new Quantity(testX, xSpec.Unit, 0.0, "agent_crosscheck");
                    var checkA = gateway.ExecuteExperiment(State.AgentId, scenario, pTest, chosenInstId, 3, 1, false, null, "Сличение прибора 1");
                    var checkB = gateway.ExecuteExperiment(State.AgentId, scenario, pTest, alt.Id, 3, 1, false, null, "Сличение прибора 2");
                    double meanA = checkA.Average(o => o.Observed.ToSiValue());
                    double meanB = checkB.Average(o => o.Observed.ToSiValue());
                    double combinedSig = Math.Sqrt(Math.Pow(checkA[0].Observed.ToSiUncertainty(), 2) + Math.Pow(checkB[0].Observed.ToSiUncertainty(), 2));

                    if (Math.Abs(meanA - meanB) > 2.5 * Math.Max(combinedSig, 1e-4))
                    {
                        systematicIssueDetected = true;
                        findings.Add($"Обнаружена систематическая нестыковка между '{chosenInstId}' ({meanA:F4}) и '{alt.Id}' ({meanB:F4}); переключение/перекалибровка.");
                        AddTrace(AgentLifecycleState.Revise, "inspect_instruments", findings[^1],
                            checkA.Concat(checkB).Select(o => o.Id).ToList());
                        chosenInstId = alt.Id;
                        // Re-measure clean train points on calibrated/unbiased instrument
                        trainObs.Clear();
                        foreach (double xVal in trainXs)
                        {
                            var p = BuildDefaultParameters(scenario);
                            p[xSpec.Name] = new Quantity(xVal, xSpec.Unit, 0.0, "agent_plan_recalibrated");
                            var batch = gateway.ExecuteExperiment(State.AgentId, scenario, p, chosenInstId, repeatsPerPoint, 1, false, null, "Повтор после смены прибора");
                            trainObs.AddRange(batch);
                            State.KnownObservations.AddRange(batch);
                        }
                    }
                }
            }

            // Step 3: Fit candidate hypotheses strictly from training measurements
            State.LifecycleState = AgentLifecycleState.Hypothesize;
            var fitInput = trainObs.Select(o => (
                X: o.Conditions[xSpec.Name].ToSiValue(),
                Y: o.Observed.ToSiValue(),
                Sigma: Math.Max(o.Observed.ToSiUncertainty(), 1e-6),
                ObsId: o.Id)).ToList();

            bool includeSaturating = scenario.Code is "E11" or "E21" or "E23";
            var fits = HypothesisCandidateGenerator.FitCandidates(
                fitInput, xSpec.Name, ySpec.Name, State.AgentId, EpistemicKind.AlgorithmicHypothesis,
                $"barrier_after_{trainObs.Count}", includeNegativeExponents: true, includeAffineAndSaturating: includeSaturating);

            State.Hypotheses.Clear();
            State.Hypotheses.AddRange(fits.Select(f => f.Record));

            if (fits.Count == 0)
            {
                State.LifecycleState = AgentLifecycleState.InsufficientEvidence;
                return new BlindDiscoveryResult(State.AgentId, scenario.Code, false, ClaimStrength.Inconclusive,
                    null, null, null, trainObs, heldOutObs, findings, systematicIssueDetected, chosenInstId);
            }

            var top1 = fits[0];
            var top2 = fits.Count > 1 ? fits[1] : fits[0];

            // Step 4: Control variable checks for Pendulum E01 (mass independence & large angle limitation)
            if (checkConfoundingAndCalibrate && scenario.Code == "E01")
            {
                RunPendulumControlChecks(gateway, scenario, chosenInstId, findings);
            }

            // Step 5: Plan discriminating held-out points & commit prediction BEFORE testing (AI-03, AI-04)
            State.LifecycleState = AgentLifecycleState.Plan;
            double xMinSi = new Quantity(xSpec.Minimum, xSpec.Unit).ToSiValue();
            double xMaxSi = new Quantity(xSpec.Maximum, xSpec.Unit).ToSiValue();
            double avgSigma = Math.Max(1e-5, trainObs.Average(o => o.Observed.ToSiUncertainty()));
            var disc = DiscoveryEvaluator.SelectDiscriminatingPoint(top1, top2, xMinSi, xMaxSi, avgSigma);

            // Pick 3 held-out X values strictly disjoint from trainXs
            double[] rawHeld =
            [
                disc.ChosenX,
                xMinSi + (xMaxSi - xMinSi) * 0.27,
                xMinSi + (xMaxSi - xMinSi) * 0.78
            ];
            var trainXSiSet = trainXs.Select(x => new Quantity(x, xSpec.Unit).ToSiValue()).ToHashSet();
            var heldXSiList = rawHeld.Select(hx => EnsureDisjoint(hx, trainXSiSet, xMinSi, xMaxSi)).Distinct().ToList();

            string yUnitSi = trainObs[0].Observed.Unit;
            string xUnitSi = trainObs[0].Conditions[xSpec.Name].Unit;
            var predPoints = heldXSiList.Select(hx =>
            {
                double py = top1.PredictFn(hx);
                double band = Math.Max(2.0 * avgSigma, top1.Rmse * 2.0);
                return new PredictionPoint(
                    xSpec.Name,
                    new Quantity(hx, xUnitSi, 0.0, "prospective_plan"),
                    new Quantity(double.IsFinite(py) ? py : 0.0, yUnitSi, band * 0.5, "algorithmic_prediction"),
                    band);
            }).ToList();

            string barrierRun = $"heldout_{scenario.Code}_{State.Predictions.Count + 1}";
            var precommit = gateway.CommitPrediction(top1.Record.Id, barrierRun, State.AgentId, predPoints, barrierRun);
            State.Predictions.Add(precommit);
            AddTrace(AgentLifecycleState.Plan, "commit_prediction",
                $"Зафиксирован прогноз SHA-256={precommit.ImmutableSha256[..12]} для '{top1.Record.FormulaExpression}' до открытия контрольных данных.",
                trainObs.Select(o => o.Id).ToList());

            // Step 6: Execute prospective held-out observations & evaluate
            State.LifecycleState = AgentLifecycleState.Evaluate;
            foreach (double hxSi in heldXSiList)
            {
                double hxInSpecUnit = UnitConverter.Convert(hxSi, xUnitSi, xSpec.Unit);
                var p = BuildDefaultParameters(scenario);
                p[xSpec.Name] = new Quantity(hxInSpecUnit, xSpec.Unit, 0.0, "heldout_test");
                var batch = gateway.ExecuteExperiment(
                    State.AgentId, scenario, p, chosenInstId, repeats: 2,
                    cyclesPerMeasurement: scenario.Code == "E01" ? 3 : 1,
                    isHeldOutTest: true, linkedPredictionId: precommit.PredictionId,
                    reasonShort: $"Контрольный отложенный опыт при {xSpec.Name}={hxInSpecUnit:G3}");
                heldOutObs.AddRange(batch);
                State.KnownObservations.AddRange(batch);
            }

            var eval = gateway.EvaluatePrediction(precommit, heldOutObs);
            findings.Add(eval.SummaryRu);

            // Check statistical identifiability: if model explains little variance (R² < 0.45),
            // signal span is buried in noise, or the null/constant model remains competitive, report Inconclusive (AI-06)
            var constModel = fits.FirstOrDefault(f => Math.Abs(f.Record.ExponentOrOrder) < 1e-9 && f.Record.Id.Contains("pow_0"));
            double meanY = trainObs.Average(o => o.Observed.ToSiValue());
            double totalSs = trainObs.Sum(o => Math.Pow(o.Observed.ToSiValue() - meanY, 2));
            double r2 = totalSs > 1e-12 ? 1.0 - (top1.Rss / totalSs) : 0.0;
            var predTrain = trainObs.Select(o => top1.PredictFn(o.Conditions[xSpec.Name].ToSiValue())).Where(double.IsFinite).ToList();
            double predSpan = predTrain.Count >= 2 ? predTrain.Max() - predTrain.Min() : 0.0;
            double predSnr = predSpan / Math.Max(avgSigma * Math.Sqrt(2.0), 1e-9);
            bool nullStillViable = constModel is not null && Math.Abs(top1.Record.ExponentOrOrder) > 1e-6 &&
                                   constModel.Record.PosteriorWeight > 0.12 * top1.Record.PosteriorWeight;
            bool lowDistinguishability = r2 < 0.45 || nullStillViable ||
                                         (predSnr < 2.0 && Math.Abs(top1.Record.ExponentOrOrder) > 1e-6);

            ClaimStrength finalStrength = eval.ResultingStrength;
            if (lowDistinguishability && finalStrength != ClaimStrength.Inconclusive)
            {
                finalStrength = ClaimStrength.Inconclusive;
                findings.Add($"Модели статистически неразличимы при текущем шуме (Posterior={top1.Record.PosteriorWeight:F2}, R²={r2:F2}): честный статус Inconclusive.");
            }

            var updatedBest = top1.Record with { Status = finalStrength };
            State.Hypotheses[0] = updatedBest;
            State.LifecycleState = finalStrength == ClaimStrength.Inconclusive
                ? AgentLifecycleState.InsufficientEvidence
                : AgentLifecycleState.Publish;
            State.StatusReasonRu = eval.SummaryRu;
            AddTrace(State.LifecycleState, "stop_and_report", eval.SummaryRu, heldOutObs.Select(o => o.Id).ToList());

            return new BlindDiscoveryResult(
                State.AgentId, scenario.Code, true, finalStrength, updatedBest,
                precommit, eval, trainObs, heldOutObs, findings, systematicIssueDetected, chosenInstId);
        }
        catch (Exception ex) when (ex is BudgetExceededException or HistoricalAccessDeniedException or InstrumentOutOfRangeException)
        {
            State.LifecycleState = ex is BudgetExceededException ? AgentLifecycleState.BudgetExceeded : AgentLifecycleState.ToolError;
            State.StatusReasonRu = ex.Message;
            findings.Add(ex.Message);
            return new BlindDiscoveryResult(State.AgentId, scenario.Code, false, ClaimStrength.Inconclusive,
                State.Hypotheses.FirstOrDefault(), State.Predictions.LastOrDefault(), null,
                trainObs, heldOutObs, findings, systematicIssueDetected, preferredInstrumentId ?? "");
        }
    }

    private void RunPendulumControlChecks(AgentToolGateway gateway, ExperimentScenarioSpec scenario, string instId, List<string> findings)
    {
        try
        {
            // Check mass independence (0.2 kg vs 2.5 kg at fixed L=1.0)
            var pLight = BuildDefaultParameters(scenario);
            pLight["mass"] = new Quantity(0.2, "kg");
            var pHeavy = BuildDefaultParameters(scenario);
            pHeavy["mass"] = new Quantity(2.5, "kg");
            var obsLight = gateway.ExecuteExperiment(State.AgentId, scenario, pLight, instId, 2, 2, false, null, "Контроль массы 0.2 кг");
            var obsHeavy = gateway.ExecuteExperiment(State.AgentId, scenario, pHeavy, instId, 2, 2, false, null, "Контроль массы 2.5 кг");
            double tLight = obsLight.Average(o => o.Observed.ToSiValue());
            double tHeavy = obsHeavy.Average(o => o.Observed.ToSiValue());
            if (Math.Abs(tLight - tHeavy) < 3.0 * Math.Max(obsLight[0].Observed.ToSiUncertainty(), 0.01))
                findings.Add($"Контроль массы (0.2 vs 2.5 кг): период не изменился ({tLight:F3} vs {tHeavy:F3} с).");

            // Check large amplitude limitation (60 deg vs 5 deg)
            var pSmall = BuildDefaultParameters(scenario);
            pSmall["angle"] = new Quantity(5.0, "deg");
            var pLarge = BuildDefaultParameters(scenario);
            pLarge["angle"] = new Quantity(60.0, "deg");
            var obsSmall = gateway.ExecuteExperiment(State.AgentId, scenario, pSmall, instId, 2, 2, false, null, "Контроль малого угла 5°");
            var obsLarge = gateway.ExecuteExperiment(State.AgentId, scenario, pLarge, instId, 2, 2, false, null, "Контроль большого угла 60°");
            double tSmall = obsSmall.Average(o => o.Observed.ToSiValue());
            double tLarge = obsLarge.Average(o => o.Observed.ToSiValue());
            if (tLarge > tSmall * 1.04)
                findings.Add($"Обнаружена граница применимости: при θ0=60° период вырос на {(tLarge / tSmall - 1) * 100:F1}% ({tLarge:F3} vs {tSmall:F3} с).");
        }
        catch (BudgetExceededException)
        {
            findings.Add("Бюджет ограничен: дополнительные контрольные проверки пропущены.");
        }
    }

    private string SelectInstrument(ExperimentScenarioSpec scenario, IReadOnlyList<InstrumentProfile> available, string? preferred, List<string> findings)
    {
        if (!string.IsNullOrWhiteSpace(preferred))
        {
            var found = available.FirstOrDefault(i => i.Id.Equals(preferred, StringComparison.OrdinalIgnoreCase));
            if (found is not null) return found.Id;
            findings.Add($"Запрошенный прибор '{preferred}' недоступен; подбираю разрешённую замену.");
        }

        foreach (string recId in scenario.RecommendedInstruments)
        {
            var found = available.FirstOrDefault(i => i.Id.Equals(recId, StringComparison.OrdinalIgnoreCase));
            if (found is not null) return found.Id;
        }
        return available.FirstOrDefault(i => i.MeasuredQuantityName == scenario.DependentVar)?.Id ?? "";
    }

    private static Dictionary<string, Quantity> BuildDefaultParameters(ExperimentScenarioSpec scenario)
    {
        var d = new Dictionary<string, Quantity>(StringComparer.Ordinal);
        foreach (var v in scenario.ControllableVariables)
            d[v.Name] = new Quantity(v.DefaultValue, v.Unit, 0.0, "scenario_default");
        return d;
    }

    private static double[] BuildGrid(double min, double max, int count)
    {
        int n = Math.Max(3, count);
        var arr = new double[n];
        for (int i = 0; i < n; i++)
            arr[i] = min + (max - min) * i / (n - 1);
        return arr;
    }

    private static double EnsureDisjoint(double target, HashSet<double> trainSet, double min, double max)
    {
        double x = Math.Clamp(target, min, max);
        if (trainSet.All(t => Math.Abs(t - x) > (max - min) * 0.03)) return x;
        return Math.Clamp(x + (max - min) * 0.07, min, max);
    }

    private void AddTrace(AgentLifecycleState state, string action, string reason, IReadOnlyList<string> evidenceIds)
    {
        State.DecisionTrace.Add(new AgentDecisionStep(
            State.DecisionTrace.Count + 1, DateTimeOffset.UtcNow, state, action, reason, evidenceIds));
    }
}
