using System;
using System.Collections.Generic;
using Discovery.Domain;
using Discovery.Domain.Models;
using Discovery.Domain.Random;
using Discovery.Physics.Solvers;

namespace Discovery.Physics.Models.Experiments;

public sealed class NonlinearPendulumModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E01";
    public string ModelId => "nonlinear_pendulum_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Точечный груз на невесомом нерастяжимом подвесе (опционально поправка массивного шара I=2/5 mr²).",
        "Однородное поле тяжести g и линейное вязкое затухание -b·ω.",
        "Нелинейное уравнение d²θ/dt² = -(g/L)·sin(θ) - b·ω интегрируется методом RK4."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double L = ParamHelper.Get(pSi, "length", 1.0);
        double m = ParamHelper.Get(pSi, "mass", 0.5);
        double theta0 = ParamHelper.Get(pSi, "angle", 5.0 * Math.PI / 180.0);
        double b = ParamHelper.Get(pSi, "damping", 0.0);
        double g = ParamHelper.GetGravity(pSi, world);

        if (L <= 0.02 || L > 20.0)
            throw new ModelOutOfDomainException($"Длина маятника L={L:F3} м вне допустимой области (0.02..20 м).");
        if (m <= 0.0 || m > 200.0)
            throw new ModelOutOfDomainException($"Масса груза m={m:F3} кг вне допустимой области.");
        if (theta0 <= 0.0 || theta0 >= Math.PI * 175.0 / 180.0)
            throw new ModelOutOfDomainException($"Начальный угол θ0={theta0 * 180.0 / Math.PI:F2}° вне допустимой области (0..175°).");
        if (b < 0.0 || b > 5.0)
            throw new ModelOutOfDomainException($"Коэффициент затухания b={b:F3} 1/с вне допустимой области.");
        if (g <= 0.05 || g > 100.0)
            throw new ModelOutOfDomainException($"Ускорение g={g:F3} м/с² вне допустимой области.");
    }

    public PhysicalTruthRunResult Simulate(
        ExperimentSetupRequest request,
        IReadOnlyDictionary<string, double> pSi,
        WorldConfig world,
        Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);

        double L = ParamHelper.Get(pSi, "length", 1.0);
        double m = ParamHelper.Get(pSi, "mass", 0.5);
        double theta0 = ParamHelper.Get(pSi, "angle", 5.0 * Math.PI / 180.0);
        double b = ParamHelper.Get(pSi, "damping", 0.0);
        double g = ParamHelper.GetGravity(pSi, world);
        bool compound = ParamHelper.Get(pSi, "use_compound_pendulum", 0.0) > 0.5;
        double bobRadius = ParamHelper.Get(pSi, "bob_radius", 0.03);
        double effectiveLength = compound ? L + (2.0 * bobRadius * bobRadius) / (5.0 * L) : L;

        double p0 = 2.0 * Math.PI * Math.Sqrt(effectiveLength / g);
        double reqStep = request.IntegrationStepSeconds > 0 ? request.IntegrationStepSeconds : 0.001;
        double step = Math.Min(reqStep, p0 / 40.0);

        double theta = theta0;
        double omega = 0.0;
        double elapsed = 0.0;
        int targetCycles = Math.Max(1, request.CyclesPerMeasurement);
        double maxSimTime = Math.Max(request.TimeHorizonSeconds, (targetCycles + 2.5) * p0);
        int maxSteps = Math.Min(4_000_000, (int)Math.Ceiling(maxSimTime / step) + 10);

        double e0 = m * g * effectiveLength * (1.0 - Math.Cos(theta0));
        double maxSpeed = 0.0;
        double maxAngleAfterOneCycle = 0.0;
        var crossings = new List<double>();
        var events = new List<PhysicalEventMarker>();
        var trajectory = new List<PhysicalTimeSeriesPoint>();
        int sampleEvery = Math.Max(1, maxSteps / 240);

        for (int i = 0; i < maxSteps; i++)
        {
            if (i % sampleEvery == 0)
            {
                double energy = 0.5 * m * effectiveLength * effectiveLength * omega * omega +
                                m * g * effectiveLength * (1.0 - Math.Cos(theta));
                trajectory.Add(new PhysicalTimeSeriesPoint(elapsed, theta, omega, energy));
            }

            double oldTheta = theta;
            double oldOmega = omega;
            (theta, omega) = OdeIntegrators.StepRk4(
                elapsed, theta, omega, step,
                (_, th, om) => (om, -(g / effectiveLength) * Math.Sin(th) - b * om));

            double speed = Math.Abs(omega) * effectiveLength;
            if (speed > maxSpeed) maxSpeed = speed;

            if (oldTheta > 0.0 && theta <= 0.0 && omega < 0.0)
            {
                // Cubic Hermite root refinement for O(h^4) zero-crossing accuracy
                double u = oldTheta / (oldTheta - theta);
                for (int it = 0; it < 3; it++)
                {
                    double u2 = u * u, u3 = u2 * u;
                    double h00 = 2 * u3 - 3 * u2 + 1;
                    double h10 = u3 - 2 * u2 + u;
                    double h01 = -2 * u3 + 3 * u2;
                    double h11 = u3 - u2;
                    double f = h00 * oldTheta + h10 * step * oldOmega + h01 * theta + h11 * step * omega;

                    double dh00 = 6 * u2 - 6 * u;
                    double dh10 = 3 * u2 - 4 * u + 1;
                    double dh01 = -6 * u2 + 6 * u;
                    double dh11 = 3 * u2 - 2 * u;
                    double df = dh00 * oldTheta + dh10 * step * oldOmega + dh01 * theta + dh11 * step * omega;
                    if (Math.Abs(df) > 1e-12) u = Math.Clamp(u - f / df, 0.0, 1.0);
                }
                double tCross = elapsed + step * u;
                crossings.Add(tCross);
                events.Add(new PhysicalEventMarker(tCross, "pendulum_center_crossing", Math.Abs(omega),
                    $"Прохождение равновесия #{crossings.Count}"));
                if (crossings.Count >= targetCycles + 1)
                {
                    elapsed += step;
                    break;
                }
            }

            if (crossings.Count >= 1 && Math.Abs(theta) > maxAngleAfterOneCycle && omega * (theta > 0 ? 1 : -1) <= 0)
            {
                maxAngleAfterOneCycle = Math.Max(maxAngleAfterOneCycle, Math.Abs(theta));
            }

            elapsed += step;
            if (Math.Abs(theta) < 1e-4 && Math.Abs(omega) < 1e-4 && elapsed > p0)
            {
                events.Add(new PhysicalEventMarker(elapsed, "amplitude_cutoff", Math.Abs(theta),
                    "Амплитуда упала ниже порога наблюдения"));
                break;
            }
        }

        if (crossings.Count < 2)
        {
            throw new ModelOutOfDomainException("Маятник не совершил достаточного числа колебаний при данном затухании/времени.");
        }

        int measuredCycles = Math.Min(targetCycles, crossings.Count - 1);
        double intervalDuration = crossings[measuredCycles] - crossings[0];
        double period = intervalDuration / measuredCycles;

        double eEnd = 0.5 * m * effectiveLength * effectiveLength * omega * omega +
                      m * g * effectiveLength * (1.0 - Math.Cos(theta));
        double relEnergyError = Math.Abs(eEnd - e0) / Math.Max(e0, 1e-12);
        double finalAmplitudeEnvelope = theta0 * Math.Exp(-0.5 * b * elapsed);

        var notes = new List<string>();
        if (compound)
            notes.Add($"Включена модель массивного шара (r={bobRadius:F3} м): L_eff={effectiveLength:F5} м.");
        if (theta0 * 180.0 / Math.PI > 15.0)
            notes.Add("Большая начальная амплитуда (>15°): приближение малых углов занижает период.");
        if (b > 0.0)
            notes.Add($"Вязкое затухание b={b:F4} 1/с уменьшает амплитуду.");

        var outputs = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["period"] = period,
            ["interval_duration"] = intervalDuration,
            ["cycles_observed"] = measuredCycles,
            ["angular_position"] = theta,
            ["amplitude_deg"] = theta0 * 180.0 / Math.PI,
            ["amplitude_final_deg"] = finalAmplitudeEnvelope * 180.0 / Math.PI,
            ["max_speed"] = maxSpeed,
            ["energy_drift_rel"] = relEnergyError
        };

        return new PhysicalTruthRunResult(request.RunId, ModelId, ModelVersion, outputs, trajectory, events, relEnergyError, notes);
    }

    public VisualApparatusState ComputeVisualFrame(
        double simTimeSeconds,
        IReadOnlyDictionary<string, double> pSi,
        WorldConfig world)
    {
        double L = Math.Clamp(ParamHelper.Get(pSi, "length", 1.0), 0.1, 10.0);
        double theta0 = Math.Clamp(ParamHelper.Get(pSi, "angle", 5.0 * Math.PI / 180.0), 0.001, Math.PI * 0.9);
        double b = Math.Max(0.0, ParamHelper.Get(pSi, "damping", 0.0));
        double g = ParamHelper.GetGravity(pSi, world);

        // Accurate nonlinear period approximation (AGM / elliptic 4th-order) for instant smooth visual scrub
        double sinHalf = Math.Sin(0.5 * theta0);
        double k2 = sinHalf * sinHalf;
        double period = 2.0 * Math.PI * Math.Sqrt(L / g) * (1.0 + 0.25 * k2 + (9.0 / 64.0) * k2 * k2);
        double omegaNat = 2.0 * Math.PI / period;
        double envelope = Math.Exp(-0.5 * b * simTimeSeconds);
        double theta = theta0 * envelope * Math.Cos(omegaNat * simTimeSeconds);
        double omega = -theta0 * envelope * (omegaNat * Math.Sin(omegaNat * simTimeSeconds) + 0.5 * b * Math.Cos(omegaNat * simTimeSeconds));
        bool crossing = Math.Abs(Math.Cos(omegaNat * simTimeSeconds)) < 0.04;

        return new VisualApparatusState(
            simTimeSeconds,
            ExperimentCode,
            PrimaryAngleRad: theta,
            PrimaryPosition: L * Math.Sin(theta),
            SecondaryPosition: L * Math.Cos(theta),
            SecondaryAngleRad: 0.0,
            GaugeReading: period,
            GaugeNormalized: Math.Clamp(theta / Math.Max(theta0, 0.01), -1.0, 1.0),
            Velocity: L * omega,
            Acceleration: -g * Math.Sin(theta),
            ForceVector: -g * Math.Sin(theta),
            TemperatureK: 293.15,
            IsCollidingOrTicking: crossing,
            ExtraChannels: new Dictionary<string, double>
            {
                ["length"] = L,
                ["period"] = period,
                ["amplitude_rad"] = theta0 * envelope
            });
    }
}

