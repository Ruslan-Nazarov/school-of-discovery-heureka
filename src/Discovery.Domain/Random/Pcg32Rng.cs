using System;

namespace Discovery.Domain.Random;

/// <summary>
/// Deterministic PCG32 (PCG-XSH-RR) pseudorandom generator ("pcg32-v1").
/// Cross-platform deterministic independent of System.Random implementation details.
/// </summary>
public sealed class Pcg32Rng
{
    private const ulong Multiplier = 6364136223846793005UL;

    public ulong State { get; private set; }
    public ulong Increment { get; private set; }
    public string AlgorithmId => "pcg32-v1";

    public Pcg32Rng(ulong seed, ulong streamSequence = 1UL)
    {
        State = 0UL;
        Increment = (streamSequence << 1) | 1UL;
        NextUInt32();
        State += seed;
        NextUInt32();
    }

    public Pcg32Rng(ulong state, ulong increment, bool restoreRaw)
    {
        if (!restoreRaw)
        {
            State = 0UL;
            Increment = (increment << 1) | 1UL;
            NextUInt32();
            State += state;
            NextUInt32();
        }
        else
        {
            State = state;
            Increment = increment | 1UL;
        }
    }

    public uint NextUInt32()
    {
        ulong oldstate = State;
        State = unchecked(oldstate * Multiplier + Increment);
        uint xorshifted = (uint)(((oldstate >> 18) ^ oldstate) >> 27);
        int rot = (int)(oldstate >> 59);
        return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
    }

    /// <summary>
    /// Uniform double in [0, 1).
    /// </summary>
    public double NextDouble()
    {
        return NextUInt32() * (1.0 / 4294967296.0);
    }

    public double NextUniform(double min, double max)
    {
        return min + (max - min) * NextDouble();
    }

    /// <summary>
    /// Box-Muller Gaussian sample N(mean, stdDev).
    /// </summary>
    public double NextGaussian(double mean = 0.0, double stdDev = 1.0)
    {
        if (stdDev <= 0.0) return mean;
        double u1 = Math.Max(1e-12, NextDouble());
        double u2 = NextDouble();
        double z0 = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        return mean + stdDev * z0;
    }

    public (ulong State, ulong Increment) GetStateSnapshot() => (State, Increment);

    public void RestoreStateSnapshot(ulong state, ulong increment)
    {
        State = state;
        Increment = increment | 1UL;
    }
}

/// <summary>
/// Isolated deterministic RNG streams per 06_ARCHITECTURE_STORAGE.md §6:
/// calling agent heuristics/dialogue never shifts instrument or environment randomness.
/// </summary>
public sealed class WorldRandomStreams
{
    public ulong Seed { get; }
    public Pcg32Rng Environment { get; }
    public Pcg32Rng Instrument { get; }
    public Pcg32Rng Agent { get; }

    public WorldRandomStreams(ulong seed)
    {
        Seed = seed;
        Environment = new Pcg32Rng(seed, 101UL);
        Instrument = new Pcg32Rng(seed, 202UL);
        Agent = new Pcg32Rng(seed, 303UL);
    }
}
