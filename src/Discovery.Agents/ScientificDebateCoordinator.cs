using System;
using System.Collections.Generic;
using System.Linq;
using Discovery.Content;
using Discovery.DiscoveryEngine.Evaluation;
using Discovery.DiscoveryEngine.Modeling;
using Discovery.Domain.Models;
using Discovery.Domain.Units;

namespace Discovery.Agents;

public sealed record DebateOutcome(
    string Status, // "ResolvedA", "ResolvedB", "Unresolved"
    string WinningAgentId,
    double AgentAError,
    double AgentBError,
    double DiscriminatingPointX,
    IReadOnlyList<string> TranscriptRu);

/// <summary>
/// Multi-agent scientific dispute coordinator (03_AI_RESEARCHERS.md §6, AI-12).
/// Never resolves a debate by rhetoric alone—requires empirical observations at the maximally discriminating point.
/// </summary>
public sealed class ScientificDebateCoordinator
{
    public DebateOutcome RunDispute(
        AgentToolGateway gateway,
        ExperimentScenarioSpec scenario,
        IReadOnlyList<ObservationRecord> sharedInitialData,
        double exponentHypothesisA = 1.0,
        double exponentHypothesisB = 0.5,
        bool executeDiscriminatingExperiment = true)
    {
        var transcript = new List<string>();
        if (sharedInitialData.Count < 2)
        {
            transcript.Add("Недостаточно исходных измерений для постановки количественных прогнозов. Статус: Unresolved.");
            return new DebateOutcome("Unresolved", "", double.NaN, double.NaN, double.NaN, transcript);
        }

        var xSpec = scenario.ControllableVariables.First(v => v.Name == scenario.IndependentVar);
        var ySpec = scenario.MeasurableVariables.First(v => v.Name == scenario.DependentVar);

        var fitInput = sharedInitialData.Select(o => (
            X: o.Conditions[xSpec.Name].ToSiValue(),
            Y: o.Observed.ToSiValue(),
            Sigma: Math.Max(o.Observed.ToSiUncertainty(), 1e-6),
            ObsId: o.Id)).ToList();

        var fits = HypothesisCandidateGenerator.FitCandidates(
            fitInput, xSpec.Name, ySpec.Name, "debate_pool", EpistemicKind.AlgorithmicHypothesis,
            "debate_precommit");

        var modelA = fits.OrderBy(f => Math.Abs(f.Record.ExponentOrOrder - exponentHypothesisA)).First();
        var modelB = fits.OrderBy(f => Math.Abs(f.Record.ExponentOrOrder - exponentHypothesisB)).First();

        transcript.Add($"Агент A предлагает модель: {modelA.Record.FormulaExpression} (обуч. RMSE={modelA.Rmse:G4})");
        transcript.Add($"Агент B предлагает модель: {modelB.Record.FormulaExpression} (обуч. RMSE={modelB.Rmse:G4})");

        if (!executeDiscriminatingExperiment)
        {
            transcript.Add("Запрещено завершать спор без проверочного эксперимента (AI-12). Статус: Unresolved.");
            return new DebateOutcome("Unresolved", "", double.NaN, double.NaN, double.NaN, transcript);
        }

        double xMinSi = new Quantity(xSpec.Minimum, xSpec.Unit).ToSiValue();
        double xMaxSi = new Quantity(xSpec.Maximum, xSpec.Unit).ToSiValue();
        double sigmaEst = Math.Max(1e-5, sharedInitialData.Average(o => o.Observed.ToSiUncertainty()));
        var choice = DiscoveryEvaluator.SelectDiscriminatingPoint(modelA, modelB, xMinSi, xMaxSi, sigmaEst);
        transcript.Add($"Арбитр выбрал различающую точку: {choice.RationaleRu}");

        string xUnitSi = sharedInitialData[0].Conditions[xSpec.Name].Unit;
        string yUnitSi = sharedInitialData[0].Observed.Unit;
        double band = Math.Max(2.0 * sigmaEst, 1e-4);

        var predA = gateway.CommitPrediction(modelA.Record.Id, "debate_test", "agent_A",
            [new PredictionPoint(xSpec.Name, new Quantity(choice.ChosenX, xUnitSi), new Quantity(choice.PredictedA, yUnitSi), band)],
            "debate_barrier_run");
        var predB = gateway.CommitPrediction(modelB.Record.Id, "debate_test", "agent_B",
            [new PredictionPoint(xSpec.Name, new Quantity(choice.ChosenX, xUnitSi), new Quantity(choice.PredictedB, yUnitSi), band)],
            "debate_barrier_run");

        var instId = gateway.InspectAvailableInstruments(scenario.Id)
            .First(i => i.MeasuredQuantityName == ySpec.Name).Id;

        var p = new Dictionary<string, Quantity>();
        foreach (var v in scenario.ControllableVariables)
            p[v.Name] = new Quantity(v.DefaultValue, v.Unit);
        p[xSpec.Name] = new Quantity(UnitConverter.Convert(choice.ChosenX, xUnitSi, xSpec.Unit), xSpec.Unit);

        var heldOut = gateway.ExecuteExperiment("arbiter", scenario, p, instId, 3, 1, true, predA.PredictionId, "Различающий опыт диспута");
        var evalA = gateway.EvaluatePrediction(predA, heldOut);
        var evalB = gateway.EvaluatePrediction(predB, heldOut);

        double obsMean = heldOut.Average(o => o.Observed.ToSiValue());
        transcript.Add($"Фактическое измерение в точке x={choice.ChosenX:G4}: {obsMean:G5} (прогноз A={choice.PredictedA:G5}, прогноз B={choice.PredictedB:G5}).");

        if (Math.Abs(evalA.HeldOutMae - evalB.HeldOutMae) < sigmaEst * 0.5)
        {
            transcript.Add("Различие ошибок не превышает порога шума. Статус: Unresolved.");
            return new DebateOutcome("Unresolved", "", evalA.HeldOutMae, evalB.HeldOutMae, choice.ChosenX, transcript);
        }

        string status = evalA.HeldOutMae < evalB.HeldOutMae ? "ResolvedA" : "ResolvedB";
        string winner = evalA.HeldOutMae < evalB.HeldOutMae ? "agent_A" : "agent_B";
        transcript.Add($"Победил по эмпирическим данным: {winner} (MAE_A={evalA.HeldOutMae:G4}, MAE_B={evalB.HeldOutMae:G4}).");
        return new DebateOutcome(status, winner, evalA.HeldOutMae, evalB.HeldOutMae, choice.ChosenX, transcript);
    }
}