public sealed class InclinedPlaneModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E02";
    public string ModelId => "inclined_plane_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Однородный твёрдый шар (I = 2/5 m·r²) без проскальзывания при условии μ_s ≥ (2/7) tan(α): a = (5/7)·g·sin(α).",
        "При отключённом качении (скольжение): a = g·(sin(α) - μ·cos(α)); без трения a = g·sin(α)."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double alpha = ParamHelper.Get(pSi, "angle", 15.0 * Math.PI / 180.0);
        double d = ParamHelper.Get(pSi, "distance", 1.5);
        double m = ParamHelper.Get(pSi, "mass", 0.3);
        double r = ParamHelper.Get(pSi, "radius", 0.03);
        double mu = ParamHelper.Get(pSi, "mu_friction", 0.25);
        if (alpha <= 0.005 || alpha >= Math.PI * 85.0 / 180.0)
            throw new ModelOutOfDomainException("Угол наклона должен быть в пределах 0.3°..85°.");
        if (d <= 0.02 || d > 50.0)
            throw new ModelOutOfDomainException("Длина спуска должна быть в пределах 0.02..50 м.");
        if (m <= 0.0 || r <= 0.0 || mu < 0.0)
            throw new ModelOutOfDomainException("Масса, радиус должны быть > 0, коэффициент трения >= 0.");
    }

    public PhysicalTruthRunResult Simulate(
        ExperimentSetupRequest request,
        IReadOnlyDictionary<string, double> pSi,
        WorldConfig world,
        Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double alpha = ParamHelper.Get(pSi, "angle", 15.0 * Math.PI / 180.0);
        double d = ParamHelper.Get(pSi, "distance", 1.5);
        double m = ParamHelper.Get(pSi, "mass", 0.3);
        double r = ParamHelper.Get(pSi, "radius", 0.03);
        double mu = ParamHelper.Get(pSi, "mu_friction", 0.25);
        double v0 = Math.Max(0.0, ParamHelper.Get(pSi, "initial_speed", 0.0));
        bool rolling = ParamHelper.Get(pSi, "rolling_mode", 1.0) > 0.5;
        double g = ParamHelper.GetGravity(pSi, world);

        var notes = new List<string>();
        double a;
        if (rolling)
        {
            double inertiaRatio = 0.4; // solid sphere I/(m r^2) = 2/5
            double requiredMu = (inertiaRatio / (1.0 + inertiaRatio)) * Math.Tan(alpha);
            if (mu >= requiredMu || mu == 0.0 && !pSi.ContainsKey("mu_friction"))
            {
                a = g * Math.Sin(alpha) / (1.0 + inertiaRatio);
                notes.Add("Режим чистого качения однородного шара: a = (5/7)·g·sin(α).");
            }
            else
            {
                // Partial slipping regime
                a = g * (Math.Sin(alpha) - mu * Math.Cos(alpha));
                notes.Add($"Недостаточное трение для чистого качения (μ={mu:F3} < {requiredMu:F3}): происходит проскальзывание.");
            }
        }
        else
        {
            a = g * (Math.Sin(alpha) - mu * Math.Cos(alpha));
            notes.Add(mu == 0.0 ? "Режим скольжения без трения: a = g·sin(α)." : $"Скольжение с трением Кулона μ={mu:F3}.");
        }

        if (a <= 1e-9 && v0 <= 1e-9)
        {
            throw new ModelOutOfDomainException("Тело не начинает движение по плоскости (сила трения превышает скатывающую силу).");
        }

        double x = 0.0, v = v0, t = 0.0;
        double dt = 0.002;
        var traj = new List<PhysicalTimeSeriesPoint>();
        int stepIdx = 0;
        while (x < d && t < 120.0)
        {
            if (stepIdx++ % 10 == 0)
                traj.Add(new PhysicalTimeSeriesPoint(t, x, v, 0.5 * m * v * v * (rolling ? 1.4 : 1.0) + m * g * (d - x) * Math.Sin(alpha)));
            double xPrev = x;
            double vPrev = v;
            x += v * dt + 0.5 * a * dt * dt;
            v += a * dt;
            if (x >= d)
            {
                double disc = Math.Max(0.0, vPrev * vPrev + 2.0 * a * (d - xPrev));
                double dtRemain = a > 1e-12 ? (-vPrev + Math.Sqrt(disc)) / a : (d - xPrev) / Math.Max(vPrev, 1e-9);
                t += dtRemain;
                v = vPrev + a * dtRemain;
                x = d;
                break;
            }
            t += dt;
        }

        var events = new List<PhysicalEventMarker>
        {
            new(t, "inclined_finish_impact", v, $"Шар/брусок прошёл дистанцию {d:F2} м за {t:F4} с")
        };

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["travel_time"] = t,
                ["distance"] = d,
                ["acceleration"] = a,
                ["final_speed"] = v,
                ["angle"] = alpha,
                ["rolling_mode"] = rolling ? 1.0 : 0.0
            },
            traj, events, 0.0, notes);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double alpha = ParamHelper.Get(pSi, "angle", 15.0 * Math.PI / 180.0);
        double d = ParamHelper.Get(pSi, "distance", 1.5);
        double mu = ParamHelper.Get(pSi, "mu_friction", 0.25);
        bool rolling = ParamHelper.Get(pSi, "rolling_mode", 1.0) > 0.5;
        double g = ParamHelper.GetGravity(pSi, world);
        double a = rolling ? (5.0 / 7.0) * g * Math.Sin(alpha) : Math.Max(0.01, g * (Math.Sin(alpha) - mu * Math.Cos(alpha)));
        double tMax = Math.Sqrt(2.0 * d / Math.Max(a, 1e-6));
        double t = Math.Min(simTimeSeconds % (tMax + 0.6), tMax);
        double x = 0.5 * a * t * t;
        double v = a * t;
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, alpha, x, d, x / Math.Max(0.03, ParamHelper.Get(pSi, "radius", 0.03)),
            t, Math.Clamp(x / d, 0, 1), v, a, a, 293.15, Math.Abs(t - tMax) < 0.03);
    }
}

