using IndustrialEmpire.Core;

namespace IndustrialEmpire.Application;

public sealed record CommandResult(
    bool Succeeded,
    string? ErrorCode,
    string? Message);

public sealed record StepSimulationCommand(int Ticks);

public sealed record SetAssetModeCommand(
    string AssetId,
    AssetOperatingMode TargetMode,
    string Reason);

public sealed record AssetSummaryDto(
    string Id,
    string CatalogId,
    string DisplayName,
    string Mode,
    double NominalFlowM3PerHour,
    double WearFraction,
    double AccumulatedVolumeM3,
    long RunningTicks);

public sealed record SimulationSummaryDto(
    string SchemaVersion,
    string FixtureLabel,
    ulong RootSeed,
    long Tick,
    double ElapsedSeconds,
    decimal WorkingCapitalFixture,
    bool InvariantsValid,
    string CanonicalDigest,
    int EventCount,
    IReadOnlyList<AssetSummaryDto> Assets);

public interface IStateSnapshotStore
{
    string FormatIdentifier { get; }
    void Save(string targetPath, SimulationSnapshot snapshot);
    SimulationSnapshot Load(string sourcePath);
}

/// <summary>
/// Creates the canonical M0 technical fixture shared by SimulationLab CLI, tests, and Godot Game.
/// Explicitly NOT a physical simulation or final campaign data.
/// </summary>
public static class M0FixtureFactory
{
    public const ulong DefaultSeed = 20261127UL;

    public static SimulationSession CreateDefaultSession(ulong seed = DefaultSeed)
    {
        SimulationSession session = new(
            fixtureLabel: "M0 Technical Probe (Non-Physical Fixture)",
            rootSeed: seed,
            tickDurationSeconds: 1.0,
            workingCapitalFixture: 250_000.00m);

        session.RegisterAsset(new IndustrialAssetFixture(
            id: new StableId("m0.asset.pump_probe_01"),
            catalogId: new StableId("cat.m0.placeholder.transfer_pump"),
            displayName: "M0 Transfer Pump Probe 01 [PLACEHOLDER]",
            mode: AssetOperatingMode.Running,
            nominalFlowM3PerHour: 120.0));

        session.RegisterAsset(new IndustrialAssetFixture(
            id: new StableId("m0.asset.valve_probe_01"),
            catalogId: new StableId("cat.m0.placeholder.control_valve"),
            displayName: "M0 Control Valve Probe 01 [PLACEHOLDER]",
            mode: AssetOperatingMode.Standby,
            nominalFlowM3PerHour: 0.0));

        return session;
    }
}

/// <summary>
/// Single authoritative application gateway mediating commands, read-only summaries, and snapshot I/O.
/// </summary>
public sealed class SimulationWorkspaceService
{
    private SimulationSession _session;

    public SimulationWorkspaceService(SimulationSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    public static SimulationWorkspaceService CreateDefaultM0Workspace(ulong seed = M0FixtureFactory.DefaultSeed)
    {
        return new SimulationWorkspaceService(M0FixtureFactory.CreateDefaultSession(seed));
    }

    public CommandResult Execute(StepSimulationCommand command)
    {
        if (command.Ticks <= 0)
        {
            return new CommandResult(false, "INVALID_TICK_COUNT", "Tick count must be greater than zero.");
        }

        _session.StepTicks(command.Ticks);
        InvariantCheckResult check = _session.ValidateInvariants();
        if (!check.IsValid)
        {
            return new CommandResult(false, "INVARIANT_VIOLATION", string.Join("; ", check.Violations));
        }

        return new CommandResult(true, null, $"Advanced {command.Ticks} tick(s) to tick {_session.Clock.Tick}.");
    }

    public CommandResult Execute(SetAssetModeCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Reason))
        {
            return new CommandResult(false, "MISSING_REASON", "A reason is required to change asset operating mode.");
        }

        bool ok = _session.TrySetAssetMode(command.AssetId, command.TargetMode, command.Reason, out string? error);
        return ok
            ? new CommandResult(true, null, $"Asset '{command.AssetId}' switched to {command.TargetMode}.")
            : new CommandResult(false, "MODE_CHANGE_REJECTED", error);
    }

    public SimulationSummaryDto GetSummary()
    {
        InvariantCheckResult invariants = _session.ValidateInvariants();
        List<AssetSummaryDto> assets = _session.Assets
            .Select(a => new AssetSummaryDto(
                a.Id.Value,
                a.CatalogId.Value,
                a.DisplayName,
                a.Mode.ToString(),
                a.NominalFlowM3PerHour,
                a.WearFraction,
                a.AccumulatedVolumeM3,
                a.RunningTicks))
            .ToList();

        return new SimulationSummaryDto(
            SimulationSession.CurrentSchemaVersion,
            _session.FixtureLabel,
            _session.RootSeed,
            _session.Clock.Tick,
            _session.Clock.ElapsedSeconds,
            _session.WorkingCapitalFixture,
            invariants.IsValid,
            _session.ComputeCanonicalDigest(),
            _session.Events.Count,
            assets);
    }

    public SimulationSnapshot CaptureSnapshot() => _session.CreateSnapshot();

    public void SaveToStore(IStateSnapshotStore store, string targetPath)
    {
        ArgumentNullException.ThrowIfNull(store);
        store.Save(targetPath, _session.CreateSnapshot());
    }

    public void LoadFromStore(IStateSnapshotStore store, string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(store);
        SimulationSnapshot snapshot = store.Load(sourcePath);
        _session = SimulationSession.RestoreFromSnapshot(snapshot);
    }
}
