using System;
using System.Collections.Generic;
using Discovery.Domain;
using Discovery.Domain.Models;
using Discovery.Domain.Random;

namespace Discovery.Physics.Models.Experiments;

public sealed class TriboelectricChargingModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E11";
    public string ModelId => "triboelectric_educational_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Учебная полуколичественная модель электризации трением: насыщение заряда с числом натираний и утечка при росте влажности.",
        "ПРЕДУПРЕЖДЕНИЕ: не претендует на полное микроскопическое описание трибоэлектрического эффекта."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double rubs = ParamHelper.Get(pSi, "rub_count", 15.0);
        double humidity = ParamHelper.Get(pSi, "humidity", 0.35);
        if (rubs < 0 || rubs > 500 || humidity < 0 || humidity > 1.0)
            throw new ModelOutOfDomainException("Число натираний (0..500) или влажность (0..1) вне допустимой области.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double rubs = ParamHelper.Get(pSi, "rub_count", 15.0);
        double humidity = ParamHelper.Get(pSi, "humidity", 0.35);
        double materialFactor = ParamHelper.Get(pSi, "material_pair", 1.0); // 1=glass/silk, 0.75=amber/wool, 1.2=ebonite/fur
        double speed = Math.Clamp(ParamHelper.Get(pSi, "rub_speed", 1.0), 0.2, 3.0);

        double qMax = 4.5e-6 * materialFactor; // uC scale
        double saturation = 1.0 - Math.Exp(-0.12 * rubs * Math.Sqrt(speed));
        double moistureLoss = Math.Exp(-2.8 * humidity);
        double chargeC = qMax * saturation * moistureLoss;
        double deflectionDeg = 65.0 * Math.Tanh(Math.Pow(chargeC / 2.2e-6, 1.5));

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["electroscope_angle_deg"] = deflectionDeg,
                ["estimated_charge"] = chargeC,
                ["humidity"] = humidity
            },
            [new PhysicalTimeSeriesPoint(0, rubs, deflectionDeg, 0)],
            [new PhysicalEventMarker(0.2, "electroscope_deflected", deflectionDeg, $"Отклонение листков {deflectionDeg:F1}°")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double rubs = ParamHelper.Get(pSi, "rub_count", 15.0);
        double humidity = ParamHelper.Get(pSi, "humidity", 0.35);
        double deflectionDeg = 65.0 * Math.Tanh(Math.Pow((1.0 - Math.Exp(-0.12 * rubs)) * Math.Exp(-2.8 * humidity) * 2.0, 1.5));
        double angleRad = (deflectionDeg * Math.PI / 180.0) * (1.0 - Math.Exp(-4.0 * simTimeSeconds));
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, angleRad, rubs, humidity, 0, deflectionDeg, deflectionDeg / 70.0, 0, 0, 0, 293.15, false);
    }
}

public sealed class ElectrostaticCoulombModel : IPhysicalExperimentModel
{
    private const double CoulombK = 8.9875517923e9;
    public string ExperimentCode => "E12";
    public string ModelId => "coulomb_electrostatics_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Точечные заряды в однородном диэлектрике: F = k_e·q1·q2 / (ε_r·r²).",
        "В 1750 г. закон Кулона (1785) ещё не опубликован: исторический агент формулирует эмпирическую гипотезу по данным."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double r = ParamHelper.Get(pSi, "distance", 0.2);
        double epsR = ParamHelper.Get(pSi, "relative_permittivity", 1.0);
        if (r <= 0.005 || r > 10.0 || epsR < 1.0)
            throw new ModelOutOfDomainException("Расстояние между зарядами (0.005..10 м) или ε_r (<1) вне допустимой области.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double q1 = ParamHelper.Get(pSi, "charge_1", 2.0e-6);
        double q2 = ParamHelper.Get(pSi, "charge_2", 2.0e-6);
        double r = ParamHelper.Get(pSi, "distance", 0.2);
        double epsR = ParamHelper.Get(pSi, "relative_permittivity", 1.0);

        double signedForce = CoulombK * q1 * q2 / (epsR * r * r);
        double mag = Math.Abs(signedForce);

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["force"] = mag,
                ["signed_force"] = signedForce,
                ["distance"] = r,
                ["is_attractive"] = signedForce < 0 ? 1.0 : 0.0
            },
            [new PhysicalTimeSeriesPoint(0, r, mag, 0)],
            [new PhysicalEventMarker(0.1, "torsion_balance_settled", mag, $"Сила F = {mag:F4} Н")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double q1 = ParamHelper.Get(pSi, "charge_1", 2.0e-6);
        double q2 = ParamHelper.Get(pSi, "charge_2", 2.0e-6);
        double r = Math.Max(0.02, ParamHelper.Get(pSi, "distance", 0.2));
        double f = CoulombK * q1 * q2 / (r * r);
        double twist = Math.Clamp(f * 0.25, -0.8, 0.8) * (1.0 - Math.Exp(-3.0 * simTimeSeconds) * Math.Cos(4.0 * simTimeSeconds));
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, twist, r, Math.Abs(f), 0, Math.Abs(f), Math.Clamp(Math.Abs(f) / 2.0, 0, 1), 0, 0, f, 293.15, false);
    }
}

