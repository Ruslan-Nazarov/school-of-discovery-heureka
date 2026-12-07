using System;
using System.Collections.Generic;
using Discovery.Domain;
using Discovery.Domain.Models;
using Discovery.Domain.Random;
using Discovery.Physics.Solvers;

namespace Discovery.Physics.Models.Experiments;

public sealed class HookesLawSpringModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E15";
    public string ModelId => "hookes_law_spring_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Линейная упругость Гука F = k·x действует только до предела упругости x_limit.",
        "Превышение предела упругости вызывает нелинейную пластическую деформацию."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double k = ParamHelper.Get(pSi, "spring_constant", 25.0);
        double f = ParamHelper.Get(pSi, "applied_force", 5.0);
        double xLimit = ParamHelper.Get(pSi, "elastic_limit", 0.35);
        if (k <= 0.1 || xLimit <= 0.01 || Math.Abs(f) > k * xLimit * 3.0)
            throw new ModelOutOfDomainException("Нагрузка или жёсткость пружины приводят к разрушению/выходу за допуск.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double k = ParamHelper.Get(pSi, "spring_constant", 25.0);
        double f = ParamHelper.Get(pSi, "applied_force", 5.0);
        double xLimit = ParamHelper.Get(pSi, "elastic_limit", 0.35);

        double xIdeal = f / k;
        bool beyondElastic = Math.Abs(xIdeal) > xLimit;
        double xActual = beyondElastic
            ? Math.Sign(xIdeal) * (xLimit + (Math.Abs(xIdeal) - xLimit) * 1.45 + 0.8 * Math.Pow(Math.Abs(xIdeal) - xLimit, 2))
            : xIdeal;

        var notes = new List<string>(Assumptions);
        if (beyondElastic)
            notes.Add($"ВНИМАНИЕ: удлинение превысило предел упругости {xLimit:F3} м — линейный закон Гука нарушен.");

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["extension"] = xActual,
                ["applied_force"] = f,
                ["within_elastic_limit"] = beyondElastic ? 0.0 : 1.0,
                ["elastic_energy"] = beyondElastic ? 0.5 * k * xLimit * xLimit : 0.5 * k * xActual * xActual
            },
            [new PhysicalTimeSeriesPoint(0, f, xActual, 0.5 * k * xActual * xActual)],
            [new PhysicalEventMarker(0.1, beyondElastic ? "plastic_yield" : "elastic_equilibrium", xActual,
                beyondElastic ? "Пластическая деформация!" : $"Удлинение x = {xActual:F4} м")],
            0.0, notes);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double k = Math.Max(0.1, ParamHelper.Get(pSi, "spring_constant", 25.0));
        double f = ParamHelper.Get(pSi, "applied_force", 5.0);
        double xEq = f / k;
        double x = xEq * (1.0 - Math.Exp(-3.0 * simTimeSeconds) * Math.Cos(8.0 * simTimeSeconds));
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, x, f, 0, x, Math.Clamp(x / 0.4, 0, 1), 0, 0, f, 293.15, false);
    }
}

public sealed class SpringOscillatorModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E16";
    public string ModelId => "spring_oscillator_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Гармонический осциллятор с эффективной массой m_eff = m + m_spring/3 и затуханием b.",
        "Для идеальной невесомой пружины без затухания T = 2π·√(m/k)."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double m = ParamHelper.Get(pSi, "mass", 0.5);
        double k = ParamHelper.Get(pSi, "spring_constant", 20.0);
        double x0 = ParamHelper.Get(pSi, "initial_displacement", 0.08);
        double b = ParamHelper.Get(pSi, "damping", 0.0);
        if (m <= 0.005 || k <= 0.1 || Math.Abs(x0) < 0.002 || b < 0)
            throw new ModelOutOfDomainException("Масса, жёсткость или амплитуда пружинного маятника вне области.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double m = ParamHelper.Get(pSi, "mass", 0.5);
        double k = ParamHelper.Get(pSi, "spring_constant", 20.0);
        double springMass = Math.Max(0.0, ParamHelper.Get(pSi, "spring_mass", 0.0));
        double b = Math.Max(0.0, ParamHelper.Get(pSi, "damping", 0.0));
        double x0 = ParamHelper.Get(pSi, "initial_displacement", 0.08);
        double mEff = m + springMass / 3.0;

        double p0 = 2.0 * Math.PI * Math.Sqrt(mEff / k);
        double step = Math.Min(0.001, p0 / 400.0);
        double x = x0, v = 0.0, t = 0.0;
        var crossings = new List<double>();
        var traj = new List<PhysicalTimeSeriesPoint>();
        int steps = (int)Math.Ceiling((request.CyclesPerMeasurement + 2.5) * p0 / step);
        int sampleEvery = Math.Max(1, steps / 200);

        for (int i = 0; i < steps; i++)
        {
            if (i % sampleEvery == 0)
                traj.Add(new PhysicalTimeSeriesPoint(t, x, v, 0.5 * mEff * v * v + 0.5 * k * x * x));
            double oldX = x;
            (x, v) = OdeIntegrators.StepRk4(t, x, v, step, (_, pos, vel) => (vel, -(k / mEff) * pos - (b / mEff) * vel));
            if (oldX > 0 && x <= 0 && v < 0)
            {
                double frac = oldX / (oldX - x);
                crossings.Add(t + step * frac);
                if (crossings.Count >= request.CyclesPerMeasurement + 1) break;
            }
            t += step;
        }

        if (crossings.Count < 2)
            throw new ModelOutOfDomainException("Осциллятор затух до завершения периода.");

        int cyc = crossings.Count - 1;
        double period = (crossings[^1] - crossings[0]) / cyc;

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["period"] = period,
                ["mass"] = m,
                ["effective_mass"] = mEff,
                ["spring_constant"] = k
            },
            traj,
            [new PhysicalEventMarker(period, "oscillation_cycle", period, $"Период T = {period:F4} с")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double m = Math.Max(0.01, ParamHelper.Get(pSi, "mass", 0.5));
        double k = Math.Max(0.1, ParamHelper.Get(pSi, "spring_constant", 20.0));
        double x0 = ParamHelper.Get(pSi, "initial_displacement", 0.08);
        double b = Math.Max(0.0, ParamHelper.Get(pSi, "damping", 0.0));
        double omega = Math.Sqrt(k / m);
        double x = x0 * Math.Exp(-0.5 * b * simTimeSeconds / m) * Math.Cos(omega * simTimeSeconds);
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, x, k, 0, 2 * Math.PI / omega, Math.Clamp(x / Math.Max(Math.Abs(x0), 0.01), -1, 1), -omega * x0 * Math.Sin(omega * simTimeSeconds), -(k / m) * x, -k * x, 293.15, false);
    }
}

