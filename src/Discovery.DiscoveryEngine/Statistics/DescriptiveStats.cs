using System;
using System.Collections.Generic;
using System.Linq;

namespace Discovery.DiscoveryEngine.Statistics;

public sealed record DescriptiveSummary(
    int Count,
    double Mean,
    double Median,
    double StandardDeviation,
    double StandardError,
    double Ci95HalfWidth,
    string IntervalAssumption);

public static class DescriptiveStats
{
    public static DescriptiveSummary Summarize(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
            return new DescriptiveSummary(0, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, "Нет данных");

        double mean = values.Average();
        var sorted = values.OrderBy(v => v).ToArray();
        double median = sorted.Length % 2 == 1
            ? sorted[sorted.Length / 2]
            : 0.5 * (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]);

        if (values.Count == 1)
        {
            return new DescriptiveSummary(1, mean, median, 0.0, double.NaN, double.NaN,
                "n=1: статистический 95% доверительный интервал не определён без повторных измерений");
        }

        double sumSq = values.Sum(v => (v - mean) * (v - mean));
        double sd = Math.Sqrt(sumSq / (values.Count - 1));
        double se = sd / Math.Sqrt(values.Count);
        // Student-t approximation for 95% CI when n >= 2 (independent replicates assumption)
        double tCrit = values.Count switch
        {
            2 => 12.706,
            3 => 4.303,
            4 => 3.182,
            5 => 2.776,
            <= 10 => 2.262,
            <= 30 => 2.045,
            _ => 1.96
        };
        return new DescriptiveSummary(
            values.Count, mean, median, sd, se, tCrit * se,
            $"t-интервал (n={values.Count}, t={tCrit:F3}, допущение независимости и нормальности остатков)");
    }

    public static (double Exponent, double Scale) FitLogLogPowerLaw(IReadOnlyList<(double X, double Y)> points)
    {
        var valid = points.Where(p => p.X > 0 && p.Y > 0).ToList();
        if (valid.Count < 2)
            throw new ArgumentException("Для степенной регрессии требуется >= 2 положительных точки с разными X.");

        double[] xs = valid.Select(p => Math.Log(p.X)).ToArray();
        double[] ys = valid.Select(p => Math.Log(p.Y)).ToArray();
        double xm = xs.Average();
        double ym = ys.Average();
        double den = xs.Sum(x => (x - xm) * (x - xm));
        if (den < 1e-12)
            throw new ArgumentException("Невозможно оценить показатель степени при одинаковых значениях X.");

        double p = xs.Zip(ys, (x, y) => (x - xm) * (y - ym)).Sum() / den;
        double a = Math.Exp(ym - p * xm);
        return (p, a);
    }

    public static (double Slope, double Intercept) FitLinear(IReadOnlyList<(double X, double Y)> points)
    {
        if (points.Count < 2) return (0.0, points.Count == 1 ? points[0].Y : 0.0);
        double xm = points.Average(p => p.X);
        double ym = points.Average(p => p.Y);
        double den = points.Sum(p => (p.X - xm) * (p.X - xm));
        if (den < 1e-12) return (0.0, ym);
        double slope = points.Sum(p => (p.X - xm) * (p.Y - ym)) / den;
        return (slope, ym - slope * xm);
    }

    public static double ComputeAic(int n, int kParams, double rss)
    {
        double safeRss = Math.Max(rss, 1e-15);
        return n * Math.Log(safeRss / Math.Max(1, n)) + 2.0 * kParams;
    }

    public static double ComputeBic(int n, int kParams, double rss)
    {
        double safeRss = Math.Max(rss, 1e-15);
        return n * Math.Log(safeRss / Math.Max(1, n)) + kParams * Math.Log(Math.Max(2, n));
    }
}
