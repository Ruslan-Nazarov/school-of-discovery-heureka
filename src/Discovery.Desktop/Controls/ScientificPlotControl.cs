using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Discovery.DiscoveryEngine.Modeling;
using Discovery.Domain.Models;
using Discovery.Domain.Units;

namespace Discovery.Desktop.Controls;

/// <summary>
/// Custom vector scientific plot with error bars, multi-hypothesis curves differentiated by
/// BOTH color AND dash pattern AND marker symbol (UX-07), plus residual plot panel (UX-04).
/// Strictly bound 1:1 to ObservationRecord and HypothesisRecord values.
/// </summary>
public sealed class ScientificPlotControl : FrameworkElement
{
    private IReadOnlyList<ObservationRecord> _observations = [];
    private IReadOnlyList<CandidateModelFit> _hypotheses = [];
    private PredictionEvaluation? _evaluation;
    private string _xVar = "length";
    private string _xUnit = "m";
    private string _yUnit = "s";
    private bool _darkTheme = true;
    private bool _showResiduals = true;

    private static readonly (Color Color, DoubleCollection? Dash, string Symbol)[] SeriesStyles =
    [
        (Color.FromRgb(0xEF, 0x8B, 0x2C), null, "●"), // Orange solid
        (Color.FromRgb(0x4B, 0x84, 0xA5), new DoubleCollection { 6, 3 }, "▲"), // Blue dashed
        (Color.FromRgb(0x78, 0xB8, 0x7A), new DoubleCollection { 2, 3 }, "■"), // Green dotted
        (Color.FromRgb(0xD4, 0x70, 0x9C), new DoubleCollection { 8, 3, 2, 3 }, "◆") // Magenta dash-dot
    ];