public sealed class ElectricCircuitModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E17";
    public string ModelId => "dc_ohmic_circuit_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Омические резисторы в линейной цепи постоянного тока: I = V / R_eq, законы Кирхгофа.",
        "Без источника напряжения (V = 0) ток строго равен нулю."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double v = ParamHelper.Get(pSi, "voltage", 6.0);
        double r1 = ParamHelper.Get(pSi, "resistance_1", 10.0);
        double r2 = ParamHelper.Get(pSi, "resistance_2", 10.0);
        if (v < 0 || v > 1000 || r1 <= 0.01 || r2 <= 0.01)
            throw new ModelOutOfDomainException("Напряжение (0..1000 В) или сопротивление (<= 0.01 Ом) вне области.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double v = ParamHelper.Get(pSi, "voltage", 6.0);
        double r1 = ParamHelper.Get(pSi, "resistance_1", 10.0);
        double r2 = ParamHelper.Get(pSi, "resistance_2", 10.0);
        int topology = (int)Math.Round(ParamHelper.Get(pSi, "topology", 0.0)); // 0=single R1, 1=series, 2=parallel
        double alphaTemp = ParamHelper.Get(pSi, "temp_coeff", 0.0);
        double deltaT = ParamHelper.Get(pSi, "temp_rise", 0.0);

        double r1Eff = r1 * (1.0 + alphaTemp * deltaT);
        double r2Eff = r2 * (1.0 + alphaTemp * deltaT);
        double rEq = topology switch
        {
            1 => r1Eff + r2Eff,
            2 => (r1Eff * r2Eff) / (r1Eff + r2Eff),
            _ => r1Eff
        };

        double currentTotal = v == 0.0 ? 0.0 : v / rEq;
        double iBranch1 = topology == 2 ? (v == 0.0 ? 0.0 : v / r1Eff) : currentTotal;
        double iBranch2 = topology == 2 ? (v == 0.0 ? 0.0 : v / r2Eff) : (topology == 1 ? currentTotal : 0.0);
        double power = v * currentTotal;

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["current"] = currentTotal,
                ["branch_current_1"] = iBranch1,
                ["branch_current_2"] = iBranch2,
                ["equivalent_resistance"] = rEq,
                ["power"] = power,
                ["voltage"] = v
            },
            [new PhysicalTimeSeriesPoint(0, v, currentTotal, power)],
            [new PhysicalEventMarker(0.05, "circuit_steady_state", currentTotal, $"I = {currentTotal:F4} А, P = {power:F3} Вт")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double v = ParamHelper.Get(pSi, "voltage", 6.0);
        double r1 = Math.Max(0.1, ParamHelper.Get(pSi, "resistance_1", 10.0));
        double current = v / r1;
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, current, v, 0, current, Math.Clamp(current / 3.0, 0, 1), current, 0, v * current, 293.15 + v * current * 0.5, false);
    }
}

