using System;
using System.Collections.Generic;
using Discovery.Domain;

namespace Discovery.DiscoveryEngine.Ast;

public abstract record ExprNode(int Depth)
{
    public const int MaxAllowedDepth = 10;

    public double Evaluate(IReadOnlyDictionary<string, double> vars)
    {
        if (Depth > MaxAllowedDepth)
            throw new SchemaValidationException("Превышена допустимая глубина AST формулы.");
        return EvaluateCore(vars);
    }

    protected abstract double EvaluateCore(IReadOnlyDictionary<string, double> vars);
    public abstract string ToDisplayString();
}

public sealed record ConstNode(double Value, int Depth = 1) : ExprNode(Depth)
{
    protected override double EvaluateCore(IReadOnlyDictionary<string, double> vars) => Value;
    public override string ToDisplayString() => Value.ToString("G4", System.Globalization.CultureInfo.InvariantCulture);
}

public sealed record VarNode(string Name, int Depth = 1) : ExprNode(Depth)
{
    protected override double EvaluateCore(IReadOnlyDictionary<string, double> vars) =>
        vars.TryGetValue(Name, out double v) ? v : throw new ArgumentException($"Переменная '{Name}' не найдена.");
    public override string ToDisplayString() => Name;
}

public enum BinaryOpKind { Add, Sub, Mul, Div, Pow }

public sealed record BinaryNode(BinaryOpKind Op, ExprNode Left, ExprNode Right)
    : ExprNode(Math.Max(Left.Depth, Right.Depth) + 1)
{
    protected override double EvaluateCore(IReadOnlyDictionary<string, double> vars)
    {
        double l = Left.Evaluate(vars);
        double r = Right.Evaluate(vars);
        return Op switch
        {
            BinaryOpKind.Add => l + r,
            BinaryOpKind.Sub => l - r,
            BinaryOpKind.Mul => l * r,
            BinaryOpKind.Div => Math.Abs(r) > 1e-12 ? l / r : double.NaN,
            BinaryOpKind.Pow => l >= 0 || Math.Abs(r - Math.Round(r)) < 1e-9 ? Math.Pow(l, r) : double.NaN,
            _ => throw new NotSupportedException()
        };
    }

    public override string ToDisplayString()
    {
        string opStr = Op switch
        {
            BinaryOpKind.Add => "+",
            BinaryOpKind.Sub => "-",
            BinaryOpKind.Mul => "·",
            BinaryOpKind.Div => "/",
            BinaryOpKind.Pow => "^",
            _ => "?"
        };
        return $"({Left.ToDisplayString()} {opStr} {Right.ToDisplayString()})";
    }
}

public enum UnaryFnKind { Sqrt, Sin, Cos, Exp, Log, SaturatingHyperbola }

public sealed record UnaryNode(UnaryFnKind Fn, ExprNode Arg, double ParamA = 1.0, double ParamB = 1.0)
    : ExprNode(Arg.Depth + 1)
{
    protected override double EvaluateCore(IReadOnlyDictionary<string, double> vars)
    {
        double x = Arg.Evaluate(vars);
        return Fn switch
        {
            UnaryFnKind.Sqrt => x >= 0 ? Math.Sqrt(x) : double.NaN,
            UnaryFnKind.Sin => Math.Sin(x),
            UnaryFnKind.Cos => Math.Cos(x),
            UnaryFnKind.Exp => Math.Exp(Math.Clamp(x, -50, 50)),
            UnaryFnKind.Log => x > 0 ? Math.Log(x) : double.NaN,
            UnaryFnKind.SaturatingHyperbola => (ParamA * x) / Math.Max(1e-9, ParamB + x),
            _ => throw new NotSupportedException()
        };
    }

    public override string ToDisplayString() => Fn switch
    {
        UnaryFnKind.SaturatingHyperbola => $"({ParamA:G4}·{Arg.ToDisplayString()}/({ParamB:G4}+{Arg.ToDisplayString()}))",
        _ => $"{Fn.ToString().ToLowerInvariant()}({Arg.ToDisplayString()})"
    };
}
