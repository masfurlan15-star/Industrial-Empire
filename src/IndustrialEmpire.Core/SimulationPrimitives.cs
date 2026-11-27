namespace IndustrialEmpire.Core;

/// <summary>
/// Stable domain identifier, never derived from UI list indices.
/// </summary>
public readonly record struct StableId
{
    public string Value { get; }

    public StableId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("StableId cannot be null or whitespace.", nameof(value));
        }

        string trimmed = value.Trim();
        if (trimmed.Length > 128)
        {
            throw new ArgumentException("StableId cannot exceed 128 characters.", nameof(value));
        }

        Value = trimmed;
    }

    public override string ToString() => Value;
}

/// <summary>
/// Explicit simulation clock decoupled from rendering frame rate.
/// </summary>
public sealed class SimulationClock
{
    public long Tick { get; private set; }
    public double TickDurationSeconds { get; }

    public double ElapsedSeconds => Tick * TickDurationSeconds;

    public SimulationClock(long initialTick = 0, double tickDurationSeconds = 1.0)
    {
        if (initialTick < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(initialTick), "Initial tick must be non-negative.");
        }

        if (double.IsNaN(tickDurationSeconds) || double.IsInfinity(tickDurationSeconds) || tickDurationSeconds <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(tickDurationSeconds), "Tick duration must be positive and finite.");
        }

        Tick = initialTick;
        TickDurationSeconds = tickDurationSeconds;
    }

    public long Advance(int ticks = 1)
    {
        if (ticks <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ticks), "Ticks to advance must be positive.");
        }

        Tick = checked(Tick + ticks);
        return Tick;
    }
}
