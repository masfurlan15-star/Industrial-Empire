using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace IndustrialEmpire.Core.Hydraulics;

public sealed record HydraulicNetworkStateSnapshot(
    string NetworkId,
    NetworkOperationalStatus Status,
    double[] TankVolumesM3,
    double[] TankCumulativeOverflowM3,
    bool[] PumpRunning,
    bool[] PumpPowered,
    bool[] PumpFaulted,
    double[] PumpRelativeSpeed,
    double[] ValveOpening,
    bool[] ValveFaultedStuck,
    double[] ConsumerRequestedDemandM3s,
    double[] ReservoirHeadM,
    InstrumentFaultKind[] InstrumentFaults,
    double[] InstrumentFaultValues,
    double InitialTotalTankVolumeM3,
    double CumulativeInflowM3,
    double CumulativeOutflowM3,
    double CumulativeOverflowM3,
    double CumulativeElectricalEnergyJ,
    double CumulativeHydraulicEnergyJ,
    double CumulativeFrictionLossJ,
    double[]? WarmStartFlows = null,
    double[]? WarmStartHeads = null);

public sealed record HydraulicEngineSnapshot(
    string SchemaVersion,
    string ScenarioId,
    ulong RootSeed,
    ulong RngState,
    long Tick,
    double TickDurationSeconds,
    double SimulatedTimeSeconds,
    double TimeAccumulatorSeconds,
    double SpeedMultiplier,
    bool IsPaused,
    long NextCommandSequence,
    IReadOnlyList<HydraulicNetworkStateSnapshot> Networks,
    IReadOnlyList<HydraulicCommand> CommandHistory,
    IReadOnlyList<HydraulicCommand> PendingCommands);

/// <summary>
/// Runtime mutable operational state for one registered hydraulic network.
/// Strictly decoupled from immutable topology (HydraulicNetworkDefinition) and Godot rendering.
/// </summary>
public sealed class HydraulicNetworkRuntime
{
    public HydraulicNetworkDefinition Definition { get; }
    public NetworkOperationalStatus Status { get; internal set; }

    public double[] TankVolumesM3 { get; }
    public double[] TankCumulativeOverflowM3 { get; }
    public bool[] PumpRunning { get; }
    public bool[] PumpPowered { get; }
    public bool[] PumpFaulted { get; }
    public double[] PumpRelativeSpeed { get; }
    public double[] ValveOpening { get; }
    public bool[] ValveFaultedStuck { get; }
    public double[] ConsumerRequestedDemandM3s { get; }
    public double[] ReservoirHeadM { get; }

    public InstrumentFaultKind[] InstrumentFaults { get; }
    public double[] InstrumentFaultValues { get; }
    public double[] LastInstrumentRawValues { get; }

    public double InitialTotalTankVolumeM3 { get; internal set; }
    public double CumulativeInflowM3 { get; internal set; }
    public double CumulativeOutflowM3 { get; internal set; }
    public double CumulativeOverflowM3 { get; internal set; }
    public double CumulativeElectricalEnergyJ { get; internal set; }
    public double CumulativeHydraulicEnergyJ { get; internal set; }
    public double CumulativeFrictionLossJ { get; internal set; }

    internal double[]? WarmStartFlows { get; set; }
    internal double[]? WarmStartHeads { get; set; }

    public HydraulicStepResult? LastStepResult { get; internal set; }

    public HydraulicNetworkRuntime(HydraulicNetworkDefinition definition)
    {
        Definition = definition;
        int nNodes = definition.Nodes.Count;
        int nLinks = definition.Links.Count;
        int nInst = definition.Instruments.Count;

        TankVolumesM3 = new double[nNodes];
        TankCumulativeOverflowM3 = new double[nNodes];
        ConsumerRequestedDemandM3s = new double[nNodes];
        ReservoirHeadM = new double[nNodes];

        PumpRunning = new bool[nLinks];
        PumpPowered = new bool[nLinks];
        PumpFaulted = new bool[nLinks];
        PumpRelativeSpeed = new double[nLinks];
        ValveOpening = new double[nLinks];
        ValveFaultedStuck = new bool[nLinks];

        InstrumentFaults = new InstrumentFaultKind[nInst];
        InstrumentFaultValues = new double[nInst];
        LastInstrumentRawValues = new double[nInst];

        ResetToInitialSpec();
    }

    public void ResetToInitialSpec()
    {
        HydraulicTopologyValidationResult validation = Definition.ValidateTopology();
        Status = validation.IsValid ? NetworkOperationalStatus.Active : NetworkOperationalStatus.InvalidTopology;

        double initTankSum = 0.0;
        for (int i = 0; i < Definition.Nodes.Count; i++)
        {
            HydraulicNodeDefinition nd = Definition.Nodes[i];
            TankVolumesM3[i] = 0.0;
            TankCumulativeOverflowM3[i] = 0.0;
            ConsumerRequestedDemandM3s[i] = 0.0;
            ReservoirHeadM[i] = nd.ElevationM;

            if (nd.Kind == HydraulicNodeKind.Tank && nd.Tank is not null)
            {
                TankVolumesM3[i] = nd.Tank.InitialVolumeM3;
                initTankSum += nd.Tank.InitialVolumeM3;
            }
            else if (nd.Kind == HydraulicNodeKind.Reservoir && nd.Reservoir is not null)
            {
                ReservoirHeadM[i] = nd.Reservoir.InitialHeadM;
            }
            else if (nd.Kind == HydraulicNodeKind.Consumer && nd.Consumer is not null)
            {
                ConsumerRequestedDemandM3s[i] = nd.Consumer.InitialRequestedDemandM3s;
            }
        }

        for (int e = 0; e < Definition.Links.Count; e++)
        {
            HydraulicLinkDefinition lk = Definition.Links[e];
            PumpRunning[e] = false;
            PumpPowered[e] = true;
            PumpFaulted[e] = false;
            PumpRelativeSpeed[e] = 1.0;
            ValveOpening[e] = 1.0;
            ValveFaultedStuck[e] = false;

            if (lk.Kind == HydraulicLinkKind.Pump && lk.Pump is not null)
            {
                PumpRunning[e] = lk.Pump.InitialRunning;
                PumpRelativeSpeed[e] = lk.Pump.InitialRelativeSpeed;
            }
            else if (lk.Kind == HydraulicLinkKind.Valve && lk.Valve is not null)
            {
                ValveOpening[e] = lk.Valve.InitialOpening;
            }
        }

        Array.Clear(InstrumentFaults, 0, InstrumentFaults.Length);
        Array.Clear(InstrumentFaultValues, 0, InstrumentFaultValues.Length);
        Array.Clear(LastInstrumentRawValues, 0, LastInstrumentRawValues.Length);

        InitialTotalTankVolumeM3 = initTankSum;
        CumulativeInflowM3 = 0.0;
        CumulativeOutflowM3 = 0.0;
        CumulativeOverflowM3 = 0.0;
        CumulativeElectricalEnergyJ = 0.0;
        CumulativeHydraulicEnergyJ = 0.0;
        CumulativeFrictionLossJ = 0.0;
        WarmStartFlows = null;
        WarmStartHeads = null;
        LastStepResult = null;
    }