public sealed class ThinLensOpticsModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E13";
    public string ModelId => "thin_lens_paraxial_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Параксиальное приближение тонкой линзы: 1/f = 1/s_o + 1/s_i.",
        "Хроматическая и сферическая аберрации не учтены при малых апертурах."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double f = ParamHelper.Get(pSi, "focal_length", 0.2);
        double so = ParamHelper.Get(pSi, "object_distance", 0.5);
        double aperture = ParamHelper.Get(pSi, "aperture", 0.04);
        if (Math.Abs(f) < 0.01 || so <= 0.01 || aperture <= 0.002)
            throw new ModelOutOfDomainException("Фокусное расстояние, дистанция предмета или апертура некорректны.");
        if (Math.Abs(so - f) < 1e-3)
            throw new ModelOutOfDomainException("Предмет находится точно в фокусе (изображение на бесконечности).");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double f = ParamHelper.Get(pSi, "focal_length", 0.2);
        double so = ParamHelper.Get(pSi, "object_distance", 0.5);
        double aperture = ParamHelper.Get(pSi, "aperture", 0.04);

        double si = 1.0 / ((1.0 / f) - (1.0 / so));
        double magnification = -si / so;
        double fluxRelative = (aperture * aperture) / (0.04 * 0.04);

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["image_distance"] = si,
                ["magnification"] = magnification,
                ["abs_magnification"] = Math.Abs(magnification),
                ["relative_flux"] = fluxRelative,
                ["is_real_image"] = si > 0 ? 1.0 : 0.0
            },
            [new PhysicalTimeSeriesPoint(0, so, si, 0)],
            [new PhysicalEventMarker(0.05, "optical_focus_measured", si, $"s_i = {si:F4} м, M = {magnification:F2}x")],
            0.0, Assumptions);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double f = ParamHelper.Get(pSi, "focal_length", 0.2);
        double so = Math.Max(0.05, ParamHelper.Get(pSi, "object_distance", 0.5));
        double denom = (1.0 / f) - (1.0 / so);
        double si = Math.Abs(denom) > 1e-4 ? 1.0 / denom : 5.0;
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, 0, so, si, f, si, Math.Clamp(Math.Abs(si) / 2.0, 0, 1), 0, 0, -si / so, 293.15, false);
    }
}

public sealed class ReflectionRefractionModel : IPhysicalExperimentModel
{
    public string ExperimentCode => "E14";
    public string ModelId => "snell_reflection_refraction_v1";
    public string ModelVersion => "1.0.0";
    public IReadOnlyList<string> Assumptions { get; } =
    [
        "Геометрическая оптика плоской границы сред: угол отражения равен углу падения.",
        "Закон Снеллиуса: n1·sin(θ1) = n2·sin(θ2); при sin(θ2) > 1 наступает полное внутреннее отражение."
    ];

    public void ValidateDomain(IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double theta1 = ParamHelper.Get(pSi, "incident_angle", 30.0 * Math.PI / 180.0);
        double n1 = ParamHelper.Get(pSi, "n1", 1.0);
        double n2 = ParamHelper.Get(pSi, "n2", 1.5);
        if (theta1 < 0 || theta1 >= Math.PI * 0.499 || n1 < 1.0 || n2 < 1.0)
            throw new ModelOutOfDomainException("Угол падения (0..89.8°) или показатели преломления (<1) вне области.");
    }

    public PhysicalTruthRunResult Simulate(ExperimentSetupRequest request, IReadOnlyDictionary<string, double> pSi, WorldConfig world, Pcg32Rng envRng)
    {
        ValidateDomain(pSi, world);
        double theta1 = ParamHelper.Get(pSi, "incident_angle", 30.0 * Math.PI / 180.0);
        double n1 = ParamHelper.Get(pSi, "n1", 1.0);
        double n2 = ParamHelper.Get(pSi, "n2", 1.5);

        double sinTheta2 = (n1 / n2) * Math.Sin(theta1);
        bool tir = sinTheta2 > 1.0;
        double theta2 = tir ? Math.PI / 2.0 : Math.Asin(sinTheta2);
        var notes = new List<string>(Assumptions);
        if (tir) notes.Add("Достигнут предел полного внутреннего отражения (преломлённый луч отсутствует).");

        return new PhysicalTruthRunResult(
            request.RunId, ModelId, ModelVersion,
            new Dictionary<string, double>
            {
                ["reflected_angle_deg"] = theta1 * 180.0 / Math.PI,
                ["refracted_angle_deg"] = theta2 * 180.0 / Math.PI,
                ["refracted_angle_rad"] = theta2,
                ["sin_theta1"] = Math.Sin(theta1),
                ["sin_theta2"] = Math.Min(1.0, sinTheta2),
                ["total_internal_reflection"] = tir ? 1.0 : 0.0
            },
            [new PhysicalTimeSeriesPoint(0, theta1 * 180.0 / Math.PI, theta2 * 180.0 / Math.PI, 0)],
            [new PhysicalEventMarker(0.05, tir ? "total_internal_reflection" : "ray_refracted", theta2 * 180.0 / Math.PI,
                tir ? "Полное внутреннее отражение" : $"θ2 = {theta2 * 180.0 / Math.PI:F2}°")],
            0.0, notes);
    }

    public VisualApparatusState ComputeVisualFrame(double simTimeSeconds, IReadOnlyDictionary<string, double> pSi, WorldConfig world)
    {
        double theta1 = ParamHelper.Get(pSi, "incident_angle", 30.0 * Math.PI / 180.0);
        double n1 = ParamHelper.Get(pSi, "n1", 1.0);
        double n2 = ParamHelper.Get(pSi, "n2", 1.5);
        double sin2 = (n1 / n2) * Math.Sin(theta1);
        double theta2 = sin2 > 1.0 ? Math.PI / 2.0 : Math.Asin(sin2);
        return new VisualApparatusState(simTimeSeconds, ExperimentCode, theta1, sin2, n2, theta2, theta2 * 180.0 / Math.PI, sin2, 0, 0, 0, 293.15, false);
    }
}
