using System;
using System.Collections.Generic;

namespace Discovery.Domain.Units;

public sealed record UnitDefinition(
    string Symbol,
    Dimension Dimension,
    double ScaleToSi,
    double OffsetToSi,
    bool IsHistorical,
    string Notes);

/// <summary>
/// Strict SI unit registry with documented historical unit conversions for UI display only.
/// </summary>
public static class UnitConverter
{
    private static readonly Dictionary<string, UnitDefinition> Registry = new(StringComparer.Ordinal)
    {
        // Dimensionless & Angles
        ["1"] = new("1", Dimension.Dimensionless, 1.0, 0.0, false, "Безразмерная величина"),
        ["ratio"] = new("ratio", Dimension.Dimensionless, 1.0, 0.0, false, "Доля / отношение"),
        ["rad"] = new("rad", Dimension.Dimensionless, 1.0, 0.0, false, "Радиан (SI)"),
        ["deg"] = new("deg", Dimension.Dimensionless, Math.PI / 180.0, 0.0, false, "Градус угла"),
        ["arb"] = new("arb", Dimension.Dimensionless, 1.0, 0.0, false, "Условная шкала прибора"),

        // Length
        ["m"] = new("m", Dimension.Length, 1.0, 0.0, false, "Метр (SI)"),
        ["cm"] = new("cm", Dimension.Length, 0.01, 0.0, false, "Сантиметр"),
        ["mm"] = new("mm", Dimension.Length, 0.001, 0.0, false, "Миллиметр"),
        ["um"] = new("um", Dimension.Length, 1e-6, 0.0, false, "Микрометр"),
        ["braccio"] = new("braccio", Dimension.Length, 0.5836, 0.0, true, "Флорентийский браччо (~0.5836 м, историческая реконструкция)"),
        ["paris_inch"] = new("paris_inch", Dimension.Length, 0.02707, 0.0, true, "Парижский дюйм (~27.07 мм, XVII–XVIII вв.)"),
        ["uncia"] = new("uncia", Dimension.Length, 0.0246, 0.0, true, "Римская/историческая унция длины (~24.6 мм, условная)"),

        // Area & Volume
        ["m^2"] = new("m^2", Dimension.Area, 1.0, 0.0, false, "Квадратный метр"),
        ["cm^2"] = new("cm^2", Dimension.Area, 1e-4, 0.0, false, "Квадратный сантиметр"),
        ["um^2"] = new("um^2", Dimension.Area, 1e-12, 0.0, false, "Квадратный микрометр"),
        ["m^3"] = new("m^3", Dimension.Volume, 1.0, 0.0, false, "Кубический метр"),
        ["L"] = new("L", Dimension.Volume, 0.001, 0.0, false, "Литр"),
        ["mL"] = new("mL", Dimension.Volume, 1e-6, 0.0, false, "Миллилитр"),

        // Mass
        ["kg"] = new("kg", Dimension.Mass, 1.0, 0.0, false, "Килограмм (SI)"),
        ["g"] = new("g", Dimension.Mass, 0.001, 0.0, false, "Грамм"),
        ["grain"] = new("grain", Dimension.Mass, 0.00006479891, 0.0, true, "Гран (~64.8 мг, аптекарский/исторический вес)"),

        // Time & Frequency
        ["s"] = new("s", Dimension.Time, 1.0, 0.0, false, "Секунда (SI)"),
        ["ms"] = new("ms", Dimension.Time, 0.001, 0.0, false, "Миллисекунда"),
        ["water_pulse"] = new("water_pulse", Dimension.Time, 0.85, 0.0, true, "Условный интервал водяного пульса (реконструкция ~0.85 с)"),
        ["1/s"] = new("1/s", Dimension.Frequency, 1.0, 0.0, false, "Обратная секунда"),
        ["Hz"] = new("Hz", Dimension.Frequency, 1.0, 0.0, false, "Герц"),

        // Mechanics
        ["m/s"] = new("m/s", Dimension.Velocity, 1.0, 0.0, false, "Метр в секунду"),
        ["m/s^2"] = new("m/s^2", Dimension.Acceleration, 1.0, 0.0, false, "Метр на секунду в квадрате"),
        ["N"] = new("N", Dimension.Force, 1.0, 0.0, false, "Ньютон"),
        ["N*m"] = new("N*m", Dimension.Torque, 1.0, 0.0, false, "Ньютон-метр"),
        ["N/m"] = new("N/m", Dimension.SpringConstant, 1.0, 0.0, false, "Жёсткость пружины"),
        ["J"] = new("J", Dimension.Energy, 1.0, 0.0, false, "Джоуль"),
        ["cal"] = new("cal", Dimension.Energy, 4.184, 0.0, true, "Термохимическая калория (4.184 Дж)"),
        ["W"] = new("W", Dimension.Power, 1.0, 0.0, false, "Ватт"),
        ["Pa"] = new("Pa", Dimension.Pressure, 1.0, 0.0, false, "Паскаль"),
        ["kPa"] = new("kPa", Dimension.Pressure, 1000.0, 0.0, false, "Килопаскаль"),
        ["mmHg"] = new("mmHg", Dimension.Pressure, 133.322387415, 0.0, true, "Миллиметр ртутного столба (торр)"),
        ["kg/m^3"] = new("kg/m^3", Dimension.Density, 1.0, 0.0, false, "Плотность"),

        // Electricity
        ["A"] = new("A", Dimension.Current, 1.0, 0.0, false, "Ампер"),
        ["mA"] = new("mA", Dimension.Current, 0.001, 0.0, false, "Миллиампер"),
        ["C"] = new("C", Dimension.Charge, 1.0, 0.0, false, "Кулон"),
        ["uC"] = new("uC", Dimension.Charge, 1e-6, 0.0, false, "Микрокулон"),
        ["V"] = new("V", Dimension.Voltage, 1.0, 0.0, false, "Вольт"),
        ["Ohm"] = new("Ohm", Dimension.Resistance, 1.0, 0.0, false, "Ом"),

        // Thermodynamics & Optics
        ["K"] = new("K", Dimension.Temperature, 1.0, 0.0, false, "Кельвин (SI)"),
        ["C_deg"] = new("C_deg", Dimension.Temperature, 1.0, 273.15, false, "Градус Цельсия"),
        ["Reaumur"] = new("Reaumur", Dimension.Temperature, 1.25, 273.15, true, "Градус Реомюра (XVIII в.)"),
        ["mol"] = new("mol", Dimension.Amount, 1.0, 0.0, false, "Моль"),
        ["J/(kg*K)"] = new("J/(kg*K)", Dimension.SpecificHeat, 1.0, 0.0, false, "Удельная теплоёмкость"),
        ["J/K"] = new("J/K", Dimension.HeatCapacity, 1.0, 0.0, false, "Теплоёмкость"),
        ["cd"] = new("cd", Dimension.LuminousIntensity, 1.0, 0.0, false, "Кандела"),
        ["lx"] = new("lx", Dimension.Illuminance, 1.0, 0.0, false, "Люкс"),
        ["m^2/s"] = new("m^2/s", Dimension.Diffusion, 1.0, 0.0, false, "Коэффициент диффузии")
    };

