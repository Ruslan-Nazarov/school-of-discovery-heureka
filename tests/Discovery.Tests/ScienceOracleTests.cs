using System;
using System.Collections.Generic;
using System.Linq;
using Discovery.Content;
using Discovery.Domain;
using Discovery.Domain.Models;
using Discovery.Domain.Random;
using Discovery.Domain.Units;
using Discovery.History;
using Discovery.Instruments;
using Discovery.Physics;
using Xunit;

namespace Discovery.Tests;

public sealed class ScienceOracleTests
{
    private readonly PhysicalTruthEngine _physics = new();
    private readonly InstrumentCatalog _instCatalog = new();
    private readonly ExperimentCatalog _expCatalog = new();

    private WorldConfig CreateWorld(double gravity = 9.80665, ulong seed = 101) => new()
    {
        ScenarioId = "E01_pendulum_1600",
        EraYear = 1600,
        StrictHistory = false,
        Seed = seed,
        HiddenParameters = new Dictionary<string, double> { ["gravity"] = gravity }
    };

    private static ExperimentSetupRequest PendulumReq(double L = 1.0, double mass = 0.5, double angleDeg = 3.0, double damping = 0.0, double step = 0.001, int cycles = 1, int repeats = 1, string inst = "clock_17c_reconstruction_01") =>
        new("run_test", "E01_pendulum_1600", "E01", "nonlinear_pendulum_v1",
            new Dictionary<string, Quantity>
            {
                ["length"] = new(L, "m"),
                ["mass"] = new(mass, "kg"),
                ["angle"] = new(angleDeg, "deg"),
                ["damping"] = new(damping, "1/s")
            },
            inst, repeats, cycles, IntegrationStepSeconds: step);

    [Fact]
    public void SCI_01_SmallAnglePendulumMatchesAnalyticalWithin02Percent()
    {
        var world = CreateWorld(9.80665);
        var rng = new Pcg32Rng(101);
        var res = _physics.ExecuteTruthSimulation(PendulumReq(L: 1.0, angleDeg: 3.0, damping: 0.0), world, rng);
        double tNumeric = res.TrueOutputsSi["period"];
        double tIdeal = 2.0 * Math.PI * Math.Sqrt(1.0 / 9.80665);
        double relErr = Math.Abs(tNumeric - tIdeal) / tIdeal;
        Assert.True(relErr <= 0.002, $"RelErr={relErr:P4} exceeded 0.2% (T_num={tNumeric:F6}, T_ideal={tIdeal:F6})");
    }

    [Fact]
    public void SCI_02_LengthTimes4DoublesPeriodWithin03Percent()
    {
        var world = CreateWorld();
        double t1 = _physics.ExecuteTruthSimulation(PendulumReq(L: 0.5, angleDeg: 3.0), world, new Pcg32Rng(1)).TrueOutputsSi["period"];
        double t4 = _physics.ExecuteTruthSimulation(PendulumReq(L: 2.0, angleDeg: 3.0), world, new Pcg32Rng(1)).TrueOutputsSi["period"];
        double ratio = t4 / t1;
        Assert.True(Math.Abs(ratio - 2.0) / 2.0 <= 0.003, $"Ratio={ratio:F6}");
    }

    [Fact]
    public void SCI_03_MassTimes10DoesNotChangeIdealPointPendulumPeriod()
    {
        var world = CreateWorld();
        double tLight = _physics.ExecuteTruthSimulation(PendulumReq(mass: 0.2), world, new Pcg32Rng(1)).TrueOutputsSi["period"];
        double tHeavy = _physics.ExecuteTruthSimulation(PendulumReq(mass: 2.0), world, new Pcg32Rng(1)).TrueOutputsSi["period"];
        Assert.Equal(tLight, tHeavy, precision: 10);
    }

