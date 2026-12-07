using System;
using System.Collections.Generic;
using Discovery.Domain;
using Discovery.Domain.Models;
using Discovery.Domain.Random;
using Discovery.Physics.Solvers;

namespace Discovery.Physics.Models.Experiments;

public sealed class BrownianMotion2DModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E20";
    public string ModelId => "brownian_2d_diffusion_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Двумерное стохастическое блуждание Δx, Δy ~ Normal(0, √(2·D·Δt)), ансамблевый MSD ≈ 4·D·t.",
        "Молекулярно-кинетическое объяснение Эйнштейна/Смолуховского (1905–1906) отделено от знаний 1900 г."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double D = ParamHelper.Get(pSi, "diffusion_coeff", 1.0e-12);
        double dur = ParamHelper.Get(pSi, "duration", 10.0);
        double dt = ParamHelper.Get(pSi, "step_dt", 0.05);
        double n = ParamHelper.Get(pSi, "ensemble_particles", 80.0);
        if (D <= 0 || dur <= 0 || dt <= 0 || dt > dur || n < 1 || n > 2000)
            throw new ModelOutOfDomainException("Параметры броуновской диффузии вне допустимой области.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double D = ParamHelper.Get(pSi, "diffusion_coeff", 1.0e-12);
        double dur = ParamHelper.Get(pSi, "duration", 10.0);
        double dt = ParamHelper.Get(pSi, "step_dt", 0.05);
        int particles = (int)Math.Round(ParamHelper.Get(pSi, "ensemble_particles", 80.0));

        int steps = Math.Max(1, (int)Math.Round(dur / dt));
        double sigmaStep = Math.Sqrt(2.0 * D * dt);
        double sumR2 = 0.0;
        var traj = new List<PhysicalTimeSeriesPoint>();

        for (int p = 0; p < particles; p++)
        {
            double x = 0.0, y = 0.0;
            for (int s = 0; s < steps; s++)
            {
                x += envRng.NextGaussian(0.0, sigmaStep);
                y += envRng.NextGaussian(0.0, sigmaStep);
                if (p == 0 && (s % Math.Max(1, steps / 120) == 0))
                    traj.Add(new PhysicalTimeSeriesPoint((s + 1) * dt, x, y, x * x + y * y));
            }
            sumR2 += x * x + y * y;
        }

        double msd = sumR2 / particles;
        double theoreticalMsd = 4.0 * D * dur;

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["msd"] = msd,
                ["theoretical_msd"] = theoreticalMsd,
                ["duration"] = dur,
                ["estimated_D"] = msd / (4.0 * dur)
            },
            traj,
            [new PhysicalEventMarker(dur, "brownian_ensemble_done", msd, $"MSD = {msd:E3} м² (N={particles})")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double D = Math.Max(1e-14, ParamHelper.Get(pSi, "diffusion_coeff", 1e-12));
        double scale = Math.Sqrt(D * 1e12);
        int tick = (int)(simTimeSeconds * 12);
        var rng = new Pcg32Rng((ulong)(1000 + tick), 77UL);
        var pts = new List<(double X, double Y)>();
        for (int i = 0; i < 24; i++)
        {
            double angle = (i * 0.6180339887 * 2 * Math.PI) + simTimeSeconds * 0.4;
            double r = 0.15 + 0.55 * ((i % 5) / 5.0) + 0.08 * scale * rng.NextGaussian();
            pts.Add((Math.Clamp(r * Math.Cos(angle), -0.9, 0.9), Math.Clamp(r * Math.Sin(angle), -0.9, 0.9)));
        }
        double msdEst = 4.0 * D * Math.Max(0.1, simTimeSeconds % 20.0);
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, pts[0].X, pts[0].Y, 0, msdEst * 1e12, Math.Clamp(msdEst * 1e12 / 80.0, 0, 1), 0, 0, 0, 293.15, false, pts);
    }
}

