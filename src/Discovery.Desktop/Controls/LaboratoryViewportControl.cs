using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Discovery.Domain.Models;

namespace Discovery.Desktop.Controls;

/// <summary>
/// Interactive 2.5D isometric historical cabinet and live apparatus simulation renderer.
/// Strictly subscribed to VisualApparatusState computed by PhysicalTruthEngine (UX-05, UX-08, UX-10, R02).
/// Supports distinct physical installations for all 24 experiments E01..E24, interactive bob angle drag,
/// side-by-side dual pendulum mass comparison, force vectors, and scale zoom.
/// </summary>
public sealed class LaboratoryViewportControl : FrameworkElement
{
    private VisualApparatusState _state = new(0, "E01", 0.08, 0, 1, 0, 2.0, 0, 0, 0, 0, 293.15, false);
    private VisualApparatusState? _comparisonState;
    private IReadOnlyList<ApparatusItemPlacement> _benchItems = [];
    private int _eraYear = 1600;
    private string _instrumentName = "Хронометр";
    private double _zoom = 1.0;
    private bool _showVectors = true;
    private bool _dualPendulumMode = false;
    private bool _darkTheme = true;
    private bool _reducedMotion = false;
    private bool _isDraggingBob = false;
    private Point _pivotScreen = new(320, 95);

    public event Action<double>? PendulumAngleDraggedDeg;
    public event Action<string>? BenchInstrumentClicked;

    public LaboratoryViewportControl()
    {
        Focusable = true;
        ClipToBounds = true;
        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
    }