    [Fact]
    public void SCI_04_LargeAngle60DegIncreasesPeriodNoticeablyOver3Deg()
    {
        var world = CreateWorld();
        double t3 = _physics.ExecuteTruthSimulation(PendulumReq(angleDeg: 3.0), world, new Pcg32Rng(1)).TrueOutputsSi["period"];
        double t60 = _physics.ExecuteTruthSimulation(PendulumReq(angleDeg: 60.0), world, new Pcg32Rng(1)).TrueOutputsSi["period"];
        double pctIncrease = (t60 / t3 - 1.0) * 100.0;
        Assert.InRange(pctIncrease, 6.8, 7.8); // reference_pendulum.py gave +7.30%
    }

    [Fact]
    public void SCI_05_DampingDecaysAmplitude_ZeroDampingConservesEnergy()
    {
        var world = CreateWorld();
        var undamped = _physics.ExecuteTruthSimulation(PendulumReq(angleDeg: 25.0, damping: 0.0, cycles: 3), world, new Pcg32Rng(1));
        Assert.True(undamped.ConservationErrorRelative < 1e-5, $"Energy drift={undamped.ConservationErrorRelative}");

        var damped = _physics.ExecuteTruthSimulation(PendulumReq(angleDeg: 25.0, damping: 0.12, cycles: 3), world, new Pcg32Rng(1));
        Assert.True(damped.TrueOutputsSi["amplitude_final_deg"] < 20.0);
    }

    [Fact]
    public void SCI_06_HalvingIntegrationStepConvergesPeriod()
    {
        var world = CreateWorld();
        double refFine = _physics.ExecuteTruthSimulation(PendulumReq(angleDeg: 45.0, step: 0.0005), world, new Pcg32Rng(1)).TrueOutputsSi["period"];
        double eCoarse = Math.Abs(_physics.ExecuteTruthSimulation(PendulumReq(angleDeg: 45.0, step: 0.04), world, new Pcg32Rng(1)).TrueOutputsSi["period"] - refFine);
        double eMed = Math.Abs(_physics.ExecuteTruthSimulation(PendulumReq(angleDeg: 45.0, step: 0.02), world, new Pcg32Rng(1)).TrueOutputsSi["period"] - refFine);
        double eFine = Math.Abs(_physics.ExecuteTruthSimulation(PendulumReq(angleDeg: 45.0, step: 0.01), world, new Pcg32Rng(1)).TrueOutputsSi["period"] - refFine);
        Assert.True(eFine <= eMed + 1e-9 && eMed <= eCoarse + 1e-9);
    }

    [Fact]
    public void SCI_07_GravityTimes4HalvesPeriod()
    {
        double t1 = _physics.ExecuteTruthSimulation(PendulumReq(L: 1.0, angleDeg: 3.0), CreateWorld(9.80665), new Pcg32Rng(1)).TrueOutputsSi["period"];
        double t4g = _physics.ExecuteTruthSimulation(PendulumReq(L: 1.0, angleDeg: 3.0), CreateWorld(9.80665 * 4.0), new Pcg32Rng(1)).TrueOutputsSi["period"];
        Assert.True(Math.Abs(t1 / t4g - 2.0) < 0.005);
    }

    [Fact]
    public void SCI_08_SeedReproducibilityAndIndependence()
    {
        var inst1 = new InstrumentEngine(_physics, _instCatalog);
        var inst2 = new InstrumentEngine(_physics, _instCatalog);
        var instDiff = new InstrumentEngine(_physics, _instCatalog);

        var obs1 = inst1.ExecuteExperimentAndMeasure(PendulumReq(repeats: 5), CreateWorld(seed: 555), new WorldRandomStreams(555));
        var obs2 = inst2.ExecuteExperimentAndMeasure(PendulumReq(repeats: 5), CreateWorld(seed: 555), new WorldRandomStreams(555));
        var obsDiff = instDiff.ExecuteExperimentAndMeasure(PendulumReq(repeats: 5), CreateWorld(seed: 777), new WorldRandomStreams(777));

        Assert.Equal(obs1.Select(o => o.Observed.Value), obs2.Select(o => o.Observed.Value));
        Assert.NotEqual(obs1.Select(o => o.Observed.Value), obsDiff.Select(o => o.Observed.Value));
    }

