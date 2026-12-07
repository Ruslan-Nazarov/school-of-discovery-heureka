using System;
using System.Collections.Generic;
using Discovery.Domain;
using Discovery.Domain.Interfaces;
using Discovery.Domain.Models;
using Discovery.Domain.Random;
using Discovery.Domain.Units;

namespace Discovery.Instruments;

/// <summary>
/// Measures true physical states produced by IPhysicalOracle, adding instrument-specific
/// range bounds, gain error, additive bias, drift, sequential correlation, Gaussian noise, and quantization.
/// Agents access ONLY IMeasurementService and never receive PhysicalTruthRunResult.
/// </summary>
public sealed class InstrumentEngine : IMeasurementService
{
    private readonly IPhysicalOracle _oracle;
    private readonly InstrumentCatalog _catalog;
    private readonly IHistoricalAvailability? _historyFirewall;
    private readonly Dictionary<string, CalibrationRecord> _activeCalibrations = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _lastNoiseByInstrument = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _customSigmaOverrides = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _customQuantOverrides = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ObservationRecord> _allObservations = [];
    private int _obsCounter;

    public InstrumentEngine(
        IPhysicalOracle oracle,
        InstrumentCatalog catalog,
        IHistoricalAvailability? historyFirewall = null)
    {
        _oracle = oracle;
        _catalog = catalog;
        _historyFirewall = historyFirewall;
    }

    public InstrumentCatalog Catalog => _catalog;

    public void OverrideInstrumentNoise(string instrumentId, double? sigmaRandomSi, double? quantizationStepSi)
    {
        if (sigmaRandomSi.HasValue) _customSigmaOverrides[instrumentId] = sigmaRandomSi.Value;
        else _customSigmaOverrides.Remove(instrumentId);

        if (quantizationStepSi.HasValue) _customQuantOverrides[instrumentId] = quantizationStepSi.Value;
        else _customQuantOverrides.Remove(instrumentId);
    }

    public CalibrationRecord? GetActiveCalibration(string instrumentId) =>
        _activeCalibrations.TryGetValue(instrumentId, out var cal) ? cal : null;

    public IReadOnlyList<string> GetPermittedInstrumentIds(string scenarioId, WorldConfig world)
    {
        var allowed = new List<string>();
        foreach (var profile in _catalog.All)
        {
            if (world.LockedInstrumentIds.Contains(profile.Id)) continue;
            if (profile.IsModernMetrologyOnly && world.StrictHistory && !world.AllowModernMetrology) continue;

            if (_historyFirewall is not null)
            {
                var decision = _historyFirewall.CheckInstrumentAvailability(
                    profile.Id, world.EraYear, world.StrictHistory, world.CounterfactualBranch, world);
                if (!decision.Allowed) continue;
            }
            else if (world.StrictHistory && profile.EarliestEraYear > world.EraYear &&
                     !world.UnlockedCounterfactualInstrumentIds.Contains(profile.Id))
            {
                continue;
            }

            allowed.Add(profile.Id);
        }
        return allowed;
    }

    public CalibrationRecord CalibrateInstrument(
        string instrumentId,
        double referenceTrueValueSi,
        WorldConfig world,
        WorldRandomStreams rngStreams)
    {
        var profile = _catalog.Get(instrumentId);
        if (referenceTrueValueSi < profile.MinRangeSi || referenceTrueValueSi > profile.MaxRangeSi)
        {
            throw new InstrumentOutOfRangeException(
                $"Эталонное значение {referenceTrueValueSi} {profile.SiUnit} выходит за диапазон прибора '{profile.NameRu}' [{profile.MinRangeSi}..{profile.MaxRangeSi}].");
        }

        double rawMeasured = MeasureScalarRaw(profile, referenceTrueValueSi, simTime: 0.0, cycles: 1, rngStreams.Instrument, applyCalibration: false);
        double offsetEst = rawMeasured - referenceTrueValueSi;
        double gainEst = Math.Abs(referenceTrueValueSi) > 1e-9
            ? (rawMeasured - profile.AdditiveOffsetSi) / referenceTrueValueSi - 1.0
            : 0.0;

        // If additive error dominates, remove additive offset; if gain error dominates, compensate gain
        double effectiveGainCorr = Math.Abs(profile.GainError) > 1e-5 ? gainEst : 0.0;
        double effectiveOffsetCorr = rawMeasured - referenceTrueValueSi * (1.0 + effectiveGainCorr);

        var record = new CalibrationRecord(
            $"calib_{++_obsCounter:D4}",
            instrumentId,
            DateTimeOffset.UtcNow,
            referenceTrueValueSi,
            rawMeasured,
            effectiveOffsetCorr,
            effectiveGainCorr,
            GetEffectiveSigma(profile),
            profile.CalibrationMethodRu);

        _activeCalibrations[instrumentId] = record;
        return record;
    }