    public HydraulicNetworkStateSnapshot CreateSnapshot() => new(
        Definition.NetworkId,
        Status,
        (double[])TankVolumesM3.Clone(),
        (double[])TankCumulativeOverflowM3.Clone(),
        (bool[])PumpRunning.Clone(),
        (bool[])PumpPowered.Clone(),
        (bool[])PumpFaulted.Clone(),
        (double[])PumpRelativeSpeed.Clone(),
        (double[])ValveOpening.Clone(),
        (bool[])ValveFaultedStuck.Clone(),
        (double[])ConsumerRequestedDemandM3s.Clone(),
        (double[])ReservoirHeadM.Clone(),
        (InstrumentFaultKind[])InstrumentFaults.Clone(),
        (double[])InstrumentFaultValues.Clone(),
        InitialTotalTankVolumeM3,
        CumulativeInflowM3,
        CumulativeOutflowM3,
        CumulativeOverflowM3,
        CumulativeElectricalEnergyJ,
        CumulativeHydraulicEnergyJ,
        CumulativeFrictionLossJ,
        WarmStartFlows is not null ? (double[])WarmStartFlows.Clone() : null,
        WarmStartHeads is not null ? (double[])WarmStartHeads.Clone() : null);

    public void RestoreSnapshot(HydraulicNetworkStateSnapshot snap)
    {
        if (snap.TankVolumesM3.Length != Definition.Nodes.Count || snap.PumpRunning.Length != Definition.Links.Count)
        {
            throw new InvalidOperationException($"Snapshot array dimensions do not match topology of network '{Definition.NetworkId}'.");
        }

        Status = snap.Status;
        Array.Copy(snap.TankVolumesM3, TankVolumesM3, TankVolumesM3.Length);
        Array.Copy(snap.TankCumulativeOverflowM3, TankCumulativeOverflowM3, TankCumulativeOverflowM3.Length);
        Array.Copy(snap.PumpRunning, PumpRunning, PumpRunning.Length);
        Array.Copy(snap.PumpPowered, PumpPowered, PumpPowered.Length);
        Array.Copy(snap.PumpFaulted, PumpFaulted, PumpFaulted.Length);
        Array.Copy(snap.PumpRelativeSpeed, PumpRelativeSpeed, PumpRelativeSpeed.Length);
        Array.Copy(snap.ValveOpening, ValveOpening, ValveOpening.Length);
        Array.Copy(snap.ValveFaultedStuck, ValveFaultedStuck, ValveFaultedStuck.Length);
        Array.Copy(snap.ConsumerRequestedDemandM3s, ConsumerRequestedDemandM3s, ConsumerRequestedDemandM3s.Length);
        Array.Copy(snap.ReservoirHeadM, ReservoirHeadM, ReservoirHeadM.Length);
        Array.Copy(snap.InstrumentFaults, InstrumentFaults, Math.Min(snap.InstrumentFaults.Length, InstrumentFaults.Length));
        Array.Copy(snap.InstrumentFaultValues, InstrumentFaultValues, Math.Min(snap.InstrumentFaultValues.Length, InstrumentFaultValues.Length));

        InitialTotalTankVolumeM3 = snap.InitialTotalTankVolumeM3;
        CumulativeInflowM3 = snap.CumulativeInflowM3;
        CumulativeOutflowM3 = snap.CumulativeOutflowM3;
        CumulativeOverflowM3 = snap.CumulativeOverflowM3;
        CumulativeElectricalEnergyJ = snap.CumulativeElectricalEnergyJ;
        CumulativeHydraulicEnergyJ = snap.CumulativeHydraulicEnergyJ;
        CumulativeFrictionLossJ = snap.CumulativeFrictionLossJ;
        WarmStartFlows = snap.WarmStartFlows is not null ? (double[])snap.WarmStartFlows.Clone() : null;
        WarmStartHeads = snap.WarmStartHeads is not null ? (double[])snap.WarmStartHeads.Clone() : null;
    }
}

/// <summary>
/// Multi-network deterministic hydraulic time engine (M2 Industrial Simulation Core):
/// - Independent of rendering FPS via fixed-tick accumulator with frame budget capping.
/// - Runs multiple independent or coupled facilities on one synchronized simulation clock.
/// - Deterministic ordered command queue (TargetTick, Sequence) for exact replay and debugging.
/// - Conservative event-driven tank sub-stepping (zero silent volume clamping).
/// - Rollback & halt policy on convergence failure (never commits NaN or invalid physics).
/// </summary>
public sealed class HydraulicSimulationEngine : IProcessSignalSource
{
    public const string CurrentSchemaVersion = "0.2.0-m2-experimental";

    private readonly SortedDictionary<string, HydraulicNetworkRuntime> _networks = new(StringComparer.Ordinal);
    private readonly GlobalGradientHydraulicSolver _solver;
    private readonly HydraulicSolverOptions _options;
    private readonly List<HydraulicCommand> _pendingCommands = [];
    private readonly List<HydraulicCommand> _commandHistory = [];
    private DeterministicRng _rng;
    private long _nextCommandSequence = 1;

    public string ScenarioId { get; }
    public ulong RootSeed { get; private set; }
    public SimulationClock Clock { get; private set; }
    public double TimeAccumulatorSeconds { get; private set; }
    public double SpeedMultiplier { get; private set; } = 1.0;
    public bool IsPaused { get; private set; }
    public int MaxTicksPerFrame { get; set; } = 10;

    public IReadOnlyCollection<HydraulicNetworkRuntime> Networks => _networks.Values;
    public IReadOnlyList<HydraulicCommand> CommandHistory => _commandHistory;
    public IReadOnlyList<HydraulicCommand> PendingCommands => _pendingCommands;

    public HydraulicSimulationEngine(
        string scenarioId,
        ulong rootSeed,
        double tickDurationSeconds = 0.5,
        HydraulicSolverOptions? solverOptions = null)
    {
        if (string.IsNullOrWhiteSpace(scenarioId)) throw new ArgumentException("ScenarioId required.", nameof(scenarioId));
        PhysicalValidation.RequirePositive(tickDurationSeconds, nameof(tickDurationSeconds));

        ScenarioId = scenarioId.Trim();
        RootSeed = rootSeed;
        Clock = new SimulationClock(0, tickDurationSeconds);
        _options = solverOptions ?? new HydraulicSolverOptions();
        _solver = new GlobalGradientHydraulicSolver(_options);
        _rng = DeterministicRng.CreateSubsystemStream(rootSeed, $"m2.hydraulics.{ScenarioId}");
    }

    public HydraulicNetworkRuntime RegisterNetwork(HydraulicNetworkDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (_networks.ContainsKey(definition.NetworkId))
        {
            throw new InvalidOperationException($"Hydraulic network '{definition.NetworkId}' is already registered.");
        }

        HydraulicNetworkRuntime runtime = new(definition);
        _networks.Add(definition.NetworkId, runtime);
        return runtime;
    }

    public bool TryGetNetwork(string networkId, out HydraulicNetworkRuntime runtime) =>
        _networks.TryGetValue(networkId, out runtime!);

    public void SetPaused(bool paused) => IsPaused = paused;

    public void SetSpeedMultiplier(double multiplier)
    {
        PhysicalValidation.RequireInRange(multiplier, 0.1, 100.0, nameof(multiplier));
        SpeedMultiplier = multiplier;
    }

    public HydraulicCommand EnqueueCommand(
        string networkId,
        string targetId,
        HydraulicCommandKind kind,
        double numericValue = 0.0,
        bool boolValue = false,
        long? targetTick = null,
        string reason = "")
    {
        long scheduledTick = targetTick ?? (Clock.Tick + 1);
        if (scheduledTick < Clock.Tick) scheduledTick = Clock.Tick + 1;
        HydraulicCommand cmd = new(_nextCommandSequence++, scheduledTick, networkId, targetId, kind, numericValue, boolValue, reason);
        _pendingCommands.Add(cmd);
        return cmd;
    }