    public void SetData(
        IReadOnlyList<ObservationRecord> observations,
        IReadOnlyList<CandidateModelFit> hypotheses,
        PredictionEvaluation? evaluation,
        string xVar,
        string xUnit,
        string yUnit,
        bool darkTheme = true,
        bool showResiduals = true)
    {
        _observations = observations;
        _hypotheses = hypotheses;
        _evaluation = evaluation;
        _xVar = xVar;
        _xUnit = xUnit;
        _yUnit = yUnit;
        _darkTheme = darkTheme;
        _showResiduals = showResiduals;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth > 10 ? ActualWidth : 640;
        double h = ActualHeight > 10 ? ActualHeight : 280;

        Color bg = _darkTheme ? Color.FromRgb(0x1B, 0x20, 0x25) : Color.FromRgb(0xF2, 0xED, 0xE3);
        Color fg = _darkTheme ? Color.FromRgb(0xF2, 0xED, 0xE3) : Color.FromRgb(0x22, 0x28, 0x2D);
        Color grid = _darkTheme ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(40, 0, 0, 0);

        dc.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(Color.FromRgb(0x4B, 0x84, 0xA5)), 1), new Rect(0, 0, w, h));

        double splitX = _showResiduals && _evaluation is not null && _evaluation.Residuals.Count > 0 ? w * 0.68 : w;
        Rect mainPlot = new(56, 28, Math.Max(80, splitX - 74), Math.Max(60, h - 66));
        DrawMainChart(dc, mainPlot, fg, grid);

        if (_showResiduals && _evaluation is not null && _evaluation.Residuals.Count > 0)
        {
            Rect resPlot = new(splitX + 38, 28, Math.Max(60, w - splitX - 54), Math.Max(60, h - 66));
            DrawResidualChart(dc, resPlot, fg, grid);
        }
    }

    private void DrawMainChart(DrawingContext dc, Rect rect, Color fg, Color gridColor)
    {
        var points = _observations
            .Where(o => o.Conditions.ContainsKey(_xVar))
            .Select(o => (
                X: UnitConverter.Convert(o.Conditions[_xVar].ToSiValue(), o.Conditions[_xVar].Unit, _xUnit),
                XSi: o.Conditions[_xVar].ToSiValue(),
                Y: o.Observed.ToSiValue(),
                Unc: o.Observed.ToSiUncertainty(),
                o.IsHeldOut,
                o.IsOutlierExcluded))
            .ToList();

        var gridPen = new Pen(new SolidColorBrush(gridColor), 1);
        var axisPen = new Pen(new SolidColorBrush(fg), 1.4);
        dc.DrawRectangle(null, axisPen, rect);

        if (points.Count == 0)
        {
            DrawText(dc, "Нет измерений. Нажмите «Измерить» или запустите ИИ-учёного.", rect.Left + 16, rect.Top + rect.Height * 0.45, fg, 13);
            return;
        }

        double xMin = points.Min(p => p.X);
        double xMax = points.Max(p => p.X);
        if (Math.Abs(xMax - xMin) < 1e-6) { xMin -= 0.5; xMax += 0.5; }
        double xPad = (xMax - xMin) * 0.1;
        xMin -= xPad; xMax += xPad;

        double yMin = points.Min(p => p.Y - p.Unc);
        double yMax = points.Max(p => p.Y + p.Unc);
        if (Math.Abs(yMax - yMin) < 1e-6) { yMin -= 0.5; yMax += 0.5; }
        double yPad = (yMax - yMin) * 0.14;
        yMin -= yPad; yMax += yPad;

        double MapX(double x) => rect.Left + (x - xMin) / (xMax - xMin) * rect.Width;
        double MapY(double y) => rect.Bottom - (y - yMin) / (yMax - yMin) * rect.Height;

        // Grid + ticks
        for (int i = 0; i <= 4; i++)
        {
            double gy = rect.Bottom - rect.Height * i / 4.0;
            double yVal = yMin + (yMax - yMin) * i / 4.0;
            dc.DrawLine(gridPen, new Point(rect.Left, gy), new Point(rect.Right, gy));
            DrawText(dc, yVal.ToString("G3", CultureInfo.InvariantCulture), 6, gy - 8, fg, 11);

            double gx = rect.Left + rect.Width * i / 4.0;
            double xVal = xMin + (xMax - xMin) * i / 4.0;
            dc.DrawLine(gridPen, new Point(gx, rect.Top), new Point(gx, rect.Bottom));
            DrawText(dc, xVal.ToString("G3", CultureInfo.InvariantCulture), gx - 14, rect.Bottom + 5, fg, 11);
        }

        DrawText(dc, $"{_xVar} ({_xUnit})", rect.Left + rect.Width * 0.42, rect.Bottom + 20, fg, 12, FontWeights.SemiBold);
        DrawText(dc, $"Измерение ({_yUnit})", rect.Left, 6, fg, 12, FontWeights.SemiBold);

        // Draw candidate hypothesis curves with distinct colors + dash styles (UX-07)
        double xMinSi = points.Min(p => p.XSi);
        double xMaxSi = points.Max(p => p.XSi);
        if (Math.Abs(xMaxSi - xMinSi) < 1e-9) { xMinSi *= 0.8; xMaxSi *= 1.2; }

        int maxCurves = Math.Min(3, _hypotheses.Count);
        for (int hi = maxCurves - 1; hi >= 0; hi--)
        {
            var hyp = _hypotheses[hi];
            var style = SeriesStyles[hi % SeriesStyles.Length];
            var pen = new Pen(new SolidColorBrush(style.Color), hi == 0 ? 2.4 : 1.7)
            {
                DashStyle = style.Dash is null ? DashStyles.Solid : new DashStyle(style.Dash, 0)
            };

            // Uncertainty band for top hypothesis
            if (hi == 0 && hyp.Rmse > 0 && double.IsFinite(hyp.Rmse))
            {
                var bandBrush = new SolidColorBrush(Color.FromArgb(38, style.Color.R, style.Color.G, style.Color.B));
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    var upper = new List<Point>();
                    var lower = new List<Point>();
                    for (int s = 0; s <= 32; s++)
                    {
                        double xSi = xMinSi + (xMaxSi - xMinSi) * s / 32.0;
                        double xDisp = xMin + (xMax - xMin) * s / 32.0;
                        double yPred = hyp.PredictFn(xSi);
                        if (!double.IsFinite(yPred)) continue;
                        upper.Add(new Point(MapX(xDisp), Math.Clamp(MapY(yPred + 2.0 * hyp.Rmse), rect.Top, rect.Bottom)));
                        lower.Add(new Point(MapX(xDisp), Math.Clamp(MapY(yPred - 2.0 * hyp.Rmse), rect.Top, rect.Bottom)));
                    }
                    if (upper.Count >= 2)
                    {
                        ctx.BeginFigure(upper[0], true, true);
                        for (int k = 1; k < upper.Count; k++) ctx.LineTo(upper[k], false, false);
                        for (int k = lower.Count - 1; k >= 0; k--) ctx.LineTo(lower[k], false, false);
                    }
                }
                dc.DrawGeometry(bandBrush, null, geo);
            }

            Point? prevPt = null;
            for (int s = 0; s <= 48; s++)
            {
                double xSi = xMinSi + (xMaxSi - xMinSi) * s / 48.0;
                double xDisp = xMin + (xMax - xMin) * s / 48.0;
                double yPred = hyp.PredictFn(xSi);
                if (!double.IsFinite(yPred)) { prevPt = null; continue; }
                double py = MapY(yPred);
                if (py < rect.Top - 20 || py > rect.Bottom + 20) { prevPt = null; continue; }
                var pt = new Point(MapX(xDisp), py);
                if (prevPt.HasValue) dc.DrawLine(pen, prevPt.Value, pt);
                prevPt = pt;
            }

            DrawText(dc, $"{style.Symbol} {hyp.Record.FormulaExpression} (P={hyp.Record.PosteriorWeight:F2})",
                rect.Left + 8, rect.Top + 6 + hi * 15, style.Color, 11, FontWeights.SemiBold);
        }

        // Draw observation points & error bars
        var trainBrush = new SolidColorBrush(Color.FromRgb(0x4B, 0x84, 0xA5));
        var heldBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x8B, 0x2C));
        var errPen = new Pen(new SolidColorBrush(fg), 1.2);

        foreach (var p in points)
        {
            double px = MapX(p.X);
            double py = MapY(p.Y);
            double pyTop = MapY(p.Y + p.Unc);
            double pyBot = MapY(p.Y - p.Unc);

            dc.DrawLine(errPen, new Point(px, pyTop), new Point(px, pyBot));
            dc.DrawLine(errPen, new Point(px - 3, pyTop), new Point(px + 3, pyTop));
            dc.DrawLine(errPen, new Point(px - 3, pyBot), new Point(px + 3, pyBot));

            if (p.IsOutlierExcluded)
            {
                dc.DrawLine(errPen, new Point(px - 4, py - 4), new Point(px + 4, py + 4));
                dc.DrawLine(errPen, new Point(px - 4, py + 4), new Point(px + 4, py - 4));
            }
            else if (p.IsHeldOut)
            {
                var diamond = new StreamGeometry();
                using (var ctx = diamond.Open())
                {
                    ctx.BeginFigure(new Point(px, py - 5), true, true);
                    ctx.LineTo(new Point(px + 5, py), true, false);
                    ctx.LineTo(new Point(px, py + 5), true, false);
                    ctx.LineTo(new Point(px - 5, py), true, false);
                }
                dc.DrawGeometry(heldBrush, errPen, diamond);
            }
            else
            {
                dc.DrawEllipse(trainBrush, errPen, new Point(px, py), 4.0, 4.0);
            }
        }
    }

    private void DrawResidualChart(DrawingContext dc, Rect rect, Color fg, Color gridColor)
    {
        var axisPen = new Pen(new SolidColorBrush(fg), 1.3);
        dc.DrawRectangle(null, axisPen, rect);
        DrawText(dc, "Остатки (e = obs - pred)", rect.Left, 6, fg, 12, FontWeights.SemiBold);

        var res = _evaluation!.Residuals;
        double maxAbs = Math.Max(1e-4, res.Max(r => Math.Abs(r.ResidualSi) + r.UncertaintySi) * 1.2);
        double midY = rect.Top + rect.Height * 0.5;
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0xEF, 0x8B, 0x2C)), 1.2) { DashStyle = DashStyles.Dash },
            new Point(rect.Left, midY), new Point(rect.Right, midY));

        var barPen = new Pen(new SolidColorBrush(Color.FromRgb(0x4B, 0x84, 0xA5)), 2.2);
        var dotBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x8B, 0x2C));
        for (int i = 0; i < res.Count; i++)
        {
            double px = rect.Left + (i + 0.5) / res.Count * rect.Width;
            double py = midY - (res[i].ResidualSi / maxAbs) * (rect.Height * 0.45);
            dc.DrawLine(barPen, new Point(px, midY), new Point(px, py));
            dc.DrawEllipse(dotBrush, axisPen, new Point(px, py), 4, 4);
        }
    }

    private static void DrawText(DrawingContext dc, string text, double x, double y, Color color, double size, FontWeight? weight = null)
    {
        var ft = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal),
            size,
            new SolidColorBrush(color),
            1.25);
        dc.DrawText(ft, new Point(x, y));
    }
}
