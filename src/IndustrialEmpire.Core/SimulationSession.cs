using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace IndustrialEmpire.Core;

public sealed record AssetSnapshotRecord(
    string Id,
    string CatalogId,
    string DisplayName,
    AssetOperatingMode Mode,
    double NominalFlowM3PerHour,
    double WearFraction,
    double AccumulatedVolumeM3,
    long RunningTicks);

public sealed record SimulationSnapshot(
    string SchemaVersion,
    string FixtureLabel,
    ulong RootSeed,
    ulong RngState,
    long Tick,
    double TickDurationSeconds,
    decimal WorkingCapitalFixture,
    IReadOnlyList<AssetSnapshotRecord> Assets,
    IReadOnlyList<AuditEvent> Events);

/// <summary>
/// Single authoritative in-memory state container for M0 Core verification.
/// </summary>
public sealed class SimulationSession
{
    public const string CurrentSchemaVersion = "0.1.0-m0-experimental";

    private readonly SortedDictionary<string, IndustrialAssetFixture> _assets = new(StringComparer.Ordinal);
    private readonly List<AuditEvent> _events = [];
    private readonly DeterministicRng _fixtureRng;
    private long _nextEventSequence = 1;

    public string FixtureLabel { get; }
    public ulong RootSeed { get; }
    public SimulationClock Clock { get; }
    public decimal WorkingCapitalFixture { get; private set; }

    public IReadOnlyCollection<IndustrialAssetFixture> Assets => _assets.Values;
    public IReadOnlyList<AuditEvent> Events => _events;

    public SimulationSession(
        string fixtureLabel,
        ulong rootSeed,
        double tickDurationSeconds = 1.0,
        decimal workingCapitalFixture = 100_000.00m)
    {
        if (string.IsNullOrWhiteSpace(fixtureLabel))
        {
            throw new ArgumentException("FixtureLabel cannot be empty.", nameof(fixtureLabel));
        }

        FixtureLabel = fixtureLabel.Trim();
        RootSeed = rootSeed;
        Clock = new SimulationClock(0, tickDurationSeconds);
        WorkingCapitalFixture = workingCapitalFixture;
        _fixtureRng = DeterministicRng.CreateSubsystemStream(rootSeed, "m0.fixture.asset_tick");
    }

    private SimulationSession(
        string fixtureLabel,
        ulong rootSeed,
        ulong rngState,
        long tick,
        double tickDurationSeconds,
        decimal workingCapitalFixture,
        IEnumerable<IndustrialAssetFixture> assets,
        IEnumerable<AuditEvent> events)
    {
        FixtureLabel = fixtureLabel;
        RootSeed = rootSeed;
        Clock = new SimulationClock(tick, tickDurationSeconds);
        WorkingCapitalFixture = workingCapitalFixture;
        _fixtureRng = new DeterministicRng(rootSeed, rngState);

        foreach (IndustrialAssetFixture asset in assets)
        {
            if (_assets.ContainsKey(asset.Id.Value))
            {
                throw new InvalidOperationException($"Duplicate asset id '{asset.Id.Value}' in snapshot.");
            }

            _assets.Add(asset.Id.Value, asset);
        }

        foreach (AuditEvent ev in events)
        {
            _events.Add(ev);
            if (ev.Sequence >= _nextEventSequence)
            {
                _nextEventSequence = ev.Sequence + 1;
            }
        }
    }

    public void RegisterAsset(IndustrialAssetFixture asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (_assets.ContainsKey(asset.Id.Value))
        {
            throw new InvalidOperationException($"Asset '{asset.Id.Value}' is already registered.");
        }

        _assets.Add(asset.Id.Value, asset);
        RecordEvent(asset.Id.Value, "AssetRegistered", $"Registered catalog '{asset.CatalogId.Value}' in mode {asset.Mode}.");
    }

    public bool TrySetAssetMode(string assetId, AssetOperatingMode mode, string reason, out string? error)
    {
        if (string.IsNullOrWhiteSpace(assetId) || !_assets.TryGetValue(assetId, out IndustrialAssetFixture? asset))
        {
            error = $"Asset '{assetId}' not found.";
            return false;
        }

        if (asset.Mode == AssetOperatingMode.Faulted && mode == AssetOperatingMode.Running && asset.WearFraction >= 1.0)
        {
            error = $"Asset '{assetId}' is faulted at full wear and cannot restart without maintenance.";
            return false;
        }

        AssetOperatingMode previous = asset.Mode;
        asset.SetMode(mode);
        RecordEvent(asset.Id.Value, "AssetModeChanged", $"{previous} -> {mode}: {reason}");
        error = null;
        return true;
    }