public sealed class FreeFallModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E03";
    public string ModelId => "free_fall_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Однородное поле тяжести g без изменения с высотой.",
        "Опциональное квадратичное сопротивление воздуха F_d = 0.5·ρ·C_d·A·v²."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double h = ParamHelper.Get(pSi, "height", 2.0);
        double m = ParamHelper.Get(pSi, "mass", 1.0);
        if (h <= 0.05 || h > 500.0)
            throw new ModelOutOfDomainException($"Высота падения h={h:F2} м вне диапазона (0.05..500 м).");
        if (m <= 0.001 || m > 500.0)
            throw new ModelOutOfDomainException($"Масса m={m:F3} кг вне диапазона.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double h = ParamHelper.Get(pSi, "height", 2.0);
        double m = ParamHelper.Get(pSi, "mass", 1.0);
        bool drag = ParamHelper.Get(pSi, "drag_enabled", 0.0) > 0.5;
        double area = ParamHelper.Get(pSi, "cross_section_area", 0.005);
        double cd = ParamHelper.Get(pSi, "drag_coeff", 0.47);
        double rho = ParamHelper.Get(pSi, "air_density", 1.225);
        double g = ParamHelper.GetGravity(pSi, world);

        double y = h, v = 0.0, t = 0.0, dt = 0.0005;
        var traj = new List<PhysicalTimeSeriesPoint>();
        int idx = 0;
        while (y > 0.0 && t < 100.0)
        {
            if (idx++ % 20 == 0)
                traj.Add(new PhysicalTimeSeriesPoint(t, y, v, m * g * y + 0.5 * m * v * v));
            double oldY = y;
            double oldT = t;
            (y, v) = OdeIntegrators.StepRk4(t, y, v, dt, (_, _, vel) =>
            {
                double fDrag = drag ? 0.5 * rho * cd * area * vel * Math.Abs(vel) / m : 0.0;
                return (vel, -g - fDrag);
            });
            t += dt;
            if (y <= 0.0)
            {
                double frac = oldY / Math.Max(oldY - y, 1e-12);
                t = oldT + dt * frac;
                y = 0.0;
                break;
            }
        }

        var notes = new List<string> { drag ? "Сопротивление воздуха включено (зависит от A и m)." : "Вакуумное приближение (без сопротивления воздуха)." };
        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["fall_time"] = t,
                ["height"] = h,
                ["impact_speed"] = Math.Abs(v),
                ["effective_accel"] = 2.0 * h / (t * t)
            },
            traj,
            [new PhysicalEventMarker(t, "ground_impact", Math.Abs(v), $"Удар о пол при v={Math.Abs(v):F2} м/с")],
            0.0, notes);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double h = ParamHelper.Get(pSi, "height", 2.0);
        double g = ParamHelper.GetGravity(pSi, world);
        double tImpact = Math.Sqrt(2.0 * h / g);
        double t = Math.Min(simTimeSeconds % (tImpact + 0.6), tImpact);
        double y = Math.Max(0.0, h - 0.5 * g * t * t);
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, y, h, 0, t, 1.0 - y / h, -g * t, -g, -g, 293.15, Math.Abs(t - tImpact) < 0.03);
    }
}