public sealed class NewtonsCoolingModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E21";
    public string ModelId => "newtons_cooling_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Закон охлаждения Ньютона dT/dt = -k·(T - T_env) при малом перепаде температур и постоянной конвекции."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double t0 = ParamHelper.Get(pSi, "initial_temp", 353.15);
        double tEnv = ParamHelper.Get(pSi, "ambient_temp", 293.15);
        double k = ParamHelper.Get(pSi, "cooling_coeff", 0.015);
        double elapsed = ParamHelper.Get(pSi, "elapsed_time", 60.0);
        if (t0 <= 10 || tEnv <= 10 || k <= 0 || k > 2.0 || elapsed < 0 || elapsed > 50000)
            throw new ModelOutOfDomainException("Параметры охлаждения вне допустимой области.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double t0 = ParamHelper.Get(pSi, "initial_temp", 353.15);
        double tEnv = ParamHelper.Get(pSi, "ambient_temp", 293.15);
        double k = ParamHelper.Get(pSi, "cooling_coeff", 0.015);
        double elapsed = ParamHelper.Get(pSi, "elapsed_time", 60.0);

        double T = t0;
        double dt = Math.Min(0.1, Math.Max(0.005, elapsed / 500.0));
        int steps = Math.Max(0, (int)Math.Round(elapsed / dt));
        var traj = new List<PhysicalTimeSeriesPoint>();
        for (int i = 0; i < steps; i++)
        {
            if (i % Math.Max(1, steps / 120) == 0)
                traj.Add(new PhysicalTimeSeriesPoint(i * dt, T, T - tEnv, 0));
            T = OdeIntegrators.StepRk4Scalar(i * dt, T, dt, (_, temp) => -k * (temp - tEnv));
        }

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["temperature"] = T,
                ["excess_temperature"] = T - tEnv,
                ["elapsed_time"] = elapsed
            },
            traj,
            [new PhysicalEventMarker(elapsed, "temperature_sampled", T, $"T({elapsed:F0}с) = {T - 273.15:F2} °C")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double t0 = ParamHelper.Get(pSi, "initial_temp", 353.15);
        double tEnv = ParamHelper.Get(pSi, "ambient_temp", 293.15);
        double k = ParamHelper.Get(pSi, "cooling_coeff", 0.015);
        double t = simTimeSeconds * 8.0;
        double temp = tEnv + (t0 - tEnv) * Math.Exp(-k * t);
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, temp - tEnv, t, 0, temp - 273.15, Math.Clamp((temp - tEnv) / Math.Max(t0 - tEnv, 1.0), 0, 1), 0, 0, 0, temp, false);
    }
}

public sealed class PhotometryInverseSquareModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E22";
    public string ModelId => "photometry_inverse_square_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Точечный изотропный источник света: освещённость E = I·cos(φ) / r².",
        "При малых расстояниях, сопоставимых с размерами нити/свечи, точечная модель нарушается."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double I0 = ParamHelper.Get(pSi, "luminous_intensity", 100.0);
        double r = ParamHelper.Get(pSi, "distance", 1.0);
        double tilt = ParamHelper.Get(pSi, "tilt_angle", 0.0);
        if (I0 <= 0 || r <= 0.05 || r > 50 || Math.Abs(tilt) >= Math.PI * 0.495)
            throw new ModelOutOfDomainException("Расстояние (<0.05 м) или угол датчика вне области применимости точечного источника.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double I0 = ParamHelper.Get(pSi, "luminous_intensity", 100.0);
        double r = ParamHelper.Get(pSi, "distance", 1.0);
        double tilt = ParamHelper.Get(pSi, "tilt_angle", 0.0);

        double illum = I0 * Math.Cos(tilt) / (r * r);
        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["illuminance"] = illum,
                ["distance"] = r,
                ["intensity"] = I0
            },
            [new PhysicalTimeSeriesPoint(0, r, illum, 0)],
            [new PhysicalEventMarker(0.05, "photometer_read", illum, $"E = {illum:F2} лк")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double I0 = ParamHelper.Get(pSi, "luminous_intensity", 100.0);
        double r = Math.Max(0.1, ParamHelper.Get(pSi, "distance", 1.0));
        double e = I0 / (r * r);
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, r, e, 0, e, Math.Clamp(e / 400.0, 0, 1), 0, 0, e, 293.15, false);
    }
}

