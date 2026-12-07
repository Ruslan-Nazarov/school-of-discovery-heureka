using System;
using System.Collections.Generic;
using Discovery.Domain;
using Discovery.Domain.Models;
using Discovery.Domain.Random;

namespace Discovery.Physics.Models.Experiments;

public sealed class HydrostaticPressureModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E06";
    public string ModelId => "hydrostatic_pressure_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Жидкость несжимаема (ρ = const), покоится в однородном поле тяжести g.",
        "Гидростатическое давление p = p0 + ρ·g·h."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double h = ParamHelper.Get(pSi, "depth", 0.5);
        double rho = ParamHelper.Get(pSi, "fluid_density", 1000.0);
        double p0 = ParamHelper.Get(pSi, "atmospheric_pressure", 101325.0);
        if (h < 0 || h > 500 || rho < 0 || rho > 25000 || p0 < 0)
            throw new ModelOutOfDomainException("Глубина, плотность или атмосферное давление вне допустимой области.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double h = ParamHelper.Get(pSi, "depth", 0.5);
        double rho = ParamHelper.Get(pSi, "fluid_density", 1000.0);
        double p0 = ParamHelper.Get(pSi, "atmospheric_pressure", 101325.0);
        double g = ParamHelper.GetGravity(pSi, world);

        double hydro = rho * g * h;
        double total = p0 + hydro;

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["pressure"] = total,
                ["hydrostatic_contribution"] = hydro,
                ["gauge_pressure"] = hydro,
                ["depth"] = h
            },
            [new PhysicalTimeSeriesPoint(0, h, total, 0)],
            [new PhysicalEventMarker(0.05, "manometer_equilibrium", total, $"p = {total:F1} Па")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double h = ParamHelper.Get(pSi, "depth", 0.5);
        double rho = ParamHelper.Get(pSi, "fluid_density", 1000.0);
        double p0 = ParamHelper.Get(pSi, "atmospheric_pressure", 101325.0);
        double g = ParamHelper.GetGravity(pSi, world);
        double p = p0 + rho * g * h;
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, h, p, 0, p, Math.Clamp(h / 2.0, 0, 1), 0, 0, rho * g, 293.15, false);
    }
}

public sealed class CommunicatingVesselsModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E07";
    public string ModelId => "communicating_vessels_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Равновесие давлений на общем уровне раздела: p1 + ρ1·g·h1 = p2 + ρ2·g·h2.",
        "Форма и ширина сосуда не влияют на равновесный уровень (при отсутствии капиллярности)."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double h1 = ParamHelper.Get(pSi, "column_height_1", 0.4);
        double rho1 = ParamHelper.Get(pSi, "fluid_density_1", 1000.0);
        double rho2 = ParamHelper.Get(pSi, "fluid_density_2", 1000.0);
        double widthRatio = ParamHelper.Get(pSi, "tube_width_ratio", 2.0);
        if (h1 < 0 || h1 > 10 || rho1 <= 0 || rho2 <= 0 || widthRatio <= 0.05)
            throw new ModelOutOfDomainException("Параметры сообщающихся сосудов вне области применимости.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double h1 = ParamHelper.Get(pSi, "column_height_1", 0.4);
        double rho1 = ParamHelper.Get(pSi, "fluid_density_1", 1000.0);
        double rho2 = ParamHelper.Get(pSi, "fluid_density_2", 1000.0);
        double dp = ParamHelper.Get(pSi, "extra_pressure_1", 0.0) - ParamHelper.Get(pSi, "extra_pressure_2", 0.0);
        double g = ParamHelper.GetGravity(pSi, world);

        double h2 = Math.Max(0.0, (rho1 * g * h1 + dp) / (rho2 * g));
        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["equilibrium_height_2"] = h2,
                ["height_ratio"] = h2 / Math.Max(h1, 1e-9),
                ["column_height_1"] = h1
            },
            [new PhysicalTimeSeriesPoint(0, h1, h2, 0)],
            [new PhysicalEventMarker(0.2, "level_equalized", h2, $"Равновесие h2 = {h2:F4} м")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double h1 = ParamHelper.Get(pSi, "column_height_1", 0.4);
        double rho1 = ParamHelper.Get(pSi, "fluid_density_1", 1000.0);
        double rho2 = ParamHelper.Get(pSi, "fluid_density_2", 1000.0);
        double h2 = h1 * rho1 / Math.Max(rho2, 1.0);
        double osc = Math.Exp(-1.8 * simTimeSeconds) * Math.Cos(5.0 * simTimeSeconds) * 0.05;
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, h1 + osc, h2 - osc, 0, h2, Math.Clamp(h2 / 1.0, 0, 1), 0, 0, 0, 293.15, false);
    }
}

