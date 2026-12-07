using System;
using System.Collections.Generic;
using System.Linq;
using Discovery.DiscoveryEngine.Modeling;
using Discovery.Domain;
using Discovery.Domain.Interfaces;
using Discovery.Domain.Models;
using Discovery.Domain.Security;

namespace Discovery.DiscoveryEngine.Evaluation;

public sealed record DiscriminatingPointChoice(
    double ChosenX,
    double ExpectedDiscrimination,
    double Utility,
    double PredictedA,
    double PredictedB,
    string RationaleRu);

/// <summary>
/// Evaluates pre-committed predictions on held-out observations, checks epistemic criteria,
/// computes optimal next-experiment utility, and produces DiscoveryPublications.
/// </summary>
public sealed class DiscoveryEvaluator : IModelEvaluation
{
    private readonly Dictionary<string, PredictionRecord> _committedPredictions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seenRunIds = new(StringComparer.Ordinal);
    private int _evalCounter;

    public void RegisterObservedRun(string runId) => _seenRunIds.Add(runId);

    public PredictionRecord CommitPrediction(
        string hypothesisId,
        string testPlanId,
        string authorId,
        IReadOnlyList<PredictionPoint> points,
        string currentRunBarrierId)
    {
        if (points.Count == 0)
            throw new ArgumentException("Прогноз должен содержать хотя бы одну контрольную точку.", nameof(points));
        if (_seenRunIds.Contains(currentRunBarrierId))
            throw new PrematurePredictionException(
                $"Нарушение протокола: данные прогона '{currentRunBarrierId}' уже были открыты до фиксации прогноза.");

        var committedAt = DateTimeOffset.UtcNow;
        var hashPayload = new
        {
            hypothesisId,
            testPlanId,
            authorId,
            currentRunBarrierId,
            points = points.Select(p => new
            {
                p.IndependentVariable,
                xVal = Math.Round(p.X.ToSiValue(), 9),
                xUnit = p.X.Unit,
                yVal = Math.Round(p.YPredicted.ToSiValue(), 9),
                yUnit = p.YPredicted.Unit
            }).ToArray()
        };
        string sha = CanonicalHash.ComputeObjectSha256Hex(hashPayload);
        string predId = $"pred_{_committedPredictions.Count + 1:D4}_{sha[..8]}";

        var record = new PredictionRecord(
            predId,
            hypothesisId,
            testPlanId,
            authorId,
            points,
            currentRunBarrierId,
            committedAt,
            sha,
            Verified: false);

        _committedPredictions[predId] = record;
        return record;
    }

    public bool TryGetCommittedPrediction(string predictionId, out PredictionRecord? record) =>
        _committedPredictions.TryGetValue(predictionId, out record);

    public PredictionEvaluation EvaluatePrediction(
        PredictionRecord prediction,
        IReadOnlyList<ObservationRecord> heldOutObservations,
        double acceptanceThresholdZ = 3.0)
    {
        if (!_committedPredictions.TryGetValue(prediction.PredictionId, out var stored) ||
            stored.ImmutableSha256 != prediction.ImmutableSha256)
        {
            throw new PrematurePredictionException("Прогноз не найден в неизменяемом журнале или его хэш был изменён (DATA-05).");
        }

        if (heldOutObservations.Count == 0)
        {
            return new PredictionEvaluation(
                $"eval_{++_evalCounter:D4}", prediction.PredictionId, prediction.HypothesisId,
                double.NaN, double.NaN, double.NaN, false, false, ClaimStrength.Inconclusive, [],
                "Недостаточно отложенных наблюдений для оценки прогноза.");
        }

        var residuals = new List<PredictionResidual>();
        foreach (var obs in heldOutObservations)
        {
            double xObs = obs.Conditions.TryGetValue(prediction.Points[0].IndependentVariable, out var condQty)
                ? condQty.ToSiValue()
                : double.NaN;

            // Match closest predicted x point
            var matched = prediction.Points
                .OrderBy(p => Math.Abs(p.X.ToSiValue() - xObs))
                .First();

            double predSi = matched.YPredicted.ToSiValue();
            double obsSi = obs.Observed.ToSiValue();
            double uncSi = Math.Max(obs.Observed.ToSiUncertainty(), matched.IntervalHalfWidth * 0.5);
            uncSi = Math.Max(uncSi, 1e-6);

            double res = obsSi - predSi;
            double z = res / uncSi;
            residuals.Add(new PredictionResidual(obs.Id, xObs, predSi, obsSi, res, uncSi, z));
        }

        double mae = residuals.Average(r => Math.Abs(r.ResidualSi));
        double rmse = Math.Sqrt(residuals.Average(r => r.ResidualSi * r.ResidualSi));
        double meanZ = residuals.Average(r => Math.Abs(r.NormalizedResidualZ));
        double signedMeanZ = residuals.Average(r => r.NormalizedResidualZ);

        // Check if signal-to-noise across observations is too low to claim discovery (AI-06)
        double yRange = heldOutObservations.Max(o => o.Observed.ToSiValue()) - heldOutObservations.Min(o => o.Observed.ToSiValue());
        double avgSigma = Math.Max(1e-9, heldOutObservations.Average(o => o.Observed.ToSiUncertainty()));
        bool lowSnr = heldOutObservations.Count >= 2 && (yRange / avgSigma) < 2.0 && meanZ < 2.5;

        // Systematic residual bias: all residuals same sign and average |z| > 2.2
        bool biasDetected = residuals.Count >= 3 && Math.Abs(signedMeanZ) > 2.2 &&
                            (residuals.All(r => r.ResidualSi > 0) || residuals.All(r => r.ResidualSi < 0));

        bool passes = meanZ <= acceptanceThresholdZ && !biasDetected && !lowSnr;
        ClaimStrength strength = lowSnr
            ? ClaimStrength.Inconclusive
            : !passes
                ? ClaimStrength.Unknown
                : meanZ <= 1.5 && residuals.Count >= 3
                    ? ClaimStrength.StrongInModel
                    : ClaimStrength.Supported;

        string summary = strength switch
        {
            ClaimStrength.Inconclusive => $"Неопределённый результат (Inconclusive): сигнал не превышает шум (Δy/σ={yRange / avgSigma:F2}).",
            ClaimStrength.Unknown => $"Прогноз отклонён: средняя нормированная ошибка |z|={meanZ:F2}" + (biasDetected ? " + обнаружено систематическое смещение остатков." : "."),
            _ => $"Прогноз подтверждён на отложенных данных: MAE={mae:G4}, |z|={meanZ:F2}."
        };

        _committedPredictions[prediction.PredictionId] = stored with { Verified = true };

        return new PredictionEvaluation(
            $"eval_{++_evalCounter:D4}",
            prediction.PredictionId,
            prediction.HypothesisId,
            mae,
            rmse,
            meanZ,
            biasDetected,
            passes,
            strength,
            residuals,
            summary);
    }