    [Fact]
    public void SCI_09_Systematic5PercentBiasNotEliminatedBy1000Repeats()
    {
        var inst = new InstrumentEngine(_physics, _instCatalog);
        var world = CreateWorld(9.80665, seed: 42);
        double trueT = _physics.ExecuteTruthSimulation(PendulumReq(L: 1.0, angleDeg: 3.0), world, new Pcg32Rng(42)).TrueOutputsSi["period"];

        var obs = inst.ExecuteExperimentAndMeasure(
            PendulumReq(L: 1.0, angleDeg: 3.0, repeats: 1000, inst: "biased_5pct_timer"),
            world, new WorldRandomStreams(42));
        double meanMeasured = obs.Average(o => o.Observed.ToSiValue());
        double relBias = (meanMeasured - trueT) / trueT;
        Assert.InRange(relBias, 0.045, 0.055); // +5% systematic bias persists after 1000 repeats
    }

    [Fact]
    public void SCI_10_NoiseSigmaAndQuantizationAffectOutputProperly()
    {
        var inst = new InstrumentEngine(_physics, _instCatalog);
        var world = CreateWorld(seed: 99);

        inst.OverrideInstrumentNoise("clock_17c_reconstruction_01", sigmaRandomSi: 0.05, quantizationStepSi: 0.0001);
        var noisyObs = inst.ExecuteExperimentAndMeasure(PendulumReq(repeats: 30), world, new WorldRandomStreams(99));
        double sdNoisy = StdDev(noisyObs.Select(o => o.Observed.Value));

        inst.OverrideInstrumentNoise("clock_17c_reconstruction_01", sigmaRandomSi: 0.002, quantizationStepSi: 0.0001);
        var quietObs = inst.ExecuteExperimentAndMeasure(PendulumReq(repeats: 30), world, new WorldRandomStreams(99));
        double sdQuiet = StdDev(quietObs.Select(o => o.Observed.Value));
        Assert.True(sdQuiet < sdNoisy * 0.25);

        inst.OverrideInstrumentNoise("clock_17c_reconstruction_01", sigmaRandomSi: 0.0, quantizationStepSi: 0.25);
        var quantObs = inst.ExecuteExperimentAndMeasure(PendulumReq(repeats: 3), world, new WorldRandomStreams(99));
        Assert.All(quantObs, o => Assert.Equal(0.0, o.Observed.Value % 0.25, 6));
    }

    [Fact]
    public void SCI_11_OutOfRangeInstrumentThrowsExplicitException()
    {
        var inst = new InstrumentEngine(_physics, _instCatalog);
        var req = PendulumReq(L: 0.005, inst: "water_clock_1600"); // too short or check range: let's force T > MaxRange (e.g. L=15m -> T ~ 7.7s, or set g=0.06 so T > 120s? Wait: water_clock max=120s, L=19m, g=0.06 -> T ~ 111s; let's test E06 depth=400m -> pressure > 2MPa on torricelli_barometer!)
        var pressureReq = new ExperimentSetupRequest("r_oor", "E06_hydrostatic_1650", "E06", "hydrostatic_pressure_v1",
            new Dictionary<string, Quantity> { ["depth"] = new(300.0, "m"), ["fluid_density"] = new(1000.0, "kg/m^3") },
            "torricelli_barometer", 1, 1);

        Assert.Throws<InstrumentOutOfRangeException>(() =>
            inst.ExecuteExperimentAndMeasure(pressureReq, CreateWorld(), new WorldRandomStreams(1)));
    }

