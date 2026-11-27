namespace IndustrialEmpire.Core;

/// <summary>
/// Deterministic SplitMix64 PRNG with explicit serializable state for reproducible simulation runs.
/// </summary>
public sealed class DeterministicRng
{
    public ulong Seed { get; }
    public ulong State { get; private set; }

    public DeterministicRng(ulong seed)
        : this(seed, seed == 0 ? 0x9E3779B97F4A7C15UL : seed)
    {
    }

    public DeterministicRng(ulong seed, ulong state)
    {
        Seed = seed;
        State = state;
    }

    public ulong NextUInt64()
    {
        State += 0x9E3779B97F4A7C15UL;
        ulong z = State;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>
    /// Returns a deterministic double in [0.0, 1.0).
    /// </summary>
    public double NextDouble()
    {
        return (NextUInt64() >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>
    /// Derives an isolated child stream for a named subsystem using FNV-1a 64-bit hashing.
    /// </summary>
    public static DeterministicRng CreateSubsystemStream(ulong rootSeed, string subsystemKey)
    {
        if (string.IsNullOrWhiteSpace(subsystemKey))
        {
            throw new ArgumentException("Subsystem key cannot be empty.", nameof(subsystemKey));
        }

        ulong hash = 14695981039346656037UL;
        foreach (char c in subsystemKey)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        return new DeterministicRng(rootSeed ^ hash);
    }
}
