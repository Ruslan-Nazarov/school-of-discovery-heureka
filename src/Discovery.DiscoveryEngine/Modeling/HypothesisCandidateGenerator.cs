using System;
using System.Collections.Generic;
using System.Linq;
using Discovery.DiscoveryEngine.Ast;
using Discovery.DiscoveryEngine.Statistics;
using Discovery.Domain.Models;

namespace Discovery.DiscoveryEngine.Modeling;

public sealed record CandidateModelFit(
    HypothesisRecord Record,
    ExprNode Expression,
    Func<double, double> PredictFn,
    double Rss,
    double Rmse);

/// <summary>
/// Generates and fits candidate empirical models strictly from measured (x, y, sigma) data.
/// Never reads hidden world parameters or physical equations.
/// </summary>
public static class HypothesisCandidateGenerator
{
    public static IReadOnlyList<CandidateModelFit> FitCandidates(
        IReadOnlyList<(double X, double Y, double Sigma, string ObsId)> data,
        string independentVar,
        string dependentVar,
        string authorId,
        EpistemicKind authorKind,
        string createdBeforeRunId,
        bool includeNegativeExponents = true,
        bool includeAffineAndSaturating = false)
    {
        if (data.Count < 2) return [];

        var obsIds = data.Select(d => d.ObsId).ToList();
        var candidates = new List<(string Id, string Title, string Formula, double Order, ExprNode Ast, Func<double, double> Pred, IReadOnlyList<CandidateEquationParam> Params, int K)>();

        double[] exponents = includeNegativeExponents
            ? [0.0, 0.5, 1.0, 2.0, -0.5, -1.0, -2.0]
            : [0.0, 0.5, 1.0, 2.0];

        foreach (double p in exponents)
        {
            var validBasis = data.Select(d => (Basis: SafePow(d.X, p), d.Y, d.Sigma)).Where(v => double.IsFinite(v.Basis)).ToList();
            if (validBasis.Count < data.Count) continue;

            double num = validBasis.Sum(v => v.Basis * v.Y / Math.Max(1e-12, v.Sigma * v.Sigma));
            double den = validBasis.Sum(v => v.Basis * v.Basis / Math.Max(1e-12, v.Sigma * v.Sigma));
            double a = den > 1e-15 ? num / den : validBasis.Average(v => v.Y);

            string formula = Math.Abs(p) < 1e-9
                ? $"{dependentVar} = {a:G4}"
                : Math.Abs(p - 0.5) < 1e-9
                    ? $"{dependentVar} = {a:G4} · √{independentVar}"
                    : Math.Abs(p - 1.0) < 1e-9
                        ? $"{dependentVar} = {a:G4} · {independentVar}"
                        : $"{dependentVar} = {a:G4} · {independentVar}^{p:G3}";

            string title = p switch
            {
                0.0 => "Константа (не зависит от переменной)",
                0.5 => "Корневая зависимость (∝ √x)",
                1.0 => "Линейная пропорциональность (∝ x)",
                2.0 => "Квадратичная зависимость (∝ x²)",
                -0.5 => "Обратный корень (∝ 1/√x)",
                -1.0 => "Обратная пропорциональность (∝ 1/x)",
                -2.0 => "Закон обратных квадратов (∝ 1/x²)",
                _ => $"Степенная модель (x^{p:G3})"
            };

            ExprNode ast = Math.Abs(p) < 1e-9
                ? new ConstNode(a)
                : new BinaryNode(BinaryOpKind.Mul, new ConstNode(a),
                    new BinaryNode(BinaryOpKind.Pow, new VarNode(independentVar), new ConstNode(p)));

            double pCaptured = p;
            double aCaptured = a;
            candidates.Add((
                $"hyp_pow_{p:G2}".Replace('.', '_').Replace('-', 'm'),
                title,
                formula,
                p,
                ast,
                x => aCaptured * Math.Pow(x, pCaptured),
                [new CandidateEquationParam("scale_a", a, EstimateScaleSe(validBasis, a))],
                1));
        }

        // Affine linear model y = a*x + b
        if (includeAffineAndSaturating || data.Select(d => d.X).Distinct().Count() >= 2)
        {
            var (slope, intercept) = DescriptiveStats.FitLinear(data.Select(d => (d.X, d.Y)).ToList());
            var ast = new BinaryNode(BinaryOpKind.Add,
                new BinaryNode(BinaryOpKind.Mul, new ConstNode(slope), new VarNode(independentVar)),
                new ConstNode(intercept));
            candidates.Add((
                "hyp_affine",
                "Линейная со смещением (y = a·x + b)",
                $"{dependentVar} = {slope:G4}·{independentVar} + {intercept:G4}",
                1.0,
                ast,
                x => slope * x + intercept,
                [new CandidateEquationParam("slope", slope, 0.0), new CandidateEquationParam("intercept", intercept, 0.0)],
                2));
        }

        // Free log-log fitted power law (only if positive x and y and >= 3 distinct x)
        if (data.All(d => d.X > 0 && d.Y > 0) && data.Select(d => Math.Round(d.X, 6)).Distinct().Count() >= 3)
        {
            var (pFree, aFree) = DescriptiveStats.FitLogLogPowerLaw(data.Select(d => (d.X, d.Y)).ToList());
            var ast = new BinaryNode(BinaryOpKind.Mul, new ConstNode(aFree),
                new BinaryNode(BinaryOpKind.Pow, new VarNode(independentVar), new ConstNode(pFree)));
            candidates.Add((
                "hyp_free_power",
                $"Свободная степенная регрессия (p={pFree:F3})",
                $"{dependentVar} = {aFree:G4} · {independentVar}^{pFree:F3}",
                pFree,
                ast,
                x => aFree * Math.Pow(x, pFree),
                [new CandidateEquationParam("a", aFree, 0.0), new CandidateEquationParam("exponent_p", pFree, 0.0)],
                2));
        }

        // Saturating hyperbola y = a*x / (b + x) + exponential decay for E21/E23
        if (includeAffineAndSaturating && data.All(d => d.X > 0))
        {
            var (bestA, bestB, bestRss) = FitSaturatingHyperbola(data);
            var ast = new UnaryNode(UnaryFnKind.SaturatingHyperbola, new VarNode(independentVar), bestA, bestB);
            candidates.Add((
                "hyp_saturating",
                "Гиперболическое насыщение (a·x/(b+x))",
                $"{dependentVar} = {bestA:G4}·{independentVar}/({bestB:G4} + {independentVar})",
                0.5,
                ast,
                x => (bestA * x) / (bestB + x),
                [new CandidateEquationParam("a", bestA, 0.0), new CandidateEquationParam("b", bestB, 0.0)],
                2));
        }

        // Evaluate RSS, AIC, BIC, and Bayesian posterior weights (BIC-based Schwarz approximation with explicit uniform prior)
        var rawScored = new List<(string Id, string Title, string Formula, double Order, ExprNode Ast, Func<double, double> Pred, IReadOnlyList<CandidateEquationParam> Params, double Rss, double Rmse, double Aic, double Bic)>();
        foreach (var c in candidates)
        {
            double rss = 0.0;
            foreach (var d in data)
            {
                double pred = c.Pred(d.X);
                if (!double.IsFinite(pred)) { rss = double.PositiveInfinity; break; }
                double err = d.Y - pred;
                rss += err * err;
            }
            if (!double.IsFinite(rss)) continue;
            double rmse = Math.Sqrt(rss / data.Count);
            double aic = DescriptiveStats.ComputeAic(data.Count, c.K, rss);
            double bic = DescriptiveStats.ComputeBic(data.Count, c.K, rss);
            rawScored.Add((c.Id, c.Title, c.Formula, c.Order, c.Ast, c.Pred, c.Params, rss, rmse, aic, bic));
        }

        if (rawScored.Count == 0) return [];

        double minBic = rawScored.Min(s => s.Bic);
        double[] unnormWeights = rawScored.Select(s => Math.Exp(-0.5 * Math.Clamp(s.Bic - minBic, 0.0, 100.0))).ToArray();
        double sumWeights = unnormWeights.Sum();

        double xMin = data.Min(d => d.X);
        double xMax = data.Max(d => d.X);

        var fits = new List<CandidateModelFit>();
        for (int i = 0; i < rawScored.Count; i++)
        {
            var s = rawScored[i];
            double post = sumWeights > 0 ? unnormWeights[i] / sumWeights : 1.0 / rawScored.Count;
            var rec = new HypothesisRecord(
                s.Id,
                authorId,
                authorKind,
                s.Title,
                s.Formula,
                independentVar,
                dependentVar,
                s.Order,
                s.Params,
                s.Rmse,
                s.Aic,
                s.Bic,
                post,
                ClaimStrength.Tentative,
                obsIds,
                [],
                ["Подогнано исключительно по наблюдаемым измерениям (равномерный априор, штраф за сложность BIC)."],
                [$"Диапазон обучения: {independentVar} ∈ [{xMin:G4}..{xMax:G4}]"],
                DateTimeOffset.UtcNow,
                createdBeforeRunId);
            fits.Add(new CandidateModelFit(rec, s.Ast, s.Pred, s.Rss, s.Rmse));
        }

        return fits.OrderByDescending(f => f.Record.PosteriorWeight).ThenBy(f => f.Rmse).ToList();
    }