public sealed class SyntheticDiscriminationModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E23";
    public string ModelId => "synthetic_snr_discrimination_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Прозрачно обозначенная синтетическая физическая модель с контролируемым отношением сигнал/шум.",
        "Цель — различение конкурирующих функциональных форм и честное признание Inconclusive при низком SNR."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double x = ParamHelper.Get(pSi, "input_x", 2.0);
        if (x < 0.05 || x > 50.0)
            throw new ModelOutOfDomainException("Параметр x вне диапазона 0.05..50.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double x = ParamHelper.Get(pSi, "input_x", 2.0);
        int regime = (int)Math.Round(world.HiddenParameters.GetValueOrDefault("e23_regime", 0.0));
        double a = world.HiddenParameters.GetValueOrDefault("e23_a", 12.0);
        double b = world.HiddenParameters.GetValueOrDefault("e23_b", 3.5);

        double y = regime switch
        {
            1 => 0.35 * a * Math.Sqrt(x),
            2 => a * (1.0 - Math.Exp(-x / Math.Max(b, 0.2))),
            _ => (a * x) / (b + x) // saturating hyperbolic response
        };

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double> { ["response_y"] = y, ["input_x"] = x },
            [new PhysicalTimeSeriesPoint(0, x, y, 0)],
            [new PhysicalEventMarker(0.05, "synthetic_sample", y, $"y({x:F2}) = {y:F3}")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double x = ParamHelper.Get(pSi, "input_x", 2.0);
        double a = world.HiddenParameters.GetValueOrDefault("e23_a", 12.0);
        double b = world.HiddenParameters.GetValueOrDefault("e23_b", 3.5);
        double y = (a * x) / (b + x);
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, x, y, 0, y, Math.Clamp(y / a, 0, 1), 0, 0, 0, 293.15, false);
    }
}

public sealed class BlindCalibrationProcessModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E24";
    public string ModelId => "blind_cross_calibration_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Скрытый эталонный процесс, измеряемый двумя приборами с различными профилями ошибок (смещение/дрейф vs случайный шум).",
        "Агент обязан выявить воспроизводимый систематический сдвиг с помощью кросс-калибровки."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double x = ParamHelper.Get(pSi, "length", 1.0);
        if (x < 0.2 || x > 3.0)
            throw new ModelOutOfDomainException("Длина установки должна быть в пределах 0.2..3.0 м.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double L = ParamHelper.Get(pSi, "length", 1.0);
        double g = ParamHelper.GetGravity(pSi, world);
        double tTrue = 2.0 * Math.PI * Math.Sqrt(L / g);

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double> { ["period"] = tTrue, ["length"] = L },
            [new PhysicalTimeSeriesPoint(0, L, tTrue, 0)],
            [new PhysicalEventMarker(tTrue, "blind_process_sampled", tTrue, $"Истинный сигнал T = {tTrue:F4} с")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double L = Math.Clamp(ParamHelper.Get(pSi, "length", 1.0), 0.2, 3.0);
        double g = ParamHelper.GetGravity(pSi, world);
        double T = 2.0 * Math.PI * Math.Sqrt(L / g);
        double omega = 2.0 * Math.PI / T;
        double theta = 0.08 * Math.Cos(omega * simTimeSeconds);
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, theta, L * Math.Sin(theta), L * Math.Cos(theta), 0, T, Math.Sin(omega * simTimeSeconds), 0, 0, 0, 293.15, Math.Abs(theta) < 0.005);
    }
}