public sealed class LeverMomentsModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E04";
    public string ModelId => "lever_moments_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Жёсткий рычаг с суммой моментов τ = F_left·r_left - F_right·r_right.",
        "Учитываются собственная масса балки при смещении точки опоры и сухое трение в шарнире."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double mL = ParamHelper.Get(pSi, "mass_left", 1.0);
        double rL = ParamHelper.Get(pSi, "arm_left", 0.5);
        double mR = ParamHelper.Get(pSi, "mass_right", 0.5);
        double rR = ParamHelper.Get(pSi, "arm_right", 1.0);
        if (mL < 0 || mR < 0 || rL <= 0.01 || rR <= 0.01 || rL > 5 || rR > 5)
            throw new ModelOutOfDomainException("Плечи и массы рычага вне допустимой области.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double mL = ParamHelper.Get(pSi, "mass_left", 1.0);
        double rL = ParamHelper.Get(pSi, "arm_left", 0.5);
        double mR = ParamHelper.Get(pSi, "mass_right", 0.5);
        double rR = ParamHelper.Get(pSi, "arm_right", 1.0);
        double leverMass = ParamHelper.Get(pSi, "lever_mass", 0.2);
        double pivotOffset = ParamHelper.Get(pSi, "fulcrum_offset", 0.0);
        double pivotFriction = ParamHelper.Get(pSi, "pivot_friction_torque", 0.02);
        double g = ParamHelper.GetGravity(pSi, world);

        double tauLeft = mL * g * rL;
        double tauRight = mR * g * rR;
        double tauBeam = leverMass * g * pivotOffset;
        double netTorque = tauLeft - tauRight - tauBeam;
        bool balanced = Math.Abs(netTorque) <= pivotFriction;
        double tiltDeg = balanced ? 0.0 : Math.Clamp(Math.Sign(netTorque) * (Math.Abs(netTorque) - pivotFriction) * 8.0, -25.0, 25.0);

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["tilt_angle_deg"] = tiltDeg,
                ["net_torque"] = netTorque,
                ["torque_left"] = tauLeft,
                ["torque_right"] = tauRight,
                ["equilibrium_ratio"] = tauLeft / Math.Max(tauRight, 1e-9),
                ["is_balanced"] = balanced ? 1.0 : 0.0
            },
            [new PhysicalTimeSeriesPoint(0.0, tiltDeg, 0.0, 0.0)],
            [new PhysicalEventMarker(0.2, "lever_settled", Math.Abs(netTorque), balanced ? "Равновесие рычага" : $"Перевес τ={netTorque:F3} Н·м")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double mL = ParamHelper.Get(pSi, "mass_left", 1.0);
        double rL = ParamHelper.Get(pSi, "arm_left", 0.5);
        double mR = ParamHelper.Get(pSi, "mass_right", 0.5);
        double rR = ParamHelper.Get(pSi, "arm_right", 1.0);
        double g = ParamHelper.GetGravity(pSi, world);
        double net = (mL * rL - mR * rR) * g;
        double targetAngle = Math.Clamp(net * 0.12, -0.35, 0.35);
        double angle = targetAngle * (1.0 - Math.Exp(-3.0 * simTimeSeconds) * Math.Cos(6.0 * simTimeSeconds));
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, angle, rL, rR, 0, net, Math.Clamp(net / 10.0, -1, 1), 0, 0, net, 293.15, false);
    }
}

