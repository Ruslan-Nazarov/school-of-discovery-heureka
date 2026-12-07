using System;
using System.Text.Json.Serialization;

namespace Discovery.Domain.Units;

/// <summary>
/// Physical quantity with unit, dimensional validation, uncertainty, and provenance.
/// Matches 02_SCIENCE_ENGINE.md Quantity(value, unit, uncertainty, provenance).
/// </summary>
public sealed record Quantity
{
    public double Value { get; init; }
    public string Unit { get; init; }
    public double StandardUncertainty { get; init; }
    public string Provenance { get; init; }
    public string Method { get; init; }

    [JsonIgnore]
    public Dimension Dimension => UnitConverter.GetDefinition(Unit).Dimension;

    [JsonIgnore]
    public bool IsHistoricalUnit => UnitConverter.GetDefinition(Unit).IsHistorical;

    [JsonConstructor]
    public Quantity(
        double value,
        string unit,
        double standardUncertainty = 0.0,
        string provenance = "simulation",
        string method = "direct")
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new ArgumentException($"Некорректное числовое значение: {value}", nameof(value));
        if (standardUncertainty < 0 || double.IsNaN(standardUncertainty) || double.IsInfinity(standardUncertainty))
            throw new ArgumentException($"Некорректная неопределённость: {standardUncertainty}", nameof(standardUncertainty));

        // Validates unit existence immediately
        _ = UnitConverter.GetDefinition(unit);

        Value = value;
        Unit = unit;
        StandardUncertainty = standardUncertainty;
        Provenance = string.IsNullOrWhiteSpace(provenance) ? "simulation" : provenance;
        Method = string.IsNullOrWhiteSpace(method) ? "direct" : method;
    }

    public double ToSiValue() => UnitConverter.ToSi(Value, Unit);

    public double ToSiUncertainty()
    {
        var def = UnitConverter.GetDefinition(Unit);
        return StandardUncertainty * def.ScaleToSi;
    }

    public Quantity ConvertTo(string targetUnit)
    {
        UnitConverter.EnsureCompatible(Unit, targetUnit, "Quantity.ConvertTo");
        var fromDef = UnitConverter.GetDefinition(Unit);
        var toDef = UnitConverter.GetDefinition(targetUnit);
        double newValue = UnitConverter.Convert(Value, Unit, targetUnit);
        double newUnc = StandardUncertainty * (fromDef.ScaleToSi / toDef.ScaleToSi);
        return this with { Value = newValue, Unit = targetUnit, StandardUncertainty = newUnc };
    }

    public Quantity EnsureDimension(string expectedUnit, string context = "")
    {
        UnitConverter.EnsureCompatible(Unit, expectedUnit, context);
        return this;
    }

    public static Quantity operator +(Quantity a, Quantity b)
    {
        UnitConverter.EnsureCompatible(a.Unit, b.Unit, "addition");
        double bInA = UnitConverter.Convert(b.Value, b.Unit, a.Unit);
        double bUncInA = b.StandardUncertainty * (UnitConverter.GetDefinition(b.Unit).ScaleToSi / UnitConverter.GetDefinition(a.Unit).ScaleToSi);
        double combinedUnc = Math.Sqrt(a.StandardUncertainty * a.StandardUncertainty + bUncInA * bUncInA);
        return new Quantity(a.Value + bInA, a.Unit, combinedUnc, $"{a.Provenance}+{b.Provenance}", "arithmetic");
    }

    public static Quantity operator -(Quantity a, Quantity b)
    {
        UnitConverter.EnsureCompatible(a.Unit, b.Unit, "subtraction");
        double bInA = UnitConverter.Convert(b.Value, b.Unit, a.Unit);
        double bUncInA = b.StandardUncertainty * (UnitConverter.GetDefinition(b.Unit).ScaleToSi / UnitConverter.GetDefinition(a.Unit).ScaleToSi);
        double combinedUnc = Math.Sqrt(a.StandardUncertainty * a.StandardUncertainty + bUncInA * bUncInA);
        return new Quantity(a.Value - bInA, a.Unit, combinedUnc, $"{a.Provenance}-{b.Provenance}", "arithmetic");
    }

    public static Quantity operator *(Quantity a, Quantity b)
    {
        double aSi = a.ToSiValue();
        double bSi = b.ToSiValue();
        double val = aSi * bSi;
        var dim = a.Dimension * b.Dimension;
        string unit = UnitConverter.GetCanonicalSiUnit(dim);
        double relA = Math.Abs(aSi) > 1e-15 ? a.ToSiUncertainty() / Math.Abs(aSi) : 0.0;
        double relB = Math.Abs(bSi) > 1e-15 ? b.ToSiUncertainty() / Math.Abs(bSi) : 0.0;
        double unc = Math.Abs(val) * Math.Sqrt(relA * relA + relB * relB);
        return new Quantity(val, unit, unc, $"{a.Provenance}*{b.Provenance}", "arithmetic");
    }

    public static Quantity operator /(Quantity a, Quantity b)
    {
        double aSi = a.ToSiValue();
        double bSi = b.ToSiValue();
        if (Math.Abs(bSi) < 1e-15)
            throw new DivideByZeroException("Деление физической величины на ноль.");
        double val = aSi / bSi;
        var dim = a.Dimension / b.Dimension;
        string unit = UnitConverter.GetCanonicalSiUnit(dim);
        double relA = Math.Abs(aSi) > 1e-15 ? a.ToSiUncertainty() / Math.Abs(aSi) : 0.0;
        double relB = b.ToSiUncertainty() / Math.Abs(bSi);
        double unc = Math.Abs(val) * Math.Sqrt(relA * relA + relB * relB);
        return new Quantity(val, unit, unc, $"{a.Provenance}/{b.Provenance}", "arithmetic");
    }
}