    /// <summary>
    /// Advances real frame elapsed time through a fixed-tick accumulator completely independent of rendering FPS.
    /// Returns the list of per-tick network step results executed during this frame (bounded by MaxTicksPerFrame).
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<string, HydraulicStepResult>> AdvanceFrame(double frameDeltaSeconds)
    {
        if (IsPaused || frameDeltaSeconds <= 0.0 || !double.IsFinite(frameDeltaSeconds))
        {
            return [];
        }

        // Clamp single huge frame hitch (e.g., window drag) to avoid spiral-of-death
        double clampedDt = Math.Min(frameDeltaSeconds, 0.25);
        TimeAccumulatorSeconds += clampedDt * SpeedMultiplier;

        List<IReadOnlyDictionary<string, HydraulicStepResult>> executedTicks = [];
        int ticksRun = 0;
        double fixedDt = Clock.TickDurationSeconds;

        while (TimeAccumulatorSeconds + 1.0e-12 >= fixedDt && ticksRun < MaxTicksPerFrame)
        {
            TimeAccumulatorSeconds = Math.Max(0.0, TimeAccumulatorSeconds - fixedDt);
            executedTicks.Add(StepOneTick());
            ticksRun++;
        }

        if (ticksRun == MaxTicksPerFrame && TimeAccumulatorSeconds > fixedDt * 2.0)
        {
            // Shed excess accumulated frame lag cleanly without mutating tick dt
            TimeAccumulatorSeconds = fixedDt;
        }

        return executedTicks;
    }

    /// <summary>
    /// Advances the entire multi-network plant by an exact number of fixed simulation ticks.
    /// </summary>
    public IReadOnlyDictionary<string, HydraulicStepResult> StepTicks(int tickCount)
    {
        if (tickCount <= 0) throw new ArgumentOutOfRangeException(nameof(tickCount), "Tick count must be positive.");
        IReadOnlyDictionary<string, HydraulicStepResult> last = new Dictionary<string, HydraulicStepResult>();
        for (int i = 0; i < tickCount; i++)
        {
            last = StepOneTick();
        }
        return last;
    }

    /// <summary>
    /// Executes one deterministic fixed simulation tick across all registered networks simultaneously.
    /// Tick evaluation order (per SIMULATION_SPEC.md):
    ///   1. Advance simulation clock.
    ///   2. Apply queued external commands deterministically ordered by (TargetTick, Sequence).
    ///   3. Solve each network with conservative event-driven tank integration.
    ///   4. Sample instruments & generate alarms / mass-energy audit.
    /// </summary>
    public IReadOnlyDictionary<string, HydraulicStepResult> StepOneTick()
    {
        Clock.Advance(1);
        long currentTick = Clock.Tick;

        ApplyDueCommands(currentTick);

        Dictionary<string, HydraulicStepResult> results = new(_networks.Count, StringComparer.Ordinal);
        foreach (HydraulicNetworkRuntime runtime in _networks.Values)
        {
            HydraulicStepResult stepRes = StepSingleNetwork(runtime, currentTick, Clock.TickDurationSeconds);
            runtime.LastStepResult = stepRes;
            results[runtime.Definition.NetworkId] = stepRes;
        }

        return results;
    }

    public void ResetAllNetworks()
    {
        Clock = new SimulationClock(0, Clock.TickDurationSeconds);
        TimeAccumulatorSeconds = 0.0;
        _rng = DeterministicRng.CreateSubsystemStream(RootSeed, $"m2.hydraulics.{ScenarioId}");
        _pendingCommands.Clear();
        _commandHistory.Clear();
        _nextCommandSequence = 1;

        foreach (HydraulicNetworkRuntime rt in _networks.Values)
        {
            rt.ResetToInitialSpec();
        }
    }