    private static (double A, double B, double Rss) FitSaturatingHyperbola(
        IReadOnlyList<(double X, double Y, double Sigma, string ObsId)> data)
    {
        double maxY = Math.Max(1e-6, data.Max(d => d.Y));
        double maxX = Math.Max(1e-6, data.Max(d => d.X));
        double bestA = maxY * 1.2, bestB = maxX * 0.3, bestRss = double.PositiveInfinity;

        for (int bi = 1; bi <= 40; bi++)
        {
            double b = maxX * (0.02 * bi);
            double num = 0.0, den = 0.0;
            foreach (var d in data)
            {
                double phi = d.X / (b + d.X);
                num += phi * d.Y;
                den += phi * phi;
            }
            if (den < 1e-12) continue;
            double a = num / den;
            double rss = data.Sum(d => Math.Pow(d.Y - a * d.X / (b + d.X), 2));
            if (rss < bestRss)
            {
                bestRss = rss;
                bestA = a;
                bestB = b;
            }
        }
        return (bestA, bestB, bestRss);
    }

    private static double SafePow(double x, double p)
    {
        if (Math.Abs(p) < 1e-12) return 1.0;
        if (x <= 0 && p <= 0) return double.NaN;
        if (x < 0 && Math.Abs(p - Math.Round(p)) > 1e-9) return double.NaN;
        return Math.Pow(x, p);
    }

    private static double EstimateScaleSe(List<(double Basis, double Y, double Sigma)> pts, double a)
    {
        double info = pts.Sum(p => (p.Basis * p.Basis) / Math.Max(1e-12, p.Sigma * p.Sigma));
        return info > 0 ? Math.Sqrt(1.0 / info) : 0.0;
    }
}