    [Fact]
    public void SCI_12_InclinedPlaneRollingSphereVsFrictionlessSliding()
    {
        double g = 9.80665;
        double angleDeg = 20.0;
        double alpha = angleDeg * Math.PI / 180.0;
        var world = CreateWorld(g);

        var rollReq = new ExperimentSetupRequest("r_roll", "E02_inclined_plane_1600", "E02", "inclined_plane_v1",
            new Dictionary<string, Quantity>
            {
                ["angle"] = new(angleDeg, "deg"),
                ["distance"] = new(2.0, "m"),
                ["rolling_mode"] = new(1.0, "1"),
                ["mu_friction"] = new(0.3, "1")
            }, "clock_17c_reconstruction_01");
        var slideReq = new ExperimentSetupRequest("r_slide", "E02_inclined_plane_1600", "E02", "inclined_plane_v1",
            new Dictionary<string, Quantity>
            {
                ["angle"] = new(angleDeg, "deg"),
                ["distance"] = new(2.0, "m"),
                ["rolling_mode"] = new(0.0, "1"),
                ["mu_friction"] = new(0.0, "1")
            }, "clock_17c_reconstruction_01");

        double aRoll = _physics.ExecuteTruthSimulation(rollReq, world, new Pcg32Rng(1)).TrueOutputsSi["acceleration"];
        double aSlide = _physics.ExecuteTruthSimulation(slideReq, world, new Pcg32Rng(1)).TrueOutputsSi["acceleration"];

        Assert.Equal((5.0 / 7.0) * g * Math.Sin(alpha), aRoll, 6);
        Assert.Equal(g * Math.Sin(alpha), aSlide, 6);
    }

    [Fact]
    public void SCI_13_HydrostaticPressureLinearInDepth_ZeroDensityZeroContribution()
    {
        var world = CreateWorld(9.80665);
        var req1 = new ExperimentSetupRequest("h1", "E06_hydrostatic_1650", "E06", "hydrostatic_pressure_v1",
            new Dictionary<string, Quantity> { ["depth"] = new(1.0, "m"), ["fluid_density"] = new(1000.0, "kg/m^3"), ["atmospheric_pressure"] = new(101325.0, "Pa") },
            "torricelli_barometer");
        var req2 = new ExperimentSetupRequest("h2", "E06_hydrostatic_1650", "E06", "hydrostatic_pressure_v1",
            new Dictionary<string, Quantity> { ["depth"] = new(3.0, "m"), ["fluid_density"] = new(1000.0, "kg/m^3"), ["atmospheric_pressure"] = new(101325.0, "Pa") },
            "torricelli_barometer");
        var reqZero = new ExperimentSetupRequest("h0", "E06_hydrostatic_1650", "E06", "hydrostatic_pressure_v1",
            new Dictionary<string, Quantity> { ["depth"] = new(5.0, "m"), ["fluid_density"] = new(0.0, "kg/m^3"), ["atmospheric_pressure"] = new(101325.0, "Pa") },
            "torricelli_barometer");

        var r1 = _physics.ExecuteTruthSimulation(req1, world, new Pcg32Rng(1));
        var r2 = _physics.ExecuteTruthSimulation(req2, world, new Pcg32Rng(1));
        var r0 = _physics.ExecuteTruthSimulation(reqZero, world, new Pcg32Rng(1));

        Assert.Equal(3.0 * r1.TrueOutputsSi["hydrostatic_contribution"], r2.TrueOutputsSi["hydrostatic_contribution"], 6);
        Assert.Equal(0.0, r0.TrueOutputsSi["hydrostatic_contribution"], 9);
    }

    [Fact]
    public void SCI_14_IsothermalIdealGasFollowsBoylesLaw()
    {
        var world = CreateWorld();
        var r1 = _physics.ExecuteTruthSimulation(new ExperimentSetupRequest("g1", "E09_gas_compression_1650", "E09", "ideal_gas_compression_v1",
            new Dictionary<string, Quantity> { ["volume"] = new(0.002, "m^3"), ["temperature"] = new(300.0, "K"), ["isothermal"] = new(1.0, "1") },
            "torricelli_barometer"), world, new Pcg32Rng(1));
        var r2 = _physics.ExecuteTruthSimulation(new ExperimentSetupRequest("g2", "E09_gas_compression_1650", "E09", "ideal_gas_compression_v1",
            new Dictionary<string, Quantity> { ["volume"] = new(0.001, "m^3"), ["temperature"] = new(300.0, "K"), ["isothermal"] = new(1.0, "1") },
            "torricelli_barometer"), world, new Pcg32Rng(1));

        Assert.Equal(r1.TrueOutputsSi["pv_product"], r2.TrueOutputsSi["pv_product"], 4);
    }