    public void StepTicks(int tickCount)
    {
        if (tickCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tickCount), "Tick count must be positive.");
        }

        for (int i = 0; i < tickCount; i++)
        {
            Clock.Advance(1);

            // SortedDictionary guarantees deterministic iteration order by StableId.
            foreach (IndustrialAssetFixture asset in _assets.Values)
            {
                AssetOperatingMode before = asset.Mode;
                double jitter = _fixtureRng.NextDouble();
                asset.AdvanceFixtureTick(Clock.TickDurationSeconds, jitter);
                if (before != AssetOperatingMode.Faulted && asset.Mode == AssetOperatingMode.Faulted)
                {
                    RecordEvent(asset.Id.Value, "AssetFaulted", "M0 fixture reached wear limit 1.0.");
                }
            }
        }
    }

    public InvariantCheckResult ValidateInvariants()
    {
        List<string> violations = [];

        if (Clock.Tick < 0)
        {
            violations.Add($"Negative tick: {Clock.Tick}.");
        }

        if (double.IsNaN(Clock.TickDurationSeconds) || double.IsInfinity(Clock.TickDurationSeconds) || Clock.TickDurationSeconds <= 0.0)
        {
            violations.Add($"Invalid tick duration: {Clock.TickDurationSeconds}.");
        }

        foreach (IndustrialAssetFixture asset in _assets.Values)
        {
            if (double.IsNaN(asset.NominalFlowM3PerHour) || double.IsInfinity(asset.NominalFlowM3PerHour) || asset.NominalFlowM3PerHour < 0.0)
            {
                violations.Add($"Asset '{asset.Id.Value}' has invalid nominal flow: {asset.NominalFlowM3PerHour}.");
            }

            if (double.IsNaN(asset.WearFraction) || double.IsInfinity(asset.WearFraction) || asset.WearFraction < 0.0 || asset.WearFraction > 1.0)
            {
                violations.Add($"Asset '{asset.Id.Value}' has out-of-range wear: {asset.WearFraction}.");
            }

            if (double.IsNaN(asset.AccumulatedVolumeM3) || double.IsInfinity(asset.AccumulatedVolumeM3) || asset.AccumulatedVolumeM3 < 0.0)
            {
                violations.Add($"Asset '{asset.Id.Value}' has invalid accumulated volume: {asset.AccumulatedVolumeM3}.");
            }

            if (asset.RunningTicks < 0 || asset.RunningTicks > Clock.Tick)
            {
                violations.Add($"Asset '{asset.Id.Value}' running ticks ({asset.RunningTicks}) out of bounds for clock tick {Clock.Tick}.");
            }
        }

        long previousSeq = 0;
        foreach (AuditEvent ev in _events)
        {
            if (ev.Sequence <= previousSeq)
            {
                violations.Add($"AuditEvent sequence {ev.Sequence} is not strictly greater than {previousSeq}.");
            }

            previousSeq = ev.Sequence;
        }

        return new InvariantCheckResult(violations.Count == 0, violations);
    }

    public SimulationSnapshot CreateSnapshot()
    {
        List<AssetSnapshotRecord> assetRecords = _assets.Values
            .Select(a => new AssetSnapshotRecord(
                a.Id.Value,
                a.CatalogId.Value,
                a.DisplayName,
                a.Mode,
                a.NominalFlowM3PerHour,
                a.WearFraction,
                a.AccumulatedVolumeM3,
                a.RunningTicks))
            .ToList();

        return new SimulationSnapshot(
            CurrentSchemaVersion,
            FixtureLabel,
            RootSeed,
            _fixtureRng.State,
            Clock.Tick,
            Clock.TickDurationSeconds,
            WorkingCapitalFixture,
            assetRecords,
            _events.ToList());
    }

    public static SimulationSession RestoreFromSnapshot(SimulationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!string.Equals(snapshot.SchemaVersion, CurrentSchemaVersion, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Unsupported snapshot schema version '{snapshot.SchemaVersion}'. Expected '{CurrentSchemaVersion}'.");
        }

        List<IndustrialAssetFixture> assets = snapshot.Assets
            .Select(r => new IndustrialAssetFixture(
                new StableId(r.Id),
                new StableId(r.CatalogId),
                r.DisplayName,
                r.Mode,
                r.NominalFlowM3PerHour,
                r.WearFraction,
                r.AccumulatedVolumeM3,
                r.RunningTicks))
            .ToList();

        SimulationSession restored = new(
            snapshot.FixtureLabel,
            snapshot.RootSeed,
            snapshot.RngState,
            snapshot.Tick,
            snapshot.TickDurationSeconds,
            snapshot.WorkingCapitalFixture,
            assets,
            snapshot.Events);

        InvariantCheckResult check = restored.ValidateInvariants();
        if (!check.IsValid)
        {
            throw new InvalidOperationException(
                $"Snapshot violated domain invariants: {string.Join("; ", check.Violations)}");
        }

        return restored;
    }

    /// <summary>
    /// Computes a deterministic SHA-256 digest of the canonical simulation state.
    /// Used to verify bit-identical results across CLI, tests, and Godot presentation.
    /// </summary>
    public string ComputeCanonicalDigest()
    {
        StringBuilder sb = new();
        sb.Append("schema=").Append(CurrentSchemaVersion).Append('\n');
        sb.Append("label=").Append(FixtureLabel).Append('\n');
        sb.Append("seed=").Append(RootSeed.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("rng=").Append(_fixtureRng.State.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("tick=").Append(Clock.Tick.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("dt=").Append(Clock.TickDurationSeconds.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("capital=").Append(WorkingCapitalFixture.ToString("F2", CultureInfo.InvariantCulture)).Append('\n');

        foreach (IndustrialAssetFixture asset in _assets.Values)
        {
            sb.Append("asset=")
                .Append(asset.Id.Value).Append('|')
                .Append(asset.CatalogId.Value).Append('|')
                .Append((int)asset.Mode).Append('|')
                .Append(asset.NominalFlowM3PerHour.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                .Append(asset.WearFraction.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                .Append(asset.AccumulatedVolumeM3.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                .Append(asset.RunningTicks.ToString(CultureInfo.InvariantCulture))
                .Append('\n');
        }

        foreach (AuditEvent ev in _events)
        {
            sb.Append("event=")
                .Append(ev.Sequence.ToString(CultureInfo.InvariantCulture)).Append('|')
                .Append(ev.Tick.ToString(CultureInfo.InvariantCulture)).Append('|')
                .Append(ev.EntityId).Append('|')
                .Append(ev.EventType)
                .Append('\n');
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private void RecordEvent(string entityId, string eventType, string reason)
    {
        _events.Add(new AuditEvent(_nextEventSequence++, Clock.Tick, entityId, eventType, reason));
    }
}