    /// <summary>
    /// Optimal experimental design metric from 03_AI_RESEARCHERS.md §5.1:
    /// discrimination(x) = |μ_i(x) - μ_j(x)| / max(σ(x), ε), utility(x) = discrimination(x) / (cost(x) + λ).
    /// </summary>
    public static DiscriminatingPointChoice SelectDiscriminatingPoint(
        CandidateModelFit modelA,
        CandidateModelFit modelB,
        double minX,
        double maxX,
        double estimatedSigma,
        Func<double, double>? costFn = null,
        double lambda = 1.0)
    {
        int grid = 40;
        double bestX = 0.5 * (minX + maxX);
        double bestUtility = -1.0;
        double bestDisc = 0.0;
        double bestA = 0.0, bestB = 0.0;

        for (int i = 0; i <= grid; i++)
        {
            double x = minX + (maxX - minX) * i / grid;
            double muA = modelA.PredictFn(x);
            double muB = modelB.PredictFn(x);
            if (!double.IsFinite(muA) || !double.IsFinite(muB)) continue;

            double disc = Math.Abs(muA - muB) / Math.Max(estimatedSigma, 1e-6);
            double cost = costFn?.Invoke(x) ?? 1.0;
            double utility = disc / (cost + lambda);
            if (utility > bestUtility)
            {
                bestUtility = utility;
                bestDisc = disc;
                bestX = x;
                bestA = muA;
                bestB = muB;
            }
        }

        return new DiscriminatingPointChoice(
            bestX,
            bestDisc,
            bestUtility,
            bestA,
            bestB,
            $"Точка x={bestX:G4} максимизирует различие прогнозов |{bestA:G4} - {bestB:G4}|/σ = {bestDisc:F2} на единицу стоимости.");
    }

    public static ResearchQualityScores ComputeQualityScores(
        IReadOnlyList<ObservationRecord> observations,
        IReadOnlyList<HypothesisRecord> alternatives,
        PredictionEvaluation? heldOutEval,
        IReadOnlyList<HintUsageEntry> hints,
        bool hasCalibration,
        bool isReproducible = true)
    {
        int distinctConditions = observations.Select(o => string.Join("|", o.Conditions.Select(kv => $"{kv.Key}:{kv.Value.Value:G4}"))).Distinct().Count();
        int avgRepeats = distinctConditions > 0 ? observations.Count / distinctConditions : 0;

        double expDesign = Math.Clamp(distinctConditions * 12.0 + (alternatives.Count >= 2 ? 25.0 : 0.0), 0, 100);
        double measQuality = Math.Clamp((hasCalibration ? 40.0 : 15.0) + Math.Min(60.0, avgRepeats * 18.0), 0, 100);
        double predPower = heldOutEval is null || !double.IsFinite(heldOutEval.MeanNormalizedZ)
            ? 10.0
            : Math.Clamp(100.0 - heldOutEval.MeanNormalizedZ * 18.0, 0, 100);
        double repro = isReproducible && observations.All(o => !string.IsNullOrEmpty(o.ProvenanceId)) ? 95.0 : 50.0;
        double honesty = heldOutEval is not null && (heldOutEval.ResultingStrength == ClaimStrength.Inconclusive || !heldOutEval.ResidualBiasDetected)
            ? 92.0
            : 75.0;
        double hintPenalty = hints.Sum(h => h.Level switch
        {
            HintLevel.GuidingQuestion => 5.0,
            HintLevel.SuggestVariable => 12.0,
            HintLevel.SuggestDiscriminatingExperiment => 22.0,
            HintLevel.RevealCalculation => 45.0,
            _ => 0.0
        });
        double independence = Math.Clamp(100.0 - hintPenalty, 0, 100);
        double efficiency = observations.Count == 0 ? 0.0 : Math.Clamp(100.0 - Math.Max(0, observations.Count - 18) * 1.5, 25, 100);

        return new ResearchQualityScores(expDesign, measQuality, predPower, repro, honesty, independence, efficiency);
    }
}