    public static UnitDefinition GetDefinition(string unit)
    {
        if (string.IsNullOrWhiteSpace(unit) || !Registry.TryGetValue(unit, out var def))
        {
            throw new DimensionMismatchException($"Неизвестная единица измерения: '{unit}'.");
        }
        return def;
    }

    public static bool TryGetDefinition(string unit, out UnitDefinition? def) =>
        Registry.TryGetValue(unit, out def);

    public static IReadOnlyCollection<UnitDefinition> AllUnits => Registry.Values;

    public static double ToSi(double value, string unit)
    {
        var def = GetDefinition(unit);
        return value * def.ScaleToSi + def.OffsetToSi;
    }

    public static double FromSi(double siValue, string targetUnit)
    {
        var def = GetDefinition(targetUnit);
        return (siValue - def.OffsetToSi) / def.ScaleToSi;
    }

    public static void EnsureCompatible(string actualUnit, string expectedUnit, string context = "")
    {
        var actual = GetDefinition(actualUnit);
        var expected = GetDefinition(expectedUnit);
        if (actual.Dimension != expected.Dimension)
        {
            throw new DimensionMismatchException(
                $"Несовместимые размерности{(string.IsNullOrEmpty(context) ? "" : $" ({context})")}: " +
                $"получено '{actualUnit}' [{actual.Dimension}], ожидалось '{expectedUnit}' [{expected.Dimension}].");
        }
    }

    public static double Convert(double value, string fromUnit, string toUnit)
    {
        EnsureCompatible(fromUnit, toUnit);
        double si = ToSi(value, fromUnit);
        return FromSi(si, toUnit);
    }

    public static string GetCanonicalSiUnit(Dimension dim)
    {
        foreach (var def in Registry.Values)
        {
            if (!def.IsHistorical && Math.Abs(def.ScaleToSi - 1.0) < 1e-12 && Math.Abs(def.OffsetToSi) < 1e-12 && def.Dimension == dim)
            {
                return def.Symbol;
            }
        }
        return dim.ToString();
    }
}