    public void UpdateScene(
        VisualApparatusState state,
        int eraYear,
        string instrumentName,
        IReadOnlyList<ApparatusItemPlacement> benchItems,
        double zoom = 1.0,
        bool showVectors = true,
        bool dualPendulumMode = false,
        VisualApparatusState? comparisonState = null,
        bool darkTheme = true,
        bool reducedMotion = false)
    {
        _state = state;
        _eraYear = eraYear;
        _instrumentName = instrumentName;
        _benchItems = benchItems;
        _zoom = Math.Clamp(zoom, 0.75, 2.4);
        _showVectors = showVectors;
        _dualPendulumMode = dualPendulumMode;
        _comparisonState = comparisonState;
        _darkTheme = darkTheme;
        _reducedMotion = reducedMotion;
        InvalidateVisual();
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        var pos = e.GetPosition(this);
        if (_state.ExperimentCode is "E01" or "E10" or "E24")
        {
            _isDraggingBob = true;
            CaptureMouse();
            UpdateDraggedAngle(pos);
        }
        else
        {
            // Check bench item hit
            foreach (var item in _benchItems)
            {
                if (Math.Abs(pos.X - item.X) < 55 && Math.Abs(pos.Y - item.Y) < 40)
                {
                    BenchInstrumentClicked?.Invoke(item.CatalogId);
                    break;
                }
            }
        }
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingBob || e.LeftButton != MouseButtonState.Pressed) return;
        UpdateDraggedAngle(e.GetPosition(this));
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDraggingBob)
        {
            _isDraggingBob = false;
            ReleaseMouseCapture();
        }
    }

    private void UpdateDraggedAngle(Point pos)
    {
        double dx = pos.X - _pivotScreen.X;
        double dy = Math.Max(20.0, pos.Y - _pivotScreen.Y);
        double deg = Math.Clamp(Math.Abs(Math.Atan2(dx, dy) * 180.0 / Math.PI), 2.0, 80.0);
        PendulumAngleDraggedDeg?.Invoke(Math.Round(deg, 1));
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth > 20 ? ActualWidth : 700;
        double h = ActualHeight > 20 ? ActualHeight : 380;

        DrawIsometricCabinet(dc, w, h);

        dc.PushTransform(new ScaleTransform(_zoom, _zoom, w * 0.5, h * 0.48));
        DrawApparatus(dc, w, h);
        dc.Pop();

        DrawPlacedBenchItems(dc, w, h);
        DrawHudOverlay(dc, w, h);
    }

    private void DrawIsometricCabinet(DrawingContext dc, double w, double h)
    {
        // Era lighting atmosphere
        Color wallTop = _eraYear switch
        {
            <= 1600 => Color.FromRgb(0x2B, 0x22, 0x1A), // warm candle oak
            <= 1650 => Color.FromRgb(0x26, 0x29, 0x2E), // stone studio
            <= 1750 => Color.FromRgb(0x1E, 0x2A, 0x35), // blue salon
            <= 1850 => Color.FromRgb(0x2B, 0x24, 0x20), // brass/gas lamp
            _ => Color.FromRgb(0x1A, 0x22, 0x2A)        // 1900 laboratory
        };
        Color wallBottom = _darkTheme ? Color.FromRgb(0x16, 0x1A, 0x1E) : Color.FromRgb(0x45, 0x3D, 0x34);
        dc.DrawRectangle(new LinearGradientBrush(wallTop, wallBottom, 90), null, new Rect(0, 0, w, h));

        // Isometric window on left wall with soft beam & dust motes
        var winPoly = new StreamGeometry();
        using (var ctx = winPoly.Open())
        {
            ctx.BeginFigure(new Point(w * 0.05, h * 0.08), true, true);
            ctx.LineTo(new Point(w * 0.22, h * 0.14), true, false);
            ctx.LineTo(new Point(w * 0.22, h * 0.55), true, false);
            ctx.LineTo(new Point(w * 0.05, h * 0.52), true, false);
        }
        Color windowTint = _eraYear <= 1650 ? Color.FromArgb(65, 239, 175, 95) : Color.FromArgb(60, 125, 185, 225);
        dc.DrawGeometry(new SolidColorBrush(windowTint), new Pen(new SolidColorBrush(Color.FromRgb(0x6D, 0x5B, 0x45)), 2), winPoly);

        // Volumetric sun/candle light cone
        var beam = new StreamGeometry();
        using (var ctx = beam.Open())
        {
            ctx.BeginFigure(new Point(w * 0.22, h * 0.14), true, true);
            ctx.LineTo(new Point(w * 0.65, h * 0.72), true, false);
            ctx.LineTo(new Point(w * 0.35, h * 0.75), true, false);
            ctx.LineTo(new Point(w * 0.22, h * 0.55), true, false);
        }
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(20, 242, 220, 170)), null, beam);

        // 2.5D Isometric wooden laboratory table
        double tableTopY = h * 0.72;
        var tableGeo = new StreamGeometry();
        using (var ctx = tableGeo.Open())
        {
            ctx.BeginFigure(new Point(w * 0.08, tableTopY + 18), true, true);
            ctx.LineTo(new Point(w * 0.22, tableTopY - 22), true, false);
            ctx.LineTo(new Point(w * 0.88, tableTopY - 22), true, false);
            ctx.LineTo(new Point(w * 0.94, tableTopY + 18), true, false);
        }
        var woodBrush = new LinearGradientBrush(Color.FromRgb(0x5E, 0x41, 0x2B), Color.FromRgb(0x3D, 0x28, 0x19), 90);
        dc.DrawGeometry(woodBrush, new Pen(new SolidColorBrush(Color.FromRgb(0x8C, 0x62, 0x39)), 1.5), tableGeo);
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x2D, 0x1E, 0x13)), null,
            new Rect(w * 0.08, tableTopY + 18, w * 0.86, h - tableTopY - 18));

        // Ambient animated dust particles (skipped if reducedMotion)
        if (!_reducedMotion)
        {
            var dustBrush = new SolidColorBrush(Color.FromArgb(75, 242, 237, 227));
            for (int i = 0; i < 12; i++)
            {
                double px = w * (0.14 + 0.55 * ((i * 0.37 + _state.SimTimeSeconds * 0.03) % 1.0));
                double py = h * (0.18 + 0.50 * ((i * 0.61 + Math.Sin(_state.SimTimeSeconds + i) * 0.04) % 1.0));
                dc.DrawEllipse(dustBrush, null, new Point(px, py), 1.6, 1.6);
            }
        }
    }

    private void DrawApparatus(DrawingContext dc, double w, double h)
    {
        var brassPen = new Pen(new SolidColorBrush(Color.FromRgb(0xD4, 0xA2, 0x4C)), 3.0);
        var brassBrush = new LinearGradientBrush(Color.FromRgb(0xE8, 0xBF, 0x6A), Color.FromRgb(0x9E, 0x72, 0x2B), 45);
        var blueBrush = new SolidColorBrush(Color.FromRgb(0x4B, 0x84, 0xA5));
        var orangeBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x8B, 0x2C));
        var creamPen = new Pen(new SolidColorBrush(Color.FromRgb(0xF2, 0xED, 0xE3)), 1.6);
        double floorY = h * 0.72;
        double cx = w * 0.50;

        switch (_state.ExperimentCode.ToUpperInvariant())
        {
            case "E01":
            case "E10":
            case "E24":
            {
                double pivotY = h * 0.14;
                _pivotScreen = new Point(cx, pivotY);
                double maxLenPx = Math.Min(h * 0.50, 210);
                double lengthM = _state.ExtraChannels is not null && _state.ExtraChannels.TryGetValue("length", out double lVal) ? lVal : 1.0;
                double rodPx = Math.Clamp(60 + lengthM * 48, 55, maxLenPx);

                // Brass stand & protractor arc
                dc.DrawLine(brassPen, new Point(cx - 85, floorY), new Point(cx - 85, pivotY - 8));
                dc.DrawLine(brassPen, new Point(cx - 90, pivotY), new Point(cx + 80, pivotY));
                dc.DrawEllipse(brassBrush, creamPen, new Point(cx, pivotY), 6, 6);

                // Protractor tick arc
                for (int deg = -60; deg <= 60; deg += 15)
                {
                    double r = deg * Math.PI / 180.0;
                    double rx = cx + 44 * Math.Sin(r);
                    double ry = pivotY + 44 * Math.Cos(r);
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(140, 242, 237, 227)), null, new Point(rx, ry), 1.5, 1.5);
                }

                // Vertical reference dashed line
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(100, 242, 237, 227)), 1) { DashStyle = DashStyles.Dash },
                    new Point(cx, pivotY), new Point(cx, pivotY + rodPx + 18));

                DrawSinglePendulum(dc, cx, pivotY, rodPx, _state.PrimaryAngleRad, orangeBrush, creamPen, "Груз 1");

                // Side-by-side heavy vs light bob comparison (05_DESIGN_UX.md §9)
                if (_dualPendulumMode && _comparisonState is not null)
                {
                    DrawSinglePendulum(dc, cx + 115, pivotY, rodPx, _comparisonState.PrimaryAngleRad, blueBrush, creamPen, "Груз 2 (×5 массы)", radius: 19);
                    dc.DrawLine(brassPen, new Point(cx + 75, pivotY), new Point(cx + 145, pivotY));
                }

                if (_showVectors)
                {
                    double bx = cx + rodPx * Math.Sin(_state.PrimaryAngleRad);
                    double by = pivotY + rodPx * Math.Cos(_state.PrimaryAngleRad);
                    double vx = _state.Velocity * Math.Cos(_state.PrimaryAngleRad) * 18.0;
                    double vy = -_state.Velocity * Math.Sin(_state.PrimaryAngleRad) * 18.0;
                    DrawArrow(dc, new Point(bx, by), new Point(bx + vx, by + vy), Color.FromRgb(0x4B, 0x84, 0xA5), "v");
                }
                break;
            }

            case "E02": // Inclined plane
            {
                double alpha = _state.PrimaryAngleRad;
                double trackLen = 280;
                Point topPt = new(cx - 130, floorY - trackLen * Math.Sin(alpha) - 10);
                Point botPt = new(cx - 130 + trackLen * Math.Cos(alpha), floorY - 10);
                dc.DrawLine(new Pen(brassBrush, 7), topPt, botPt);
                dc.DrawLine(brassPen, new Point(topPt.X, floorY), topPt);
                double frac = _state.GaugeNormalized;
                Point ballCenter = new(topPt.X + (botPt.X - topPt.X) * frac, topPt.Y + (botPt.Y - topPt.Y) * frac - 14);
                dc.DrawEllipse(orangeBrush, creamPen, ballCenter, 14, 14);
                // Rotation spoke line
                dc.DrawLine(creamPen, ballCenter, new Point(ballCenter.X + 11 * Math.Cos(_state.SecondaryAngleRad), ballCenter.Y + 11 * Math.Sin(_state.SecondaryAngleRad)));
                break;
            }

            case "E03": // Free fall tower
            {
                double hMax = Math.Max(0.5, _state.SecondaryPosition);
                double yFrac = Math.Clamp(_state.PrimaryPosition / hMax, 0, 1);
                dc.DrawLine(brassPen, new Point(cx - 45, h * 0.14), new Point(cx - 45, floorY));
                double ballY = floorY - 16 - yFrac * (floorY - h * 0.18);
                dc.DrawEllipse(orangeBrush, creamPen, new Point(cx, ballY), 15, 15);
                if (_showVectors)
                    DrawArrow(dc, new Point(cx, ballY), new Point(cx, Math.Min(floorY, ballY + Math.Abs(_state.Velocity) * 4.5 + 15)), Color.FromRgb(0xEF, 0x8B, 0x2C), "v");
                break;
            }

            case "E04": // Lever and moments
            {
                Point fulcrum = new(cx, floorY - 70);
                dc.DrawLine(brassPen, new Point(cx, floorY), fulcrum);
                double a = _state.PrimaryAngleRad;
                double halfBeam = 140;
                Point leftEnd = new(cx - halfBeam * Math.Cos(a), fulcrum.Y - halfBeam * Math.Sin(a));
                Point rightEnd = new(cx + halfBeam * Math.Cos(a), fulcrum.Y + halfBeam * Math.Sin(a));
                dc.DrawLine(new Pen(brassBrush, 6), leftEnd, rightEnd);
                dc.DrawRectangle(orangeBrush, creamPen, new Rect(leftEnd.X - 15, leftEnd.Y + 12, 30, 24));
                dc.DrawRectangle(blueBrush, creamPen, new Rect(rightEnd.X - 15, rightEnd.Y + 12, 30, 24));
                break;
            }

            case "E05": // Friction sled & spring dynamometer
            {
                double xShift = Math.Clamp(_state.PrimaryPosition, 0, 1) * 140;
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x88, 0x6A, 0x4B)), creamPen, new Rect(cx - 160, floorY - 8, 320, 8));
                dc.DrawRectangle(orangeBrush, creamPen, new Rect(cx - 110 + xShift, floorY - 52, 68, 44));
                DrawArrow(dc, new Point(cx - 42 + xShift, floorY - 30), new Point(cx + 35 + xShift, floorY - 30), Color.FromRgb(0x4B, 0x84, 0xA5), "F");
                break;
            }

            case "E06":
            case "E07":
            case "E08": // Hydrostatics, Communicating vessels, Buoyancy
            {
                double h1 = Math.Clamp(_state.PrimaryPosition, 0.1, 1.0) * 120;
                double h2 = _state.ExperimentCode == "E07" ? Math.Clamp(_state.SecondaryPosition, 0.1, 1.0) * 120 : h1;
                var glassPen = new Pen(new SolidColorBrush(Color.FromRgb(0xC8, 0xE2, 0xEE)), 2.5);
                dc.DrawRectangle(null, glassPen, new Rect(cx - 95, floorY - 155, 65, 155));
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(160, 75, 132, 165)), null, new Rect(cx - 93, floorY - h1, 61, h1));
                dc.DrawRectangle(null, glassPen, new Rect(cx + 25, floorY - 155, 95, 155));
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(160, 239, 139, 44)), null, new Rect(cx + 27, floorY - h2, 91, h2));
                dc.DrawLine(glassPen, new Point(cx - 30, floorY - 12), new Point(cx + 25, floorY - 12));
                if (_state.ExperimentCode == "E08")
                {
                    double subY = floorY - h1 + Math.Clamp(_state.PrimaryPosition, 0, 1) * 45 - 20;
                    dc.DrawRectangle(orangeBrush, creamPen, new Rect(cx - 75, subY, 26, 26));
                }
                break;
            }

            case "E09": // Gas piston cylinder
            {
                double pistonH = Math.Clamp(_state.PrimaryPosition * 70, 28, 150);
                var glassPen = new Pen(new SolidColorBrush(Color.FromRgb(0xC8, 0xE2, 0xEE)), 2.5);
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(65, 75, 132, 165)), glassPen, new Rect(cx - 48, floorY - 165, 96, 165));
                dc.DrawRectangle(brassBrush, creamPen, new Rect(cx - 46, floorY - pistonH - 14, 92, 14));
                dc.DrawLine(brassPen, new Point(cx, floorY - pistonH - 14), new Point(cx, floorY - 195));
                break;
            }

            case "E11":
            case "E12": // Electroscope / Coulomb torsion
            {
                double leafAngle = Math.Clamp(Math.Abs(_state.PrimaryAngleRad), 0.05, 0.85);
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromRgb(0xC8, 0xE2, 0xEE)), 2.5), new Point(cx, floorY - 75), 62, 62);
                dc.DrawLine(brassPen, new Point(cx, floorY - 155), new Point(cx, floorY - 82));
                dc.DrawEllipse(brassBrush, creamPen, new Point(cx, floorY - 158), 14, 8);
                Point topLeaf = new(cx, floorY - 82);
                dc.DrawLine(new Pen(orangeBrush, 3), topLeaf, new Point(cx - 42 * Math.Sin(leafAngle), topLeaf.Y + 42 * Math.Cos(leafAngle)));
                dc.DrawLine(new Pen(orangeBrush, 3), topLeaf, new Point(cx + 42 * Math.Sin(leafAngle), topLeaf.Y + 42 * Math.Cos(leafAngle)));
                break;
            }

            case "E13":
            case "E14":
            case "E22": // Optics / Photometry bench
            {
                dc.DrawLine(brassPen, new Point(cx - 170, floorY - 20), new Point(cx + 170, floorY - 20));
                // Source candle/lamp
                dc.DrawEllipse(orangeBrush, null, new Point(cx - 145, floorY - 78), 9, 13);
                // Lens/Prism
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(120, 165, 220, 245)), creamPen, new Point(cx, floorY - 78), 11, 52);
                // Optical rays
                var rayPen = new Pen(new SolidColorBrush(Color.FromRgb(0xEF, 0xB8, 0x3C)), 2);
                dc.DrawLine(rayPen, new Point(cx - 145, floorY - 78), new Point(cx, floorY - 108));
                dc.DrawLine(rayPen, new Point(cx - 145, floorY - 78), new Point(cx, floorY - 48));
                dc.DrawLine(rayPen, new Point(cx, floorY - 108), new Point(cx + 130, floorY - 78));
                dc.DrawLine(rayPen, new Point(cx, floorY - 48), new Point(cx + 130, floorY - 78));
                break;
            }

            case "E15":
            case "E16": // Spring static & oscillator
            {
                double extPx = 75 + Math.Clamp(_state.PrimaryPosition * 220, -35, 110);
                double topY = h * 0.16;
                dc.DrawLine(brassPen, new Point(cx - 60, topY), new Point(cx + 60, topY));
                DrawHelicalSpring(dc, cx, topY, topY + extPx, 10, 16);
                dc.DrawRectangle(orangeBrush, creamPen, new Rect(cx - 22, topY + extPx, 44, 34));
                break;
            }

            case "E17":
            case "E23": // Electric circuit & statistical rig
            {
                dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(0xD4, 0xA2, 0x4C)), 3), new Rect(cx - 130, floorY - 140, 260, 110));
                dc.DrawEllipse(blueBrush, creamPen, new Point(cx, floorY - 140), 30, 30);
                double needleAngle = Math.Clamp(_state.GaugeNormalized * 1.1, -1.1, 1.1) - Math.PI * 0.5;
                dc.DrawLine(new Pen(orangeBrush, 2.5), new Point(cx, floorY - 140), new Point(cx + 22 * Math.Cos(needleAngle), floorY - 140 + 22 * Math.Sin(needleAngle)));
                break;
            }

            case "E18":
            case "E19":
            case "E21": // Calorimeter / Joule paddle / Cooling beaker
            {
                dc.DrawRectangle(brassBrush, creamPen, new Rect(cx - 58, floorY - 125, 116, 125));
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(140, 75, 132, 165)), null, new Rect(cx - 50, floorY - 105, 100, 95));
                // Mercury thermometer column
                double tempFrac = Math.Clamp((_state.TemperatureK - 273.15) / 100.0, 0.05, 1.0);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x30, 0x35, 0x3B)), creamPen, new Rect(cx + 80, floorY - 165, 14, 155));
                dc.DrawRectangle(orangeBrush, null, new Rect(cx + 83, floorY - 15 - tempFrac * 135, 8, tempFrac * 135));
                break;
            }

            case "E20": // 2D Brownian motion microscope reticle
            {
                Point scopeCenter = new(cx, floorY - 105);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x12, 0x19, 0x20)), new Pen(brassBrush, 8), scopeCenter, 92, 92);
                if (_state.ParticlePositions is not null)
                {
                    foreach (var (px, py) in _state.ParticlePositions)
                    {
                        dc.DrawEllipse(orangeBrush, null, new Point(scopeCenter.X + px * 75, scopeCenter.Y + py * 75), 3.2, 3.2);
                    }
                }
                break;
            }
        }
    }

    private void DrawSinglePendulum(DrawingContext dc, double pivotX, double pivotY, double rodPx, double angleRad, Brush bobBrush, Pen outline, string label, double radius = 15)
    {
        double bx = pivotX + rodPx * Math.Sin(angleRad);
        double by = pivotY + rodPx * Math.Cos(angleRad);
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0xD8, 0xD2, 0xC5)), 2.2), new Point(pivotX, pivotY), new Point(bx, by));
        dc.DrawEllipse(bobBrush, outline, new Point(bx, by), radius, radius);
        DrawText(dc, label, bx - 20, by + radius + 4, Color.FromRgb(0xF2, 0xED, 0xE3), 10);
    }

    private static void DrawHelicalSpring(DrawingContext dc, double cx, double yTop, double yBot, int coils, double width)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(cx, yTop), false, false);
            for (int i = 1; i < coils; i++)
            {
                double y = yTop + (yBot - yTop) * i / coils;
                double x = cx + (i % 2 == 0 ? -width : width);
                ctx.LineTo(new Point(x, y), true, false);
            }
            ctx.LineTo(new Point(cx, yBot), true, false);
        }
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(0xC5, 0xCC, 0xD2)), 2.4), geo);
    }

    private static void DrawArrow(DrawingContext dc, Point from, Point to, Color c, string label)
    {
        var pen = new Pen(new SolidColorBrush(c), 2.2);
        dc.DrawLine(pen, from, to);
        dc.DrawEllipse(new SolidColorBrush(c), null, to, 3.5, 3.5);
        DrawText(dc, label, to.X + 4, to.Y - 12, c, 11, FontWeights.Bold);
    }

    private void DrawPlacedBenchItems(DrawingContext dc, double w, double h)
    {
        foreach (var item in _benchItems)
        {
            Rect r = new(Math.Clamp(item.X, 12, w - 115), Math.Clamp(item.Y, h * 0.65, h - 38), 104, 28);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(210, 0x22, 0x28, 0x2D)),
                new Pen(new SolidColorBrush(Color.FromRgb(0xEF, 0x8B, 0x2C)), 1.4), r, 5, 5);
            DrawText(dc, item.DisplayNameRu, r.X + 6, r.Y + 6, Color.FromRgb(0xF2, 0xED, 0xE3), 10);
        }
    }

    private void DrawHudOverlay(DrawingContext dc, double w, double h)
    {
        DrawText(dc, $"t_sim = {_state.SimTimeSeconds:F2} с | Прибор: {_instrumentName}", 14, 10, Color.FromRgb(0xF2, 0xED, 0xE3), 12, FontWeights.SemiBold);
        DrawText(dc, $"Показание установки: {_state.GaugeReading:G5} | Масштаб: {_zoom:F2}x", 14, 28, Color.FromRgb(0xEF, 0x8B, 0x2C), 12, FontWeights.SemiBold);
        if (_state.ExperimentCode is "E01" or "E10" or "E24")
        {
            DrawText(dc, "Совет: перетащите груз мышью для задания угла θ0", w - 315, 10, Color.FromArgb(190, 242, 237, 227), 11);
        }
    }

    private static void DrawText(DrawingContext dc, string text, double x, double y, Color color, double size, FontWeight? weight = null)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal),
            size, new SolidColorBrush(color), 1.25);
        dc.DrawText(ft, new Point(x, y));
    }
}