public sealed class FrictionModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E05";
    public string ModelId => "coulomb_friction_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Модель сухого трения Кулона F_s ≤ μ_s·N не зависит от номинальной площади контакта.",
        "В реальности при высоких давлениях и вязких смазках появляются отклонения от закона Кулона."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double m = ParamHelper.Get(pSi, "mass", 1.0);
        double area = ParamHelper.Get(pSi, "contact_area", 0.01);
        double muS = ParamHelper.Get(pSi, "mu_static", 0.35);
        double muK = ParamHelper.Get(pSi, "mu_kinetic", 0.25);
        if (m <= 0 || area <= 0 || muS < 0 || muK < 0 || muK > muS + 0.05)
            throw new ModelOutOfDomainException("Параметры трения вне физически допустимого диапазона.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double m = ParamHelper.Get(pSi, "mass", 1.0);
        double muS = ParamHelper.Get(pSi, "mu_static", 0.35);
        double muK = ParamHelper.Get(pSi, "mu_kinetic", 0.25);
        double applied = Math.Max(0.0, ParamHelper.Get(pSi, "applied_force", 5.0));
        double angle = ParamHelper.Get(pSi, "incline_deg", 0.0) * Math.PI / 180.0;
        double g = ParamHelper.GetGravity(pSi, world);

        double normal = m * g * Math.Cos(angle);
        double threshold = muS * normal;
        bool moves = applied > threshold;
        double frictionForce = moves ? muK * normal : applied;
        double accel = moves ? (applied - frictionForce) / m : 0.0;

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["threshold_force"] = threshold,
                ["normal_force"] = normal,
                ["friction_force"] = frictionForce,
                ["sliding_acceleration"] = accel,
                ["is_sliding"] = moves ? 1.0 : 0.0
            },
            [new PhysicalTimeSeriesPoint(0, 0, 0, 0), new PhysicalTimeSeriesPoint(1.0, 0.5 * accel, accel, 0.5 * m * accel * accel)],
            [new PhysicalEventMarker(0.1, moves ? "slip_initiated" : "static_hold", threshold, moves ? "Порог покоя преодолён" : "Трение покоя удерживает груз")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double m = ParamHelper.Get(pSi, "mass", 1.0);
        double muS = ParamHelper.Get(pSi, "mu_static", 0.35);
        double muK = ParamHelper.Get(pSi, "mu_kinetic", 0.25);
        double applied = ParamHelper.Get(pSi, "applied_force", 5.0);
        double g = ParamHelper.GetGravity(pSi, world);
        double normal = m * g;
        double threshold = muS * normal;
        double a = applied > threshold ? (applied - muK * normal) / m : 0.0;
        double t = simTimeSeconds % 2.0;
        double x = Math.Min(1.0, 0.5 * a * t * t);
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, x, threshold, 0, threshold, Math.Clamp(applied / Math.Max(threshold, 0.1), 0, 2), a * t, a, applied, 293.15, false);
    }
}