    public bool TryReadSignal(string networkId, string instrumentId, out InstrumentReading reading)
    {
        if (_networks.TryGetValue(networkId, out HydraulicNetworkRuntime? rt) && rt.LastStepResult is not null)
        {
            IReadOnlyList<InstrumentReading> list = rt.LastStepResult.Instruments;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].InstrumentId, instrumentId, StringComparison.Ordinal))
                {
                    reading = list[i];
                    return true;
                }
            }
        }

        reading = default!;
        return false;
    }

    public IReadOnlyList<InstrumentReading> GetAllReadings(string networkId)
    {
        return _networks.TryGetValue(networkId, out HydraulicNetworkRuntime? rt) && rt.LastStepResult is not null
            ? rt.LastStepResult.Instruments
            : [];
    }

    private void ApplyDueCommands(long currentTick)
    {
        if (_pendingCommands.Count == 0) return;

        _pendingCommands.Sort((a, b) =>
        {
            int cmp = a.TargetTick.CompareTo(b.TargetTick);
            return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
        });

        int appliedCount = 0;
        for (int i = 0; i < _pendingCommands.Count; i++)
        {
            HydraulicCommand cmd = _pendingCommands[i];
            if (cmd.TargetTick > currentTick) break;

            appliedCount++;
            _commandHistory.Add(cmd);
            ExecuteCommand(cmd);
        }

        if (appliedCount > 0)
        {
            _pendingCommands.RemoveRange(0, appliedCount);
        }
    }

    private void ExecuteCommand(HydraulicCommand cmd)
    {
        if (!_networks.TryGetValue(cmd.NetworkId, out HydraulicNetworkRuntime? rt))
        {
            return;
        }

        HydraulicNetworkDefinition def = rt.Definition;
        switch (cmd.Kind)
        {
            case HydraulicCommandKind.SetPumpRunning:
                if (def.TryGetLinkIndex(cmd.TargetId, out int pIdx) && def.Links[pIdx].Kind == HydraulicLinkKind.Pump)
                {
                    rt.PumpRunning[pIdx] = cmd.BoolValue;
                }
                break;

            case HydraulicCommandKind.SetPumpSpeed:
                if (def.TryGetLinkIndex(cmd.TargetId, out int psIdx) && def.Links[psIdx].Kind == HydraulicLinkKind.Pump && double.IsFinite(cmd.NumericValue))
                {
                    PumpCurveSpec spec = def.Links[psIdx].Pump!;
                    rt.PumpRelativeSpeed[psIdx] = Math.Clamp(cmd.NumericValue, spec.MinRelativeSpeed, spec.MaxRelativeSpeed);
                }
                break;

            case HydraulicCommandKind.SetPumpPower:
                if (def.TryGetLinkIndex(cmd.TargetId, out int ppIdx) && def.Links[ppIdx].Kind == HydraulicLinkKind.Pump)
                {
                    rt.PumpPowered[ppIdx] = cmd.BoolValue;
                }
                break;

            case HydraulicCommandKind.SetValveOpening:
                if (def.TryGetLinkIndex(cmd.TargetId, out int vIdx)
                    && def.Links[vIdx].Kind == HydraulicLinkKind.Valve
                    && !rt.ValveFaultedStuck[vIdx]
                    && double.IsFinite(cmd.NumericValue))
                {
                    rt.ValveOpening[vIdx] = Math.Clamp(cmd.NumericValue, 0.0, 1.0);
                }
                break;

            case HydraulicCommandKind.SetConsumerDemand:
                if (def.TryGetNodeIndex(cmd.TargetId, out int cIdx)
                    && def.Nodes[cIdx].Kind == HydraulicNodeKind.Consumer
                    && double.IsFinite(cmd.NumericValue))
                {
                    rt.ConsumerRequestedDemandM3s[cIdx] = Math.Max(0.0, cmd.NumericValue);
                }
                break;

            case HydraulicCommandKind.SetReservoirHead:
                if (def.TryGetNodeIndex(cmd.TargetId, out int rIdx)
                    && def.Nodes[rIdx].Kind == HydraulicNodeKind.Reservoir
                    && double.IsFinite(cmd.NumericValue))
                {
                    rt.ReservoirHeadM[rIdx] = cmd.NumericValue;
                }
                break;

            case HydraulicCommandKind.InjectEquipmentFault:
                if (def.TryGetLinkIndex(cmd.TargetId, out int fIdx))
                {
                    if (def.Links[fIdx].Kind == HydraulicLinkKind.Pump) rt.PumpFaulted[fIdx] = true;
                    else if (def.Links[fIdx].Kind == HydraulicLinkKind.Valve) rt.ValveFaultedStuck[fIdx] = true;
                }
                break;

            case HydraulicCommandKind.ClearEquipmentFault:
                if (def.TryGetLinkIndex(cmd.TargetId, out int cfIdx))
                {
                    if (def.Links[cfIdx].Kind == HydraulicLinkKind.Pump) rt.PumpFaulted[cfIdx] = false;
                    else if (def.Links[cfIdx].Kind == HydraulicLinkKind.Valve) rt.ValveFaultedStuck[cfIdx] = false;
                }
                break;

            case HydraulicCommandKind.InjectInstrumentFault:
                if (def.TryGetInstrumentIndex(cmd.TargetId, out int iIdx))
                {
                    InstrumentFaultKind fKind = (InstrumentFaultKind)Math.Clamp((int)Math.Round(cmd.NumericValue), 0, 3);
                    rt.InstrumentFaults[iIdx] = fKind == InstrumentFaultKind.None ? InstrumentFaultKind.Offline : fKind;
                    rt.InstrumentFaultValues[iIdx] = fKind == InstrumentFaultKind.StuckValue
                        ? rt.LastInstrumentRawValues[iIdx]
                        : (cmd.BoolValue ? 0.0 : cmd.NumericValue);
                }
                break;

            case HydraulicCommandKind.ClearInstrumentFault:
                if (def.TryGetInstrumentIndex(cmd.TargetId, out int ciIdx))
                {
                    rt.InstrumentFaults[ciIdx] = InstrumentFaultKind.None;
                    rt.InstrumentFaultValues[ciIdx] = 0.0;
                }
                break;

            case HydraulicCommandKind.SetNetworkPaused:
                if (rt.Status == NetworkOperationalStatus.Active && cmd.BoolValue)
                {
                    rt.Status = NetworkOperationalStatus.PausedByUser;
                }
                else if (rt.Status == NetworkOperationalStatus.PausedByUser && !cmd.BoolValue)
                {
                    rt.Status = NetworkOperationalStatus.Active;
                }
                break;
        }
    }

    private HydraulicStepResult StepSingleNetwork(HydraulicNetworkRuntime rt, long tick, double tickDt)
    {
        Stopwatch sw = Stopwatch.StartNew();
        HydraulicNetworkDefinition def = rt.Definition;
        int nNodes = def.Nodes.Count;
        int nLinks = def.Links.Count;

        if (rt.Status != NetworkOperationalStatus.Active)
        {
            sw.Stop();
            List<HydraulicAlarm> haltedAlarms = [];
            if (rt.Status == NetworkOperationalStatus.InvalidTopology)
            {
                HydraulicTopologyValidationResult val = def.ValidateTopology();
                haltedAlarms.Add(new HydraulicAlarm(
                    tick, def.NetworkId, def.NetworkId,
                    HydraulicAlarmCode.InvalidTopology, HydraulicAlarmSeverity.Critical,
                    string.Join(" | ", val.Errors)));
            }
            else if (rt.Status == NetworkOperationalStatus.HaltedConvergenceFailure)
            {
                haltedAlarms.Add(new HydraulicAlarm(
                    tick, def.NetworkId, def.NetworkId,
                    HydraulicAlarmCode.SolverConvergenceFailure, HydraulicAlarmSeverity.Critical,
                    "Network remains halted after prior convergence failure; reset required."));
            }

            return BuildInactiveResult(rt, tick, tickDt, sw.Elapsed.TotalMilliseconds, haltedAlarms);
        }

        // Candidate backup for atomic rollback if convergence fails mid-tick (never commit invalid physics!)
        double[] candidateTankVols = (double[])rt.TankVolumesM3.Clone();
        double[] candidateTankOverflow = (double[])rt.TankCumulativeOverflowM3.Clone();
        double[] stepTankOverflow = new double[nNodes];

        double stepExtInflow = 0.0;
        double stepExtOutflow = 0.0;
        double stepOverflow = 0.0;
        double stepHydEnergyJ = 0.0;
        double stepElecEnergyJ = 0.0;
        double stepFrictionEnergyJ = 0.0;

        // Time-weighted averages across sub-steps for reporting & audit
        double[] avgNodeHeads = new double[nNodes];
        double[] avgNodeDelivered = new double[nNodes];
        double[] avgLinkFlows = new double[nLinks];
        double[] avgLinkHeadLoss = new double[nLinks];
        double[] avgLinkPumpGain = new double[nLinks];
        double[] avgLinkHydPower = new double[nLinks];
        double[] avgLinkElecPower = new double[nLinks];
        double[] avgLinkEff = new double[nLinks];
        double[] avgTankNetInflow = new double[nNodes];
        double[] maxNodeResiduals = new double[nNodes];
        bool[] lastLinkOpen = new bool[nLinks];
        bool[] lastLinkRevBlocked = new bool[nLinks];
        IReadOnlyList<ComponentSolveDiagnostic> lastComponents = [];

        double remDt = tickDt;
        int subSteps = 0;
        int totalGgaIters = 0;
        bool allSubStepsConverged = true;

        double[] fixedHeads = new double[nNodes];
        bool[] blockOutflow = new bool[nNodes];
        bool[] blockInflow = new bool[nNodes];

        while (remDt > 1.0e-12 && subSteps < _options.MaxSubStepsPerTick)
        {
            subSteps++;

            // Compute current fixed heads & tank boundary flags from candidateTankVols
            for (int i = 0; i < nNodes; i++)
            {
                HydraulicNodeDefinition nd = def.Nodes[i];
                blockOutflow[i] = false;
                blockInflow[i] = false;

                if (nd.Kind == HydraulicNodeKind.Tank)
                {
                    TankSpec t = nd.Tank!;
                    double vol = candidateTankVols[i];
                    double level = vol / t.CrossSectionAreaM2;
                    fixedHeads[i] = nd.ElevationM + level;
                    if (vol <= 1.0e-12) blockOutflow[i] = true;
                    if (!t.AllowOverflow && vol >= t.CapacityM3 - 1.0e-12) blockInflow[i] = true;
                }
                else if (nd.Kind == HydraulicNodeKind.Reservoir)
                {
                    fixedHeads[i] = rt.ReservoirHeadM[i];
                }
                else
                {
                    fixedHeads[i] = nd.ElevationM;
                }
            }

            HydraulicInstantaneousInputs inputs = new()
            {
                FixedHeadsM = fixedHeads,
                TankBlockOutflow = blockOutflow,
                TankBlockInflow = blockInflow,
                PumpRunning = rt.PumpRunning,
                PumpPowered = rt.PumpPowered,
                PumpFaulted = rt.PumpFaulted,
                PumpRelativeSpeed = rt.PumpRelativeSpeed,
                ValveOpening = rt.ValveOpening,
                ConsumerRequestedDemandM3s = rt.ConsumerRequestedDemandM3s
            };

            HydraulicInstantaneousSolution sol = _solver.Solve(def, inputs, rt.WarmStartFlows, rt.WarmStartHeads);
            totalGgaIters += sol.TotalGgaIterations;
            lastComponents = sol.Components;

            if (!sol.AllComponentsConverged || !AreAllFinite(sol))
            {
                allSubStepsConverged = false;
                break;
            }

            rt.WarmStartFlows = sol.LinkFlowsM3s;
            rt.WarmStartHeads = sol.NodeHeadsM;

            // Compute exact event time-to-boundary for all tanks (zero silent volume clamping!)
            double subDt = remDt;
            for (int i = 0; i < nNodes; i++)
            {
                HydraulicNodeDefinition nd = def.Nodes[i];
                if (nd.Kind != HydraulicNodeKind.Tank) continue;

                TankSpec t = nd.Tank!;
                double qNet = sol.FixedNodeNetInflowM3s[i];
                double vol = candidateTankVols[i];

                if (qNet < -1.0e-15 && vol > 1.0e-12)
                {
                    double tEmpty = vol / (-qNet);
                    if (tEmpty < subDt) subDt = Math.Max(tEmpty, _options.MinBoundaryEventStepSeconds);
                }
                else if (qNet > 1.0e-15 && vol < t.CapacityM3 - 1.0e-12)
                {
                    double tFull = (t.CapacityM3 - vol) / qNet;
                    if (tFull < subDt) subDt = Math.Max(tFull, _options.MinBoundaryEventStepSeconds);
                }
            }

            subDt = Math.Min(subDt, remDt);

            // Integrate volumes, overflows, external inflows/outflows, and energies conservatively over subDt
            for (int i = 0; i < nNodes; i++)
            {
                HydraulicNodeDefinition nd = def.Nodes[i];
                avgNodeHeads[i] += sol.NodeHeadsM[i] * subDt;
                avgNodeDelivered[i] += sol.NodeDeliveredDemandM3s[i] * subDt;
                double absR = Math.Abs(sol.NodeResidualsM3s[i]);
                if (absR > maxNodeResiduals[i]) maxNodeResiduals[i] = absR;

                if (nd.Kind == HydraulicNodeKind.Tank)
                {
                    TankSpec t = nd.Tank!;
                    double qNet = sol.FixedNodeNetInflowM3s[i];
                    avgTankNetInflow[i] += qNet * subDt;
                    double deltaV = qNet * subDt;
                    double nextV = candidateTankVols[i] + deltaV;

                    if (nextV > t.CapacityM3)
                    {
                        double excess = nextV - t.CapacityM3;
                        candidateTankVols[i] = t.CapacityM3;
                        if (t.AllowOverflow)
                        {
                            candidateTankOverflow[i] += excess;
                            stepTankOverflow[i] += excess;
                            stepOverflow += excess;
                        }
                        else
                        {
                            // Exact event boundary hit within numeric tolerance (subDt = tFull -> excess ~ 1e-16)
                            candidateTankOverflow[i] += excess;
                            stepTankOverflow[i] += excess;
                            stepOverflow += excess;
                        }
                    }
                    else if (nextV < 0.0)
                    {
                        // Only possible within ~1e-16 roundoff when subDt == tEmpty; keep exact mass accountability
                        candidateTankVols[i] = 0.0;
                    }
                    else
                    {
                        candidateTankVols[i] = nextV;
                    }
                }
                else if (nd.Kind == HydraulicNodeKind.Reservoir)
                {
                    double qNetIntoRes = sol.FixedNodeNetInflowM3s[i];
                    if (qNetIntoRes < 0.0) stepExtInflow += (-qNetIntoRes) * subDt;
                    else stepExtOutflow += qNetIntoRes * subDt;
                }
                else if (nd.Kind == HydraulicNodeKind.Consumer)
                {
                    stepExtOutflow += sol.NodeDeliveredDemandM3s[i] * subDt;
                }
            }

            double rhoG = def.Fluid.SpecificWeightNPerM3;
            for (int e = 0; e < nLinks; e++)
            {
                double q = sol.LinkFlowsM3s[e];
                avgLinkFlows[e] += q * subDt;
                avgLinkHeadLoss[e] += sol.LinkHeadLossM[e] * subDt;
                avgLinkPumpGain[e] += sol.LinkPumpHeadGainM[e] * subDt;
                avgLinkHydPower[e] += sol.LinkHydraulicPowerW[e] * subDt;
                avgLinkElecPower[e] += sol.LinkElectricalPowerW[e] * subDt;
                avgLinkEff[e] += sol.LinkEfficiency[e] * subDt;
                lastLinkOpen[e] = sol.LinkIsOpen[e];
                lastLinkRevBlocked[e] = sol.LinkReverseBlocked[e];

                stepHydEnergyJ += sol.LinkHydraulicPowerW[e] * subDt;
                stepElecEnergyJ += sol.LinkElectricalPowerW[e] * subDt;
                if (def.Links[e].Kind != HydraulicLinkKind.Pump && sol.LinkIsOpen[e])
                {
                    double frictionPowerW = rhoG * Math.Abs(q * sol.LinkHeadLossM[e]);
                    stepFrictionEnergyJ += frictionPowerW * subDt;
                }
            }

            remDt -= subDt;
        }

        sw.Stop();

        // Convergence failure safety policy: DO NOT commit invalid state; rollback candidate volumes and halt network cleanly.
        if (!allSubStepsConverged)
        {
            rt.Status = NetworkOperationalStatus.HaltedConvergenceFailure;
            List<HydraulicAlarm> failAlarms =
            [
                new HydraulicAlarm(
                    tick, def.NetworkId, def.NetworkId,
                    HydraulicAlarmCode.SolverConvergenceFailure, HydraulicAlarmSeverity.Critical,
                    "Hydraulic solver failed to converge; tick state rolled back and network safely halted.")
            ];
            return BuildInactiveResult(rt, tick, tickDt, sw.Elapsed.TotalMilliseconds, failAlarms, lastComponents);
        }

        // Commit validated conservative tank volumes and cumulative counters atomically
        double prevStorageSum = 0.0;
        double nextStorageSum = 0.0;
        for (int i = 0; i < nNodes; i++)
        {
            if (def.Nodes[i].Kind == HydraulicNodeKind.Tank)
            {
                prevStorageSum += rt.TankVolumesM3[i];
                nextStorageSum += candidateTankVols[i];
                rt.TankVolumesM3[i] = candidateTankVols[i];
                rt.TankCumulativeOverflowM3[i] = candidateTankOverflow[i];
            }
        }

        double stepStorageDelta = nextStorageSum - prevStorageSum;
        rt.CumulativeInflowM3 += stepExtInflow;
        rt.CumulativeOutflowM3 += stepExtOutflow;
        rt.CumulativeOverflowM3 += stepOverflow;
        rt.CumulativeElectricalEnergyJ += stepElecEnergyJ;
        rt.CumulativeHydraulicEnergyJ += stepHydEnergyJ;
        rt.CumulativeFrictionLossJ += stepFrictionEnergyJ;

        double invDt = 1.0 / tickDt;
        double maxLocalNodeRes = 0.0;
        List<HydraulicNodeResult> nodeResults = new(nNodes);
        List<HydraulicTankResult> tankResults = [];
        List<HydraulicAlarm> alarms = [];

        for (int i = 0; i < nNodes; i++)
        {
            HydraulicNodeDefinition nd = def.Nodes[i];
            double hMean = avgNodeHeads[i] * invDt;
            double delMean = avgNodeDelivered[i] * invDt;
            double req = nd.Kind == HydraulicNodeKind.Consumer ? rt.ConsumerRequestedDemandM3s[i] : 0.0;
            double unmet = Math.Max(0.0, req - delMean);
            double pGauge = UnitConversions.HydraulicHeadToGaugePressurePa(hMean, nd.ElevationM, def.Fluid.DensityKgPerM3);
            double pAbs = UnitConversions.GaugeToAbsolutePressurePa(pGauge);

            if (maxNodeResiduals[i] > maxLocalNodeRes) maxLocalNodeRes = maxNodeResiduals[i];

            nodeResults.Add(new HydraulicNodeResult(
                nd.NodeId, nd.Kind, hMean, nd.ElevationM, pGauge, pAbs, req, delMean, unmet, maxNodeResiduals[i]));

            if (nd.Kind == HydraulicNodeKind.Consumer && req > 1.0e-9 && unmet > req * 0.01)
            {
                alarms.Add(new HydraulicAlarm(
                    tick, def.NetworkId, nd.NodeId, HydraulicAlarmCode.DemandUnmet, HydraulicAlarmSeverity.Warning,
                    $"Consumer '{nd.NodeId}' unmet demand: {UnitConversions.FlowM3sToM3h(unmet):F2} m³/h (P={UnitConversions.PaToBar(pGauge):F2} bar)."));
            }

            if (nd.Kind == HydraulicNodeKind.Tank)
            {
                TankSpec t = nd.Tank!;
                double vol = rt.TankVolumesM3[i];
                double level = vol / t.CrossSectionAreaM2;
                double frac = vol / t.CapacityM3;
                bool isEmpty = vol <= 1.0e-9;
                bool isFull = vol >= t.CapacityM3 - 1.0e-9;

                tankResults.Add(new HydraulicTankResult(
                    nd.NodeId, vol, t.CapacityM3, level, t.MaxHeightM, frac,
                    avgTankNetInflow[i] * invDt, stepTankOverflow[i], rt.TankCumulativeOverflowM3[i],
                    isEmpty, isFull));

                if (isEmpty)
                {
                    alarms.Add(new HydraulicAlarm(tick, def.NetworkId, nd.NodeId, HydraulicAlarmCode.TankEmpty, HydraulicAlarmSeverity.Critical, $"Tank '{nd.NodeId}' is empty (0.0%)."));
                }
                else if (frac <= t.LowLevelAlarmFraction)
                {
                    alarms.Add(new HydraulicAlarm(tick, def.NetworkId, nd.NodeId, HydraulicAlarmCode.TankLowLevel, HydraulicAlarmSeverity.Warning, $"Tank '{nd.NodeId}' low level ({frac * 100.0:F1}%)."));
                }

                if (stepTankOverflow[i] > 1.0e-9)
                {
                    alarms.Add(new HydraulicAlarm(tick, def.NetworkId, nd.NodeId, HydraulicAlarmCode.TankOverflow, HydraulicAlarmSeverity.Critical, $"Tank '{nd.NodeId}' overflowing ({stepTankOverflow[i]:F4} m³ in tick)."));
                }
                else if (isFull)
                {
                    alarms.Add(new HydraulicAlarm(tick, def.NetworkId, nd.NodeId, HydraulicAlarmCode.TankFull, HydraulicAlarmSeverity.Info, $"Tank '{nd.NodeId}' reached full capacity (100.0%)."));
                }
                else if (frac >= t.HighLevelAlarmFraction)
                {
                    alarms.Add(new HydraulicAlarm(tick, def.NetworkId, nd.NodeId, HydraulicAlarmCode.TankHighLevel, HydraulicAlarmSeverity.Warning, $"Tank '{nd.NodeId}' high level ({frac * 100.0:F1}%)."));
                }
            }
        }

        double totalElecW = 0.0;
        double totalHydW = 0.0;
        List<HydraulicLinkResult> linkResults = new(nLinks);
        for (int e = 0; e < nLinks; e++)
        {
            HydraulicLinkDefinition lk = def.Links[e];
            double qMean = avgLinkFlows[e] * invDt;
            double hlMean = avgLinkHeadLoss[e] * invDt;
            double pgMean = avgLinkPumpGain[e] * invDt;
            double phMean = avgLinkHydPower[e] * invDt;
            double peMean = avgLinkElecPower[e] * invDt;
            double effMean = avgLinkEff[e] * invDt;
            double area = lk.Kind switch
            {
                HydraulicLinkKind.Pipe => lk.Pipe!.CrossSectionAreaM2,
                HydraulicLinkKind.Valve => lk.Valve!.CrossSectionAreaM2,
                _ => 0.017671458676442588 // DN150 reference nozzle area for pump velocity indicator
            };
            double vel = area > 1.0e-9 ? Math.Abs(qMean) / area : 0.0;

            totalElecW += peMean;
            totalHydW += phMean;

            linkResults.Add(new HydraulicLinkResult(
                lk.LinkId, lk.Kind, qMean, vel, hlMean, pgMean, phMean, peMean, effMean,
                lastLinkOpen[e], qMean < -1.0e-10));

            if (lastLinkRevBlocked[e])
            {
                alarms.Add(new HydraulicAlarm(tick, def.NetworkId, lk.LinkId, HydraulicAlarmCode.ReverseFlowBlocked, HydraulicAlarmSeverity.Info, $"Check valve / pump '{lk.LinkId}' blocked reverse flow."));
            }

            if (lk.Kind == HydraulicLinkKind.Pump)
            {
                PumpCurveSpec p = lk.Pump!;
                if (rt.PumpFaulted[e])
                {
                    alarms.Add(new HydraulicAlarm(tick, def.NetworkId, lk.LinkId, HydraulicAlarmCode.PumpFaulted, HydraulicAlarmSeverity.Critical, $"Pump '{lk.LinkId}' faulted."));
                }
                else if (rt.PumpRunning[e] && !rt.PumpPowered[e])
                {
                    alarms.Add(new HydraulicAlarm(tick, def.NetworkId, lk.LinkId, HydraulicAlarmCode.PumpPowerLoss, HydraulicAlarmSeverity.Critical, $"Pump '{lk.LinkId}' commanded ON without electrical power."));
                }
                else if (rt.PumpRunning[e] && rt.PumpPowered[e])
                {
                    if (Math.Abs(qMean) <= 1.0e-7)
                    {
                        alarms.Add(new HydraulicAlarm(tick, def.NetworkId, lk.LinkId, HydraulicAlarmCode.PumpDeadHead, HydraulicAlarmSeverity.Warning, $"Pump '{lk.LinkId}' dead-heading at shutoff (Q=0, P_elec={UnitConversions.WattsToKilowatts(peMean):F2} kW)."));
                    }
                    else if (qMean > p.NominalRunoutFlowM3s * rt.PumpRelativeSpeed[e] * 0.95)
                    {
                        alarms.Add(new HydraulicAlarm(tick, def.NetworkId, lk.LinkId, HydraulicAlarmCode.PumpRunout, HydraulicAlarmSeverity.Warning, $"Pump '{lk.LinkId}' operating near/beyond runout flow."));
                    }

                    // Simplified low-suction warning (NOT a certified cavitation model)
                    if (def.TryGetNodeIndex(lk.FromNodeId, out int sucIdx) && nodeResults[sucIdx].GaugePressurePa < p.LowSuctionWarningGaugePa)
                    {
                        alarms.Add(new HydraulicAlarm(tick, def.NetworkId, lk.LinkId, HydraulicAlarmCode.PumpLowSuctionPressure, HydraulicAlarmSeverity.Warning, $"Pump '{lk.LinkId}' low suction pressure warning ({UnitConversions.PaToBar(nodeResults[sucIdx].GaugePressurePa):F2} bar gauge; simplified heuristic)."));
                    }
                }
            }
        }

        for (int c = 0; c < lastComponents.Count; c++)
        {
            if (lastComponents[c].IsIsolatedNoReferenceHead)
            {
                alarms.Add(new HydraulicAlarm(
                    tick, def.NetworkId, $"{def.NetworkId}:comp-{c}",
                    HydraulicAlarmCode.IsolatedComponentNoReferenceHead, HydraulicAlarmSeverity.Warning,
                    lastComponents[c].StatusMessage));
            }
        }

        // Sample instruments cleanly from real physical outputs
        List<InstrumentReading> readings = SampleInstruments(rt, tick, nodeResults, linkResults, tankResults, alarms);

        // Permanent mass conservation audit (step and cumulative)
        double stepMassError = stepExtInflow - stepExtOutflow - stepStorageDelta - stepOverflow;
        double cumStorageDelta = nextStorageSum - rt.InitialTotalTankVolumeM3;
        double cumMassError = rt.CumulativeInflowM3 - rt.CumulativeOutflowM3 - cumStorageDelta - rt.CumulativeOverflowM3;

        double stepScale = Math.Max(1.0, Math.Abs(stepExtInflow) + Math.Abs(stepExtOutflow) + Math.Abs(stepStorageDelta) + Math.Abs(stepOverflow));
        double cumScale = Math.Max(1.0, Math.Abs(rt.CumulativeInflowM3) + Math.Abs(rt.CumulativeOutflowM3) + Math.Abs(cumStorageDelta) + Math.Abs(rt.CumulativeOverflowM3));

        bool stepConserved = Math.Abs(stepMassError) <= _options.MassBalanceAbsoluteToleranceM3 + _options.MassBalanceRelativeTolerance * stepScale;
        bool cumConserved = Math.Abs(cumMassError) <= _options.MassBalanceAbsoluteToleranceM3 + _options.MassBalanceRelativeTolerance * cumScale;
        bool localConserved = maxLocalNodeRes <= _options.NodalContinuityToleranceM3s * 10.0;

        MassEnergyAudit audit = new(
            stepExtInflow,
            stepExtOutflow,
            stepStorageDelta,
            stepOverflow,
            stepMassError,
            rt.CumulativeInflowM3,
            rt.CumulativeOutflowM3,
            cumStorageDelta,
            rt.CumulativeOverflowM3,
            cumMassError,
            maxLocalNodeRes,
            stepHydEnergyJ,
            stepElecEnergyJ,
            stepFrictionEnergyJ,
            totalElecW,
            totalHydW,
            stepConserved && cumConserved && localConserved);

        return new HydraulicStepResult(
            def.NetworkId,
            tick,
            Clock.ElapsedSeconds,
            tickDt,
            subSteps,
            Converged: true,
            TotalGgaIterations: totalGgaIters,
            SolveTimeMs: sw.Elapsed.TotalMilliseconds,
            Status: rt.Status,
            Audit: audit,
            Nodes: nodeResults,
            Links: linkResults,
            Tanks: tankResults,
            Instruments: readings,
            Components: lastComponents,
            Alarms: alarms);
    }

    private List<InstrumentReading> SampleInstruments(
        HydraulicNetworkRuntime rt,
        long tick,
        List<HydraulicNodeResult> nodes,
        List<HydraulicLinkResult> links,
        List<HydraulicTankResult> tanks,
        List<HydraulicAlarm> alarms)
    {
        HydraulicNetworkDefinition def = rt.Definition;
        List<InstrumentReading> readings = new(def.Instruments.Count);
        for (int i = 0; i < def.Instruments.Count; i++)
        {
            InstrumentSpec spec = def.Instruments[i];
            double rawVal = 0.0;
            if (spec.Kind == InstrumentMeasurementKind.FlowRateM3s && def.TryGetLinkIndex(spec.TargetId, out int lIdx))
            {
                rawVal = links[lIdx].FlowRateM3s;
            }
            else if (spec.Kind == InstrumentMeasurementKind.GaugePressurePa && def.TryGetNodeIndex(spec.TargetId, out int nIdx))
            {
                rawVal = nodes[nIdx].GaugePressurePa;
            }
            else if (spec.Kind == InstrumentMeasurementKind.TankLevelM)
            {
                for (int t = 0; t < tanks.Count; t++)
                {
                    if (string.Equals(tanks[t].NodeId, spec.TargetId, StringComparison.Ordinal))
                    {
                        rawVal = tanks[t].LevelM;
                        break;
                    }
                }
            }

            rt.LastInstrumentRawValues[i] = rawVal;
            double reported = rawVal;
            SignalQuality quality = SignalQuality.Good;

            if (spec.NoiseAmplitude > 0.0)
            {
                double jitter = (_rng.NextDouble() * 2.0 - 1.0) * spec.NoiseAmplitude;
                reported += jitter;
            }

            if (spec.Resolution > 0.0)
            {
                reported = Math.Round(reported / spec.Resolution) * spec.Resolution;
            }

            switch (rt.InstrumentFaults[i])
            {
                case InstrumentFaultKind.Offline:
                    quality = SignalQuality.BadSensorFault;
                    reported = 0.0;
                    alarms.Add(new HydraulicAlarm(tick, def.NetworkId, spec.InstrumentId, HydraulicAlarmCode.InstrumentFault, HydraulicAlarmSeverity.Warning, $"Instrument '{spec.InstrumentId}' offline fault."));
                    break;
                case InstrumentFaultKind.StuckValue:
                    quality = SignalQuality.Uncertain;
                    reported = rt.InstrumentFaultValues[i];
                    alarms.Add(new HydraulicAlarm(tick, def.NetworkId, spec.InstrumentId, HydraulicAlarmCode.InstrumentFault, HydraulicAlarmSeverity.Warning, $"Instrument '{spec.InstrumentId}' stuck signal."));
                    break;
                case InstrumentFaultKind.FixedBias:
                    quality = SignalQuality.Uncertain;
                    reported += rt.InstrumentFaultValues[i];
                    alarms.Add(new HydraulicAlarm(tick, def.NetworkId, spec.InstrumentId, HydraulicAlarmCode.InstrumentFault, HydraulicAlarmSeverity.Warning, $"Instrument '{spec.InstrumentId}' biased reading."));
                    break;
            }

            readings.Add(new InstrumentReading(spec.InstrumentId, spec.Kind, spec.TargetId, rawVal, reported, spec.EngineeringUnit, quality));
        }
        return readings;
    }

    private HydraulicStepResult BuildInactiveResult(
        HydraulicNetworkRuntime rt,
        long tick,
        double tickDt,
        double solveMs,
        List<HydraulicAlarm> alarms,
        IReadOnlyList<ComponentSolveDiagnostic>? components = null)
    {
        HydraulicNetworkDefinition def = rt.Definition;
        List<HydraulicNodeResult> nodes = [];
        List<HydraulicTankResult> tanks = [];
        double currentStorage = 0.0;

        for (int i = 0; i < def.Nodes.Count; i++)
        {
            HydraulicNodeDefinition nd = def.Nodes[i];
            double head = nd.ElevationM;
            if (nd.Kind == HydraulicNodeKind.Tank && nd.Tank is not null)
            {
                double vol = rt.TankVolumesM3[i];
                currentStorage += vol;
                double lvl = vol / nd.Tank.CrossSectionAreaM2;
                head = nd.ElevationM + lvl;
                tanks.Add(new HydraulicTankResult(
                    nd.NodeId, vol, nd.Tank.CapacityM3, lvl, nd.Tank.MaxHeightM, vol / nd.Tank.CapacityM3,
                    0.0, 0.0, rt.TankCumulativeOverflowM3[i], vol <= 1.0e-9, vol >= nd.Tank.CapacityM3 - 1.0e-9));
            }
            else if (nd.Kind == HydraulicNodeKind.Reservoir)
            {
                head = rt.ReservoirHeadM[i];
            }

            double pGauge = UnitConversions.HydraulicHeadToGaugePressurePa(head, nd.ElevationM, def.Fluid.DensityKgPerM3);
            nodes.Add(new HydraulicNodeResult(
                nd.NodeId, nd.Kind, head, nd.ElevationM, pGauge, UnitConversions.GaugeToAbsolutePressurePa(pGauge),
                nd.Kind == HydraulicNodeKind.Consumer ? rt.ConsumerRequestedDemandM3s[i] : 0.0,
                0.0,
                nd.Kind == HydraulicNodeKind.Consumer ? rt.ConsumerRequestedDemandM3s[i] : 0.0,
                0.0));
        }

        List<HydraulicLinkResult> links = def.Links
            .Select(l => new HydraulicLinkResult(l.LinkId, l.Kind, 0, 0, 0, 0, 0, 0, 0, false, false))
            .ToList();

        double cumDelta = currentStorage - rt.InitialTotalTankVolumeM3;
        double cumErr = rt.CumulativeInflowM3 - rt.CumulativeOutflowM3 - cumDelta - rt.CumulativeOverflowM3;
        MassEnergyAudit audit = new(
            0, 0, 0, 0, 0,
            rt.CumulativeInflowM3, rt.CumulativeOutflowM3, cumDelta, rt.CumulativeOverflowM3, cumErr,
            0, 0, 0, 0, 0, 0,
            rt.Status == NetworkOperationalStatus.PausedByUser);

        return new HydraulicStepResult(
            def.NetworkId, tick, Clock.ElapsedSeconds, tickDt, 0,
            Converged: rt.Status == NetworkOperationalStatus.PausedByUser,
            TotalGgaIterations: 0,
            SolveTimeMs: solveMs,
            Status: rt.Status,
            Audit: audit,
            Nodes: nodes,
            Links: links,
            Tanks: tanks,
            Instruments: [],
            Components: components ?? [],
            Alarms: alarms);
    }

    private static bool AreAllFinite(HydraulicInstantaneousSolution sol)
    {
        for (int i = 0; i < sol.NodeHeadsM.Length; i++)
        {
            if (!double.IsFinite(sol.NodeHeadsM[i]) || !double.IsFinite(sol.NodeDeliveredDemandM3s[i])) return false;
        }
        for (int e = 0; e < sol.LinkFlowsM3s.Length; e++)
        {
            if (!double.IsFinite(sol.LinkFlowsM3s[e]) || !double.IsFinite(sol.LinkElectricalPowerW[e])) return false;
        }
        return true;
    }

    public HydraulicEngineSnapshot CreateSnapshot()
    {
        List<HydraulicNetworkStateSnapshot> netSnaps = _networks.Values.Select(n => n.CreateSnapshot()).ToList();
        return new HydraulicEngineSnapshot(
            CurrentSchemaVersion,
            ScenarioId,
            RootSeed,
            _rng.State,
            Clock.Tick,
            Clock.TickDurationSeconds,
            Clock.ElapsedSeconds,
            TimeAccumulatorSeconds,
            SpeedMultiplier,
            IsPaused,
            _nextCommandSequence,
            netSnaps,
            _commandHistory.ToList(),
            _pendingCommands.ToList());
    }

    public void RestoreSnapshot(HydraulicEngineSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!string.Equals(snapshot.SchemaVersion, CurrentSchemaVersion, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Unsupported hydraulic snapshot schema '{snapshot.SchemaVersion}'. Expected '{CurrentSchemaVersion}'.");
        }

        RootSeed = snapshot.RootSeed;
        Clock = new SimulationClock(snapshot.Tick, snapshot.TickDurationSeconds);
        TimeAccumulatorSeconds = snapshot.TimeAccumulatorSeconds;
        SpeedMultiplier = snapshot.SpeedMultiplier;
        IsPaused = snapshot.IsPaused;
        _rng = new DeterministicRng(snapshot.RootSeed, snapshot.RngState);
        _nextCommandSequence = snapshot.NextCommandSequence;

        _commandHistory.Clear();
        _commandHistory.AddRange(snapshot.CommandHistory);
        _pendingCommands.Clear();
        _pendingCommands.AddRange(snapshot.PendingCommands);

        foreach (HydraulicNetworkStateSnapshot ns in snapshot.Networks)
        {
            if (!_networks.TryGetValue(ns.NetworkId, out HydraulicNetworkRuntime? rt))
            {
                throw new InvalidOperationException($"Snapshot references unknown hydraulic network '{ns.NetworkId}'.");
            }
            rt.RestoreSnapshot(ns);
        }
    }

    public string ComputeCanonicalDigest()
    {
        StringBuilder sb = new();
        sb.Append("schema=").Append(CurrentSchemaVersion).Append('\n');
        sb.Append("scenario=").Append(ScenarioId).Append('\n');
        sb.Append("seed=").Append(RootSeed.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("rng=").Append(_rng.State.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("tick=").Append(Clock.Tick.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("dt=").Append(Clock.TickDurationSeconds.ToString("R", CultureInfo.InvariantCulture)).Append('\n');

        foreach (HydraulicNetworkRuntime rt in _networks.Values)
        {
            sb.Append("net=").Append(rt.Definition.NetworkId).Append('|').Append((int)rt.Status).Append('\n');
            for (int i = 0; i < rt.TankVolumesM3.Length; i++)
            {
                if (rt.Definition.Nodes[i].Kind == HydraulicNodeKind.Tank)
                {
                    sb.Append("tk=").Append(rt.Definition.Nodes[i].NodeId).Append('|')
                        .Append(rt.TankVolumesM3[i].ToString("G15", CultureInfo.InvariantCulture)).Append('|')
                        .Append(rt.TankCumulativeOverflowM3[i].ToString("G15", CultureInfo.InvariantCulture)).Append('\n');
                }
            }
            sb.Append("cum=")
                .Append(rt.CumulativeInflowM3.ToString("G15", CultureInfo.InvariantCulture)).Append('|')
                .Append(rt.CumulativeOutflowM3.ToString("G15", CultureInfo.InvariantCulture)).Append('|')
                .Append(rt.CumulativeOverflowM3.ToString("G15", CultureInfo.InvariantCulture)).Append('|')
                .Append(rt.CumulativeElectricalEnergyJ.ToString("G15", CultureInfo.InvariantCulture)).Append('\n');
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