public sealed class CalorimetryModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E18";
    public string ModelId => "calorimetry_specific_heat_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Приближение без фазовых переходов: Q_полезное = (m·c + C_сосуда)·ΔT.",
        "Потери тепла в окружающую среду заданы явно долей loss_fraction."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double m = ParamHelper.Get(pSi, "mass", 0.5);
        double c = ParamHelper.Get(pSi, "specific_heat", 4184.0);
        double q = ParamHelper.Get(pSi, "heat_input", 10000.0);
        double t0 = ParamHelper.Get(pSi, "initial_temp", 293.15);
        double loss = ParamHelper.Get(pSi, "loss_fraction", 0.05);
        if (m <= 0 || c <= 10 || q < 0 || t0 <= 10 || loss < 0 || loss >= 0.95)
            throw new ModelOutOfDomainException("Параметры калориметрии вне области применимости.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double m = ParamHelper.Get(pSi, "mass", 0.5);
        double c = ParamHelper.Get(pSi, "specific_heat", 4184.0);
        double q = ParamHelper.Get(pSi, "heat_input", 10000.0);
        double cVessel = Math.Max(0.0, ParamHelper.Get(pSi, "vessel_heat_capacity", 80.0));
        double loss = ParamHelper.Get(pSi, "loss_fraction", 0.05);
        double t0 = ParamHelper.Get(pSi, "initial_temp", 293.15);

        double qEff = q * (1.0 - loss);
        double deltaT = qEff / (m * c + cVessel);
        double tFinal = t0 + deltaT;

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["delta_temperature"] = deltaT,
                ["final_temperature"] = tFinal,
                ["effective_heat"] = qEff,
                ["apparent_specific_heat"] = q / Math.Max(m * deltaT, 1e-9)
            },
            [new PhysicalTimeSeriesPoint(0, t0, 0, 0), new PhysicalTimeSeriesPoint(10, tFinal, deltaT, qEff)],
            [new PhysicalEventMarker(10.0, "thermal_equilibrium", tFinal, $"ΔT = +{deltaT:F2} К")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double m = Math.Max(0.05, ParamHelper.Get(pSi, "mass", 0.5));
        double c = Math.Max(100, ParamHelper.Get(pSi, "specific_heat", 4184.0));
        double q = ParamHelper.Get(pSi, "heat_input", 10000.0);
        double t0 = ParamHelper.Get(pSi, "initial_temp", 293.15);
        double frac = Math.Clamp(simTimeSeconds / 6.0, 0, 1);
        double temp = t0 + frac * (q / (m * c));
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, frac, temp - t0, 0, temp - 273.15, frac, 0, 0, q, temp, false);
    }
}

public sealed class JouleHeatEquivalentModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E19";
    public string ModelId => "joule_mechanical_heat_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Механическая работа опускания грузов W = N·M·g·H преобразуется в теплоту жидкости и калориметра.",
        "Исторический контекст: опыты Джоуля 1840-х годов требуют учёта теплоёмкости сосуда и тепловых потерь."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double M = ParamHelper.Get(pSi, "paddle_mass", 10.0);
        double H = ParamHelper.Get(pSi, "drop_height", 1.5);
        double N = ParamHelper.Get(pSi, "drop_count", 20.0);
        double mw = ParamHelper.Get(pSi, "water_mass", 1.0);
        if (M <= 0 || H <= 0.05 || N < 1 || mw <= 0.05)
            throw new ModelOutOfDomainException("Параметры установки Джоуля вне области применимости.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double M = ParamHelper.Get(pSi, "paddle_mass", 10.0);
        double H = ParamHelper.Get(pSi, "drop_height", 1.5);
        double N = ParamHelper.Get(pSi, "drop_count", 20.0);
        double mw = ParamHelper.Get(pSi, "water_mass", 1.0);
        double cCal = Math.Max(0.0, ParamHelper.Get(pSi, "calorimeter_heat_capacity", 250.0));
        double loss = Math.Clamp(ParamHelper.Get(pSi, "loss_fraction", 0.06), 0.0, 0.5);
        double g = ParamHelper.GetGravity(pSi, world);

        double workJ = N * M * g * H;
        double qEffJ = workJ * (1.0 - loss);
        double deltaT = qEffJ / (mw * 4184.0 + cCal);
        double calories = qEffJ / 4.184;

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["mechanical_work"] = workJ,
                ["delta_temperature"] = deltaT,
                ["heat_calories"] = calories,
                ["joule_equivalent"] = workJ / Math.Max(calories, 1e-9)
            },
            [new PhysicalTimeSeriesPoint(0, 0, 293.15, 0), new PhysicalTimeSeriesPoint(N, workJ, 293.15 + deltaT, workJ)],
            [new PhysicalEventMarker(N * 0.5, "paddle_work_completed", deltaT, $"W = {workJ:F1} Дж → ΔT = {deltaT:F3} К")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double M = ParamHelper.Get(pSi, "paddle_mass", 10.0);
        double H = ParamHelper.Get(pSi, "drop_height", 1.5);
        double N = ParamHelper.Get(pSi, "drop_count", 20.0);
        double mw = Math.Max(0.1, ParamHelper.Get(pSi, "water_mass", 1.0));
        double g = ParamHelper.GetGravity(pSi, world);
        double prog = Math.Clamp(simTimeSeconds / 8.0, 0, 1);
        double work = prog * N * M * g * H;
        double dT = work / (mw * 4184.0 + 250.0);
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, simTimeSeconds * 3.5, H * (1.0 - (simTimeSeconds % 2.0) / 2.0), dT, 0, dT, prog, 0, 0, work, 293.15 + dT, false);
    }
}