public sealed class BuoyancyArchimedesModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E08";
    public string ModelId => "archimedes_buoyancy_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Закон Архимеда: выталкивающая сила равна весу вытесненной жидкости F_b = ρ_fluid · g · V_sub."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double v = ParamHelper.Get(pSi, "body_volume", 0.001);
        double rhoB = ParamHelper.Get(pSi, "body_density", 2500.0);
        double rhoF = ParamHelper.Get(pSi, "fluid_density", 1000.0);
        if (v <= 0 || rhoB <= 0 || rhoF < 0)
            throw new ModelOutOfDomainException("Объём и плотности должны быть корректны.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double v = ParamHelper.Get(pSi, "body_volume", 0.001);
        double rhoB = ParamHelper.Get(pSi, "body_density", 2500.0);
        double rhoF = ParamHelper.Get(pSi, "fluid_density", 1000.0);
        double forceSub = ParamHelper.Get(pSi, "forced_submersion", 1.0); // 1 = suspended on dynamometer fully submerged
        double g = ParamHelper.GetGravity(pSi, world);

        double weight = rhoB * v * g;
        double submergedFrac = forceSub > 0.5 ? 1.0 : Math.Min(1.0, rhoB / Math.Max(rhoF, 1e-9));
        double vSub = v * submergedFrac;
        double fb = rhoF * g * vSub;
        double apparentWeight = Math.Max(0.0, weight - fb);

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["buoyant_force"] = fb,
                ["submerged_fraction"] = submergedFrac,
                ["apparent_weight"] = apparentWeight,
                ["weight"] = weight
            },
            [new PhysicalTimeSeriesPoint(0, submergedFrac, fb, 0)],
            [new PhysicalEventMarker(0.1, "buoyancy_measured", fb, $"F_b = {fb:F3} Н")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double rhoB = ParamHelper.Get(pSi, "body_density", 2500.0);
        double rhoF = ParamHelper.Get(pSi, "fluid_density", 1000.0);
        double v = ParamHelper.Get(pSi, "body_volume", 0.001);
        double g = ParamHelper.GetGravity(pSi, world);
        double frac = Math.Min(1.0, rhoB / Math.Max(rhoF, 1.0));
        double fb = rhoF * g * v * frac;
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, frac, fb, 0, fb, frac, 0, 0, fb, 293.15, false);
    }
}

