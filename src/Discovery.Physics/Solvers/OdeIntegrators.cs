using System;

namespace Discovery.Physics.Solvers;

public static class OdeIntegrators
{
    public static (double Y1, double Y2) StepRk4(
        double t,
        double y1,
        double y2,
        double dt,
        Func<double, double, double, (double dy1, double dy2)> deriv)
    {
        var (k1a, k1b) = deriv(t, y1, y2);
        var (k2a, k2b) = deriv(t + 0.5 * dt, y1 + 0.5 * dt * k1a, y2 + 0.5 * dt * k1b);
        var (k3a, k3b) = deriv(t + 0.5 * dt, y1 + 0.5 * dt * k2a, y2 + 0.5 * dt * k2b);
        var (k4a, k4b) = deriv(t + dt, y1 + dt * k3a, y2 + dt * k3b);

        return (
            y1 + dt * (k1a + 2.0 * k2a + 2.0 * k3a + k4a) / 6.0,
            y2 + dt * (k1b + 2.0 * k2b + 2.0 * k3b + k4b) / 6.0
        );
    }

    public static double StepRk4Scalar(double t, double y, double dt, Func<double, double, double> deriv)
    {
        double k1 = deriv(t, y);
        double k2 = deriv(t + 0.5 * dt, y + 0.5 * dt * k1);
        double k3 = deriv(t + 0.5 * dt, y + 0.5 * dt * k2);
        double k4 = deriv(t + dt, y + dt * k3);
        return y + dt * (k1 + 2.0 * k2 + 2.0 * k3 + k4) / 6.0;
    }

    public static (double X, double V) StepVelocityVerlet(
        double x,
        double v,
        double dt,
        Func<double, double> accel)
    {
        double a0 = accel(x);
        double xNext = x + v * dt + 0.5 * a0 * dt * dt;
        double a1 = accel(xNext);
        double vNext = v + 0.5 * (a0 + a1) * dt;
        return (xNext, vNext);
    }

    /// <summary>
    /// Adaptive Dormand-Prince RK45 solver for 2-state ODEs.
    /// </summary>
    public static (double T, double Y1, double Y2) IntegrateRk45(
        double tStart,
        double tEnd,
        double y1Start,
        double y2Start,
        Func<double, double, double, (double dy1, double dy2)> deriv,
        double absTol = 1e-9,
        double relTol = 1e-7)
    {
        double t = tStart;
        double y1 = y1Start;
        double y2 = y2Start;
        double h = Math.Min(0.01, (tEnd - tStart) * 0.1);
        int safety = 0;

        while (t < tEnd && safety++ < 500_000)
        {
            if (t + h > tEnd) h = tEnd - t;
            if (h <= 1e-14) break;

            var (k1a, k1b) = deriv(t, y1, y2);
            var (k2a, k2b) = deriv(t + h / 5.0, y1 + h * k1a / 5.0, y2 + h * k1b / 5.0);
            var (k3a, k3b) = deriv(t + 3.0 * h / 10.0, y1 + h * (3.0 * k1a + 9.0 * k2a) / 40.0, y2 + h * (3.0 * k1b + 9.0 * k2b) / 40.0);
            var (k4a, k4b) = deriv(t + 4.0 * h / 5.0, y1 + h * (44.0 * k1a / 45.0 - 56.0 * k2a / 15.0 + 32.0 * k3a / 9.0),
                                                       y2 + h * (44.0 * k1b / 45.0 - 56.0 * k2b / 15.0 + 32.0 * k3b / 9.0));
            var (k5a, k5b) = deriv(t + 8.0 * h / 9.0, y1 + h * (19372.0 * k1a / 6561.0 - 25360.0 * k2a / 2187.0 + 64448.0 * k3a / 6561.0 - 212.0 * k4a / 729.0),
                                                       y2 + h * (19372.0 * k1b / 6561.0 - 25360.0 * k2b / 2187.0 + 64448.0 * k3b / 6561.0 - 212.0 * k4b / 729.0));
            var (k6a, k6b) = deriv(t + h, y1 + h * (9017.0 * k1a / 3168.0 - 355.0 * k2a / 33.0 + 46732.0 * k3a / 5247.0 + 49.0 * k4a / 176.0 - 5103.0 * k5a / 18656.0),
                                            y2 + h * (9017.0 * k1b / 3168.0 - 355.0 * k2b / 33.0 + 46732.0 * k3b / 5247.0 + 49.0 * k4b / 176.0 - 5103.0 * k5b / 18656.0));

            double y5_1 = y1 + h * (35.0 * k1a / 384.0 + 500.0 * k3a / 1113.0 + 125.0 * k4a / 192.0 - 2187.0 * k5a / 6784.0 + 11.0 * k6a / 84.0);
            double y5_2 = y2 + h * (35.0 * k1b / 384.0 + 500.0 * k3b / 1113.0 + 125.0 * k4b / 192.0 - 2187.0 * k5b / 6784.0 + 11.0 * k6b / 84.0);

            var (k7a, k7b) = deriv(t + h, y5_1, y5_2);
            double err1 = h * (71.0 / 57600.0 * k1a - 71.0 / 16695.0 * k3a + 71.0 / 1920.0 * k4a - 17253.0 / 339200.0 * k5a + 22.0 / 525.0 * k6a - 1.0 / 40.0 * k7a);
            double err2 = h * (71.0 / 57600.0 * k1b - 71.0 / 16695.0 * k3b + 71.0 / 1920.0 * k4b - 17253.0 / 339200.0 * k5b + 22.0 / 525.0 * k6b - 1.0 / 40.0 * k7b);

            double sc1 = absTol + relTol * Math.Max(Math.Abs(y1), Math.Abs(y5_1));
            double sc2 = absTol + relTol * Math.Max(Math.Abs(y2), Math.Abs(y5_2));
            double errNorm = Math.Sqrt(0.5 * ((err1 / sc1) * (err1 / sc1) + (err2 / sc2) * (err2 / sc2)));

            if (errNorm <= 1.0 || h <= 1e-9)
            {
                t += h;
                y1 = y5_1;
                y2 = y5_2;
            }

            double factor = errNorm < 1e-12 ? 2.0 : Math.Clamp(0.9 * Math.Pow(errNorm, -0.2), 0.2, 2.5);
            h *= factor;
        }

        return (t, y1, y2);
    }
}
