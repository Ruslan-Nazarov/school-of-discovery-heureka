using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Discovery.Content;
using Discovery.Domain;
using Discovery.Domain.Interfaces;
using Discovery.Domain.Models;
using Discovery.Domain.Random;
using Discovery.Domain.Units;
using Discovery.Instruments;

namespace Discovery.Agents;

/// <summary>
/// Authoritative boundary gateway between agents and the laboratory.
/// Prevents any agent from inspecting WorldConfig.HiddenParameters or IPhysicalOracle.
/// </summary>
public sealed class AgentToolGateway
{
    private readonly IMeasurementService _measurements;
    private readonly IModelEvaluation _evaluation;
    private readonly IHistoricalAvailability? _historyFirewall;
    private readonly InstrumentCatalog _instrumentCatalog;
    private readonly WorldConfig _world;
    private readonly WorldRandomStreams _rngStreams;
    private int _runSeq;

    public AgentToolGateway(
        IMeasurementService measurements,
        IModelEvaluation evaluation,
        InstrumentCatalog instrumentCatalog,
        WorldConfig world,
        WorldRandomStreams rngStreams,
        IHistoricalAvailability? historyFirewall = null)
    {
        _measurements = measurements;
        _evaluation = evaluation;
        _instrumentCatalog = instrumentCatalog;
        _world = world;
        _rngStreams = rngStreams;
        _historyFirewall = historyFirewall;
    }

    public int EraYear => _world.EraYear;
    public bool StrictHistory => _world.StrictHistory;
    public bool CounterfactualBranch => _world.CounterfactualBranch;
    public ResourceBudget Budget => _world.Budget;
    public Pcg32Rng AgentRng => _rngStreams.Agent;

    public IReadOnlyList<InstrumentProfile> InspectAvailableInstruments(string scenarioId)
    {
        var ids = _measurements.GetPermittedInstrumentIds(scenarioId, _world);
        return ids.Select(id => _instrumentCatalog.Get(id)).ToList();
    }

    public (bool Allowed, string MessageRu, IReadOnlyList<string> SuggestedAlternatives) CheckInstrumentWithSuggestion(
        string instrumentId,
        string desiredQuantityName,
        string scenarioId)
    {
        if (!_instrumentCatalog.TryGet(instrumentId, out var profile) || profile is null)
        {
            var alts = InspectAvailableInstruments(scenarioId)
                .Where(p => p.MeasuredQuantityName == desiredQuantityName)
                .Select(p => p.Id).ToList();
            return (false, $"Прибор '{instrumentId}' не существует.", alts);
        }

        if (_historyFirewall is not null)
        {
            var dec = _historyFirewall.CheckInstrumentAvailability(
                instrumentId, _world.EraYear, _world.StrictHistory, _world.CounterfactualBranch, _world);
            if (!dec.Allowed)
            {
                var alts = InspectAvailableInstruments(scenarioId)
                    .Where(p => p.MeasuredQuantityName == profile.MeasuredQuantityName)
                    .Select(p => p.Id).ToList();
                return (false, dec.ExplanationRu, alts);
            }
        }
        else if (_world.StrictHistory && profile.EarliestEraYear > _world.EraYear &&
                 !_world.UnlockedCounterfactualInstrumentIds.Contains(instrumentId))
        {
            var alts = InspectAvailableInstruments(scenarioId)
                .Where(p => p.MeasuredQuantityName == profile.MeasuredQuantityName)
                .Select(p => p.Id).ToList();
            return (false, $"Прибор '{profile.NameRu}' ({profile.EarliestEraYear} г.) недоступен в {_world.EraYear} г.", alts);
        }

        return (true, "Доступен", []);
    }

    public CalibrationRecord Calibrate(string instrumentId, double referenceTrueValueSi)
    {
        return _measurements.CalibrateInstrument(instrumentId, referenceTrueValueSi, _world, _rngStreams);
    }

    public IReadOnlyList<ObservationRecord> ExecuteExperiment(
        string agentId,
        ExperimentScenarioSpec scenario,
        Dictionary<string, Quantity> parameters,
        string instrumentId,
        int repeats,
        int cyclesPerMeasurement = 1,
        bool isHeldOutTest = false,
        string? linkedPredictionId = null,
        string reasonShort = "Плановое измерение")
    {
        var profile = _instrumentCatalog.Get(instrumentId);
        double cost = profile.CostPerUse * repeats;
        double hours = 0.25 * repeats;

        if (_world.ResourceScarcityEnabled && (_world.Budget.FundsRemaining < cost || _world.Budget.LabHoursRemaining < hours))
        {
            throw new BudgetExceededException($"Недостаточно ресурсов (требуется {cost:F1} ед. бюджета и {hours:F2} ч).");
        }

        string runId = $"run_{++_runSeq:D4}_{agentId}";

        // Validate action through agent-action-v1 schema contract
        var actionPayload = new
        {
            schema_version = "1.0.0",
            action_id = $"act_{_runSeq:D4}",
            agent_id = agentId,
            kind = "request_experiment",
            arguments = new { plan_id = runId, instrument_ids = new[] { instrumentId } },
            reason_short = reasonShort.Length >= 5 ? reasonShort : "Эксперимент",
            causal_data_ids = Array.Empty<string>(),
            budget_impact = cost
        };
        SchemaValidator.ValidateAgentActionJson(JsonSerializer.Serialize(actionPayload));

        var req = new ExperimentSetupRequest(
            runId,
            scenario.Id,
            scenario.Code,
            scenario.ScientificModelId,
            parameters,
            instrumentId,
            repeats,
            cyclesPerMeasurement,
            IsHeldOutTest: isHeldOutTest,
            LinkedPredictionId: linkedPredictionId);

        var obs = _measurements.ExecuteExperimentAndMeasure(req, _world, _rngStreams);
        if (_world.ResourceScarcityEnabled)
        {
            _world.Budget.FundsRemaining -= cost;
            _world.Budget.LabHoursRemaining -= hours;
        }
        return obs;
    }

    public PredictionRecord CommitPrediction(
        string hypothesisId,
        string testPlanId,
        string agentId,
        IReadOnlyList<PredictionPoint> points,
        string currentBarrierRunId) =>
        _evaluation.CommitPrediction(hypothesisId, testPlanId, agentId, points, currentBarrierRunId);

    public PredictionEvaluation EvaluatePrediction(
        PredictionRecord prediction,
        IReadOnlyList<ObservationRecord> heldOutObservations) =>
        _evaluation.EvaluatePrediction(prediction, heldOutObservations);
}