public sealed class GasCompressionModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E09";
    public string ModelId => "ideal_gas_compression_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Модель идеального газа p·V = n·R·T (R = 8.314462618 Дж/(моль·К)).",
        "Закон Бойля p1·V1 = p2·V2 справедлив только при постоянной температуре и неизменном количестве газа n."
    ];

    private const double GasConstantR = 8.314462618;

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double v = ParamHelper.Get(pSi, "volume", 0.001);
        double n = ParamHelper.Get(pSi, "moles", 0.04);
        double t = ParamHelper.Get(pSi, "temperature", 293.15);
        if (v <= 1e-7 || v > 10.0)
            throw new ModelOutOfDomainException($"Объём газа V={v} м³ вне допустимой области.");
        if (t <= 1.0 || t > 3000.0)
            throw new ModelOutOfDomainException($"Абсолютная температура T={t} К вне допустимой области (должна быть > 0).");
        if (n <= 0.0 || n > 100.0)
            throw new ModelOutOfDomainException("Количество вещества n должно быть > 0.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double v = ParamHelper.Get(pSi, "volume", 0.001);
        double n = ParamHelper.Get(pSi, "moles", 0.04);
        double t = ParamHelper.Get(pSi, "temperature", 293.15);
        bool isothermal = ParamHelper.Get(pSi, "isothermal", 1.0) > 0.5;
        double v0 = ParamHelper.Get(pSi, "reference_volume", v);

        double tEffective = isothermal ? t : t * Math.Pow(v0 / v, 0.4); // gamma = 1.4
        double pressure = (n * GasConstantR * tEffective) / v;

        var notes = new List<string>(Assumptions);
        if (!isothermal)
            notes.Add("Неизотермическое сжатие: температура выросла, закон Бойля pV=const нарушается!");
        if (pressure > 5e6)
            notes.Add("Высокое давление (>5 МПа): приближение идеального газа теряет точность.");

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["pressure"] = pressure,
                ["volume"] = v,
                ["temperature"] = tEffective,
                ["pv_product"] = pressure * v
            },
            [new PhysicalTimeSeriesPoint(0, v, pressure, pressure * v)],
            [new PhysicalEventMarker(0.1, "piston_settled", pressure, $"p = {pressure / 1000.0:F2} кПа")],
            0.0, notes);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double v = Math.Clamp(ParamHelper.Get(pSi, "volume", 0.001), 0.0001, 0.01);
        double n = ParamHelper.Get(pSi, "moles", 0.04);
        double t = ParamHelper.Get(pSi, "temperature", 293.15);
        double p = n * GasConstantR * t / v;
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, v / 0.002, p, 0, p, Math.Clamp(p / 400000.0, 0, 1), 0, 0, p, t, false);
    }
}

public sealed class PendulumClockEscapementModel : IPhysicalExperimentModel
{
    private readonly NonlinearPendulumModel _pendulum = new();
    public string ExperimentCode => "E10";
    public string ModelId => "pendulum_clock_escapement_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Механический спуск компенсирует затухание; накопленная ошибка часов определяется отличием T от эталонного шага (2.0 с) и конечной амплитудой.",
        "Историческая пометка: первые маятниковые часы Гюйгенса относятся к концу 1656 г.; в 1650 г. доступны только как экспериментальная альтернативная ветвь."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world) => _pendulum.ValidateDomain(pSi, world);

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        var baseRun = _pendulum.Simulate(request, pSi, world, envRng);
        double period = baseRun.TrueOutputsSi["period"];
        double targetPeriod = ParamHelper.Get(pSi, "target_period", 2.0);
        double cycles = ParamHelper.Get(pSi, "target_cycles", 100.0);
        double gearRatio = ParamHelper.Get(pSi, "gear_ratio", 1.0);

        double indicatedPeriod = period * gearRatio;
        double driftPerCycle = indicatedPeriod - targetPeriod;
        double accumulatedDrift = driftPerCycle * cycles;

        var outputs = new Dictionary<string, double>(baseRun.TrueOutputsSi)
        {
            ["clock_drift_total"] = accumulatedDrift,
            ["drift_per_cycle"] = driftPerCycle,
            ["rate_error_ppm"] = (driftPerCycle / targetPeriod) * 1e6
        };

        return baseRun with
        {
            PhysicalModelId = ModelId,
            TrueOutputsSi = outputs,
            DomainNotes = Assumptions
        };
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world) =>
        _pendulum.ComputeVisualFrame(simTimeSeconds, pSi, world) with { ExperimentCode = ExperimentCode };
}
