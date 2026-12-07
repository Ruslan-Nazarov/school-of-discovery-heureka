using System;

namespace Discovery.Domain.Units;

/// <summary>
/// Physical dimension represented in SI base exponents scaled by 2
/// so half-integer exponents (e.g. L^(1/2)) are exact without floating-point error.
/// </summary>
public readonly record struct Dimension(
    int Length2,
    int Mass2 = 0,
    int Time2 = 0,
    int Current2 = 0,
    int Temperature2 = 0,
    int Amount2 = 0,
    int Luminous2 = 0)
{
    public static readonly Dimension Dimensionless = new(0);
    public static readonly Dimension Length = new(2);
    public static readonly Dimension Area = new(4);
    public static readonly Dimension Volume = new(6);
    public static readonly Dimension Mass = new(0, 2);
    public static readonly Dimension Time = new(0, 0, 2);
    public static readonly Dimension Frequency = new(0, 0, -2);
    public static readonly Dimension Velocity = new(2, 0, -2);
    public static readonly Dimension Acceleration = new(2, 0, -4);
    public static readonly Dimension Force = new(2, 2, -4);
    public static readonly Dimension Energy = new(4, 2, -4);
    public static readonly Dimension Power = new(4, 2, -6);
    public static readonly Dimension Pressure = new(-2, 2, -4);
    public static readonly Dimension Density = new(-6, 2, 0);
    public static readonly Dimension Torque = new(4, 2, -4);
    public static readonly Dimension SpringConstant = new(0, 2, -4);
    public static readonly Dimension Current = new(0, 0, 0, 2);
    public static readonly Dimension Charge = new(0, 0, 2, 2);
    public static readonly Dimension Voltage = new(4, 2, -6, -2);
    public static readonly Dimension Resistance = new(4, 2, -6, -4);
    public static readonly Dimension Temperature = new(0, 0, 0, 0, 2);
    public static readonly Dimension Amount = new(0, 0, 0, 0, 0, 2);
    public static readonly Dimension LuminousIntensity = new(0, 0, 0, 0, 0, 0, 2);
    public static readonly Dimension Illuminance = new(-4, 0, 0, 0, 0, 0, 2);
    public static readonly Dimension SpecificHeat = new(4, 0, -4, 0, -2);
    public static readonly Dimension HeatCapacity = new(4, 2, -4, 0, -2);
    public static readonly Dimension Diffusion = new(4, 0, -2);
    public static readonly Dimension DampingRate = new(0, 0, -2);

    public static Dimension operator *(Dimension a, Dimension b) => new(
        a.Length2 + b.Length2,
        a.Mass2 + b.Mass2,
        a.Time2 + b.Time2,
        a.Current2 + b.Current2,
        a.Temperature2 + b.Temperature2,
        a.Amount2 + b.Amount2,
        a.Luminous2 + b.Luminous2);

    public static Dimension operator /(Dimension a, Dimension b) => new(
        a.Length2 - b.Length2,
        a.Mass2 - b.Mass2,
        a.Time2 - b.Time2,
        a.Current2 - b.Current2,
        a.Temperature2 - b.Temperature2,
        a.Amount2 - b.Amount2,
        a.Luminous2 - b.Luminous2);

    public Dimension Pow(double exponent)
    {
        double scaled = exponent * 2.0;
        int factor = (int)Math.Round(scaled);
        if (Math.Abs(scaled - factor) > 1e-6)
        {
            throw new DimensionMismatchException($"Неподдерживаемая дробная степень размерности: {exponent}");
        }
        // Only valid if all halved-exponents stay integer when scaled
        return new Dimension(
            ScaleComponent(Length2, exponent),
            ScaleComponent(Mass2, exponent),
            ScaleComponent(Time2, exponent),
            ScaleComponent(Current2, exponent),
            ScaleComponent(Temperature2, exponent),
            ScaleComponent(Amount2, exponent),
            ScaleComponent(Luminous2, exponent));
    }

    private static int ScaleComponent(int c2, double exp)
    {
        double res = c2 * exp;
        int rounded = (int)Math.Round(res);
        if (Math.Abs(res - rounded) > 1e-6)
            throw new DimensionMismatchException($"Степень {exp} даёт непредставимую размерность.");
        return rounded;
    }

    public override string ToString()
    {
        var parts = new System.Collections.Generic.List<string>();
        AppendPart(parts, "L", Length2);
        AppendPart(parts, "M", Mass2);
        AppendPart(parts, "T", Time2);
        AppendPart(parts, "I", Current2);
        AppendPart(parts, "Θ", Temperature2);
        AppendPart(parts, "N", Amount2);
        AppendPart(parts, "J", Luminous2);
        return parts.Count == 0 ? "1" : string.Join("·", parts);
    }

    private static void AppendPart(System.Collections.Generic.List<string> parts, string sym, int v2)
    {
        if (v2 == 0) return;
        if (v2 == 2) parts.Add(sym);
        else if (v2 % 2 == 0) parts.Add($"{sym}^{v2 / 2}");
        else parts.Add($"{sym}^({v2}/2)");
    }
}