    public IReadOnlyList<ObservationRecord> ExecuteExperimentAndMeasure(
        ExperimentSetupRequest request,
        WorldConfig world,
        WorldRandomStreams rngStreams)
    {
        var profile = _catalog.Get(request.InstrumentId);
        EnsureInstrumentPermitted(profile, world);

        int repeats = Math.Max(1, request.Repeats);
        var results = new List<ObservationRecord>(repeats);
        string targetQuantity = ResolveTargetQuantity(request.ExperimentCode, profile);

        for (int r = 0; r < repeats; r++)
        {
            var truth = _oracle.ExecuteTruthSimulation(request, world, rngStreams.Environment);
            double trueVal = ExtractTrueQuantity(truth, targetQuantity, profile);

            if (trueVal < profile.MinRangeSi || trueVal > profile.MaxRangeSi)
            {
                throw new InstrumentOutOfRangeException(
                    $"Измеряемая величина {targetQuantity}={trueVal:G4} {profile.SiUnit} вышла за пределы шкалы прибора '{profile.NameRu}' [{profile.MinRangeSi}..{profile.MaxRangeSi}].");
            }

            double simTime = r * 1.0; // progressive run drift timestamp
            int cycles = Math.Max(1, request.CyclesPerMeasurement);
            double measuredSi = MeasureScalarRaw(profile, trueVal, simTime, cycles, rngStreams.Instrument, applyCalibration: true);

            // Standard uncertainty per BIPM GUM: combine random sigma (divided by cycles for interval measurement) and quantization U = q/sqrt(12)
            double sigma = GetEffectiveSigma(profile) / (cycles > 1 ? cycles : 1.0);
            double q = GetEffectiveQuantization(profile) / (cycles > 1 ? cycles : 1.0);
            double stdUncSi = Math.Sqrt(sigma * sigma + (q * q) / 12.0);

            string calibId = _activeCalibrations.TryGetValue(profile.Id, out var cal) ? cal.CalibrationId : "uncalibrated";
            var obsQty = new Quantity(measuredSi, profile.SiUnit, stdUncSi, "simulation+instrument",
                cycles > 1 ? $"interval_{cycles}_cycles" : "direct_read");

            string obsId = $"obs_{++_obsCounter:D5}";
            var obs = new ObservationRecord(
                obsId,
                request.RunId,
                request.ScenarioId,
                _obsCounter,
                targetQuantity,
                profile.Id,
                calibId,
                obsQty,
                new Dictionary<string, Quantity>(request.Parameters, StringComparer.Ordinal),
                $"evt_{request.RunId}_{r + 1}",
                request.LinkedPredictionId,
                request.IsHeldOutTest,
                false,
                null,
                DateTimeOffset.UtcNow,
                simTime);

            _allObservations.Add(obs);
            results.Add(obs);
        }

        return results;
    }

    public IReadOnlyList<ObservationRecord> GetAllObservations() => _allObservations.AsReadOnly();

