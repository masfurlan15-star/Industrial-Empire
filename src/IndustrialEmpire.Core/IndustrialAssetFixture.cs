namespace IndustrialEmpire.Core;

public enum AssetOperatingMode
{
    Standby = 0,
    Running = 1,
    Faulted = 2
}

/// <summary>
/// M0 technical verification fixture entity.
/// IMPORTANT: This is NOT a physical hydraulic solver or production equipment model.
/// It exists strictly in M0 to verify Core isolation, deterministic ticks, invariants,
/// snapshot round-trip, and shared state between CLI and Godot presentation.
/// </summary>
public sealed class IndustrialAssetFixture
{
    public StableId Id { get; }
    public StableId CatalogId { get; }
    public string DisplayName { get; }
    public AssetOperatingMode Mode { get; private set; }
    public double NominalFlowM3PerHour { get; }
    public double WearFraction { get; private set; }
    public double AccumulatedVolumeM3 { get; private set; }
    public long RunningTicks { get; private set; }

    public IndustrialAssetFixture(
        StableId id,
        StableId catalogId,
        string displayName,
        AssetOperatingMode mode,
        double nominalFlowM3PerHour,
        double wearFraction = 0.0,
        double accumulatedVolumeM3 = 0.0,
        long runningTicks = 0)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("DisplayName cannot be empty.", nameof(displayName));
        }

        Id = id;
        CatalogId = catalogId;
        DisplayName = displayName.Trim();
        Mode = mode;
        NominalFlowM3PerHour = nominalFlowM3PerHour;
        WearFraction = wearFraction;
        AccumulatedVolumeM3 = accumulatedVolumeM3;
        RunningTicks = runningTicks;
    }

    public void SetMode(AssetOperatingMode mode)
    {
        Mode = mode;
    }

    /// <summary>
    /// Advances the non-physical M0 fixture state by one deterministic tick.
    /// </summary>
    internal void AdvanceFixtureTick(double tickDurationSeconds, double jitterUnit)
    {
        if (Mode != AssetOperatingMode.Running)
        {
            return;
        }

        RunningTicks++;

        // Deterministic bounded jitter in [0.98, 1.02] to exercise RNG reproducibility.
        double jitterFactor = 0.98 + (jitterUnit * 0.04);
        double effectiveFlowM3PerSec = (NominalFlowM3PerHour / 3600.0) * (1.0 - (0.25 * WearFraction)) * jitterFactor;
        if (effectiveFlowM3PerSec < 0.0)
        {
            effectiveFlowM3PerSec = 0.0;
        }

        AccumulatedVolumeM3 += effectiveFlowM3PerSec * tickDurationSeconds;
        WearFraction = Math.Min(1.0, WearFraction + 0.0005);

        // Explicit floating-point boundary tolerance avoids IEEE-754 drift (e.g., 2000 * 0.0005 < 1.0).
        const double WearLimitTolerance = 1e-12;
        if (WearFraction >= 1.0 - WearLimitTolerance)
        {
            WearFraction = 1.0;
            Mode = AssetOperatingMode.Faulted;
        }
    }
}

public sealed record AuditEvent(
    long Sequence,
    long Tick,
    string EntityId,
    string EventType,
    string Reason);

public sealed record InvariantCheckResult(
    bool IsValid,
    IReadOnlyList<string> Violations);