    [Fact]
    public void SCI_15_ElectricCircuitZeroVoltageZeroCurrent_DoubleResistanceHalvesCurrent()
    {
        var world = CreateWorld();
        var rZero = _physics.ExecuteTruthSimulation(new ExperimentSetupRequest("c0", "E17_electric_circuit_1850", "E17", "dc_ohmic_circuit_v1",
            new Dictionary<string, Quantity> { ["voltage"] = new(0.0, "V"), ["resistance_1"] = new(10.0, "Ohm") }, "galvanometer_1850"), world, new Pcg32Rng(1));
        var rBase = _physics.ExecuteTruthSimulation(new ExperimentSetupRequest("c1", "E17_electric_circuit_1850", "E17", "dc_ohmic_circuit_v1",
            new Dictionary<string, Quantity> { ["voltage"] = new(12.0, "V"), ["resistance_1"] = new(10.0, "Ohm") }, "galvanometer_1850"), world, new Pcg32Rng(1));
        var rDouble = _physics.ExecuteTruthSimulation(new ExperimentSetupRequest("c2", "E17_electric_circuit_1850", "E17", "dc_ohmic_circuit_v1",
            new Dictionary<string, Quantity> { ["voltage"] = new(12.0, "V"), ["resistance_1"] = new(20.0, "Ohm") }, "galvanometer_1850"), world, new Pcg32Rng(1));

        Assert.Equal(0.0, rZero.TrueOutputsSi["current"], 10);
        Assert.Equal(rBase.TrueOutputsSi["current"] * 0.5, rDouble.TrueOutputsSi["current"], 8);
    }

    [Fact]
    public void SCI_16_IncompatibleDimensionsThrowValidationError()
    {
        var qLength = new Quantity(1.0, "m");
        var qTime = new Quantity(2.0, "s");
        Assert.Throws<DimensionMismatchException>(() => qLength.EnsureDimension("s", "period"));
        Assert.Throws<DimensionMismatchException>(() => _ = qLength + qTime);
    }

    [Fact]
    public void SCI_17_OutOfDomainThrowsModelOutOfDomain()
    {
        Assert.Throws<ModelOutOfDomainException>(() =>
            _physics.ValidateDomain("E01", new Dictionary<string, double> { ["length"] = -0.5, ["angle"] = 0.1 }));
        Assert.Throws<ModelOutOfDomainException>(() =>
            _physics.ValidateDomain("E09", new Dictionary<string, double> { ["volume"] = 0.001, ["temperature"] = -10.0 }));
    }

    [Fact]
    public void All24Experiments_PhysicsInstrumentsAndVisualFramesOperateCleanly()
    {
        Assert.Equal(24, _expCatalog.All.Count);
        var rng = new WorldRandomStreams(101);
        var firewall = new HistoryFirewall(new HistoricalCatalog());
        var instEngine = new InstrumentEngine(_physics, _instCatalog, firewall);

        foreach (var spec in _expCatalog.All)
        {
            var world = CreateWorld(seed: 101);
            world.EraYear = spec.EraYear;
            world.StrictHistory = false; // test physical/instrument pipeline of all 24 experiments
            var p = spec.ControllableVariables.ToDictionary(v => v.Name, v => new Quantity(v.DefaultValue, v.Unit));
            var pSi = p.ToDictionary(kv => kv.Key, kv => kv.Value.ToSiValue());
            string instId = spec.RecommendedInstruments[0];

            var req = new ExperimentSetupRequest($"smoke_{spec.Code}", spec.Id, spec.Code, spec.ScientificModelId, p, instId, 2, 1);
            var obs = instEngine.ExecuteExperimentAndMeasure(req, world, rng);
            Assert.Equal(2, obs.Count);
            Assert.True(double.IsFinite(obs[0].Observed.ToSiValue()));

            var visual = _physics.ComputeVisualFrame(spec.Code, 0.5, pSi, world);
            Assert.Equal(spec.Code, visual.ExperimentCode);
            Assert.True(double.IsFinite(visual.GaugeReading));
        }
    }

    private static double StdDev(IEnumerable<double> vals)
    {
        var arr = vals.ToArray();
        double m = arr.Average();
        return Math.Sqrt(arr.Sum(x => (x - m) * (x - m)) / (arr.Length - 1));
    }
}