    private void EnsureInstrumentPermitted(InstrumentProfile profile, WorldConfig world)
    {
        if (world.LockedInstrumentIds.Contains(profile.Id))
            throw new HistoricalAccessDeniedException($"Прибор '{profile.NameRu}' заблокирован режиссёром.");

        if (profile.IsModernMetrologyOnly && world.StrictHistory && !world.AllowModernMetrology)
            throw new HistoricalAccessDeniedException($"Современный метрологический прибор '{profile.NameRu}' запрещён в строгой исторической реконструкции.");

        if (_historyFirewall is not null)
        {
            var decision = _historyFirewall.CheckInstrumentAvailability(
                profile.Id, world.EraYear, world.StrictHistory, world.CounterfactualBranch, world);
            if (!decision.Allowed)
                throw new HistoricalAccessDeniedException(decision.ExplanationRu);
        }
        else if (world.StrictHistory && profile.EarliestEraYear > world.EraYear &&
                 !world.UnlockedCounterfactualInstrumentIds.Contains(profile.Id))
        {
            throw new HistoricalAccessDeniedException(
                $"Прибор '{profile.NameRu}' (с {profile.EarliestEraYear} г.) недоступен в строгом сценарии {world.EraYear} г.");
        }
    }

    private double MeasureScalarRaw(
        InstrumentProfile profile,
        double trueValSi,
        double simTime,
        int cycles,
        Pcg32Rng rng,
        bool applyCalibration)
    {
        double sigma = GetEffectiveSigma(profile);
        double qStep = GetEffectiveQuantization(profile);

        double prevNoise = _lastNoiseByInstrument.GetValueOrDefault(profile.Id, 0.0);
        double rho = Math.Clamp(profile.SequentialCorrelation, 0.0, 0.95);
        double eps = rng.NextGaussian(0.0, sigma);
        double noise = rho * prevNoise + Math.Sqrt(1.0 - rho * rho) * eps;
        _lastNoiseByInstrument[profile.Id] = noise;

        double intervalTrue = trueValSi * cycles;
        double biased = intervalTrue * (1.0 + profile.GainError) + profile.AdditiveOffsetSi + profile.DriftPerSecondSi * simTime + noise;

        if (applyCalibration && _activeCalibrations.TryGetValue(profile.Id, out var cal))
        {
            biased = (biased - cal.EstimatedOffsetCorrectionSi * cycles) / Math.Max(0.1, 1.0 + cal.EstimatedGainCorrection);
        }

        if (qStep > 0.0)
        {
            biased = Math.Round(biased / qStep) * qStep;
        }

        return biased / cycles;
    }

    private double GetEffectiveSigma(InstrumentProfile profile) =>
        _customSigmaOverrides.TryGetValue(profile.Id, out double v) ? v : profile.SigmaRandomSi;

    private double GetEffectiveQuantization(InstrumentProfile profile) =>
        _customQuantOverrides.TryGetValue(profile.Id, out double v) ? v : profile.QuantizationStepSi;

    private static string ResolveTargetQuantity(string experimentCode, InstrumentProfile profile) => experimentCode.ToUpperInvariant() switch
    {
        "E01" => "period",
        "E02" => "travel_time",
        "E03" => "fall_time",
        "E04" => "tilt_angle_deg",
        "E05" => "threshold_force",
        "E06" => "pressure",
        "E07" => "equilibrium_height_2",
        "E08" => "buoyant_force",
        "E09" => "pressure",
        "E10" => "clock_drift_total",
        "E11" => "electroscope_angle_deg",
        "E12" => "force",
        "E13" => "image_distance",
        "E14" => "refracted_angle_deg",
        "E15" => "extension",
        "E16" => "period",
        "E17" => "current",
        "E18" => "delta_temperature",
        "E19" => "delta_temperature",
        "E20" => "msd",
        "E21" => "temperature",
        "E22" => "illuminance",
        "E23" => "response_y",
        "E24" => "period",
        _ => profile.MeasuredQuantityName
    };

    private static double ExtractTrueQuantity(PhysicalTruthRunResult truth, string quantityName, InstrumentProfile profile)
    {
        if (truth.TrueOutputsSi.TryGetValue(quantityName, out double val)) return val;
        if (truth.TrueOutputsSi.TryGetValue(profile.MeasuredQuantityName, out double alt)) return alt;
        foreach (var kv in truth.TrueOutputsSi) return kv.Value;
        throw new InstrumentOutOfRangeException($"Модель '{truth.PhysicalModelId}' не вернула величину '{quantityName}'.");
    }
}
