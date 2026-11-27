using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Core.Automation;

// ==================== STATEFUL BLOCK MEMORY & CONTROLLER RUNTIME ====================

/// <summary>
/// Compact deterministic state slot for stateful Function Blocks (SR, RS, R_TRIG, F_TRIG, Delay,
/// TON, TOF, TP, CTU, CTD, Hysteresis, OnOffControl, and Discrete PID).
/// Persisted verbatim in AutomationEngineSnapshot for bit-identical post-load continuation!
/// </summary>
public struct BlockRuntimeState
{
    public bool BoolState { get; set; }
    public bool PrevClk { get; set; }
    public bool ActiveFlag { get; set; }
    public double ElapsedSeconds { get; set; }
    public long CounterValue { get; set; }
    public double IntegralTerm { get; set; }
    public double LastPv { get; set; }
    public bool Initialized { get; set; }
    public SignalValue DelayedValue { get; set; }
}

public sealed class VirtualControllerRuntime
{
    public string ControllerId { get; }
    public string DisplayName { get; set; }
    public VirtualPlcHardwareSpec Hardware { get; }
    public PlcRunState RunState { get; set; } = PlcRunState.Run;
    public ControlOperationMode OperationMode { get; set; } = ControlOperationMode.Auto;
    public OutputStopPolicy StopPolicy { get; set; } = OutputStopPolicy.SafeFallback;
    public double ScanHz { get; set; }
    public double ScanPeriodSeconds => 1.0 / Math.Clamp(ScanHz, 0.25, Hardware.MaxScanHz);
    public double ScanAccumulatorSeconds { get; set; }
    public long ExecutedScans { get; set; }
    public double LastScanDurationMs { get; set; }
    public string? LastFaultReason { get; set; }

    public FbdProgramDefinition ActiveProgram { get; private set; }
    public CompiledFbdPlan? CompiledPlan { get; private set; }
    public IReadOnlyList<ProgramCompileDiagnostic> LastCompileDiagnostics { get; private set; } = [];

    // Pre-allocated flat runtime buffers (zero per-scan heap allocations!)
    public SignalValue[] ValueSlots { get; private set; } = [];
    public SignalValue[] PreviousValueSlots { get; private set; } = [];
    public BlockRuntimeState[] StateSlots { get; private set; } = [];
    internal SignalValue[] InputImage = [];
    internal Dictionary<int, SignalValue> OutputImage { get; } = new();

    public VirtualControllerRuntime(
        string controllerId,
        string displayName,
        VirtualPlcHardwareSpec hardware,
        FbdProgramDefinition initialProgram)
    {
        ControllerId = controllerId;
        DisplayName = displayName;
        Hardware = hardware;
        ScanHz = hardware.DefaultScanHz;
        ActiveProgram = initialProgram;
    }

    /// <summary>
    /// Compiles a candidate program safely: preserves the previous running plan if compilation fails!
    /// </summary>
    public FbdCompileResult TryCompileAndPromote(FbdProgramDefinition candidate, SignalRegistry registry, bool resetMemory = true)
    {
        FbdCompileResult res = FbdProgramCompiler.Compile(candidate, registry, Hardware);
        LastCompileDiagnostics = res.Diagnostics;
        if (!res.Succeeded || res.Plan is null)
        {
            return res;
        }

        ActiveProgram = candidate.DeepClone();
        CompiledPlan = res.Plan;

        if (resetMemory || ValueSlots.Length != res.Plan.TotalValueSlots || StateSlots.Length != res.Plan.TotalStateSlots)
        {
            ValueSlots = new SignalValue[res.Plan.TotalValueSlots];
            PreviousValueSlots = new SignalValue[res.Plan.TotalValueSlots];
            StateSlots = new BlockRuntimeState[res.Plan.TotalStateSlots];
        }

        if (RunState == PlcRunState.Fault && LastFaultReason == "PROGRAM_INVALID")
        {
            LastFaultReason = null;
            RunState = PlcRunState.Stop;
        }

        return res;
    }

    public bool TryGetBlockOutput(string blockId, int outputOffset, out SignalValue value)
    {
        if (CompiledPlan is not null && CompiledPlan.StepIndexByBlockId.TryGetValue(blockId, out int stepIdx))
        {
            CompiledBlockStep step = CompiledPlan.Steps[stepIdx];
            if (outputOffset >= 0 && outputOffset < step.OutputCount)
            {
                value = ValueSlots[step.OutputStartSlot + outputOffset];
                return true;
            }
        }
        value = default;
        return false;
    }

    public bool TryGetBlockState(string blockId, out BlockRuntimeState state)
    {
        if (CompiledPlan is not null && CompiledPlan.StepIndexByBlockId.TryGetValue(blockId, out int stepIdx))
        {
            int sIdx = CompiledPlan.Steps[stepIdx].StateSlotIndex;
            if (sIdx >= 0 && sIdx < StateSlots.Length)
            {
                state = StateSlots[sIdx];
                return true;
            }
        }
        state = default;
        return false;
    }

    internal void RestoreInternalBuffers(SignalValue[] values, SignalValue[] prevValues, BlockRuntimeState[] states)
    {
        if (values.Length == ValueSlots.Length) Array.Copy(values, ValueSlots, values.Length);
        if (prevValues.Length == PreviousValueSlots.Length) Array.Copy(prevValues, PreviousValueSlots, prevValues.Length);
        if (states.Length == StateSlots.Length) Array.Copy(states, StateSlots, states.Length);
    }
}

// ==================== DETERMINISTIC ALARM SYSTEM (SECTION 17) ====================

public enum AlarmLifecycleState
{
    Normalized = 0,
    ActiveUnacked = 1,
    ActiveAcked = 2,
    ClearedUnacked = 3
}

public enum AlarmSeverity
{
    Info = 0,
    Warning = 1,
    Critical = 2
}

public sealed record AlarmRecord(
    string AlarmKey,
    string Code,
    AlarmSeverity Severity,
    string SourceId,
    string MessagePt,
    string MessageEn,
    AlarmLifecycleState State,
    double RaisedSimTimeSec,
    double? AckedSimTimeSec,
    double? ClearedSimTimeSec,
    int OccurrenceCount);

public sealed record AlarmHistoryEvent(
    double SimTimeSec,
    string AlarmKey,
    string Transition,
    AlarmSeverity Severity,
    string Message);

/// <summary>
/// Deterministic alarm state machine with deduplication, deadband/delay support,
/// explicit Active/Acknowledged/Cleared/Normalized lifecycle, and bounded ring history.
/// </summary>
public sealed class AutomationAlarmManager
{
    private readonly Dictionary<string, AlarmRecord> _alarms = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _pendingOnDelaySec = new(StringComparer.Ordinal);
    private readonly Queue<AlarmHistoryEvent> _history = new();
    public int MaxHistoryEntries { get; }

    public IReadOnlyDictionary<string, AlarmRecord> Alarms => _alarms;
    public IReadOnlyCollection<AlarmHistoryEvent> History => _history;

    public AutomationAlarmManager(int maxHistoryEntries = 250)
    {
        MaxHistoryEntries = Math.Max(20, maxHistoryEntries);
    }

    public void EvaluateCondition(
        string alarmKey,
        string code,
        AlarmSeverity severity,
        string sourceId,
        string messagePt,
        string messageEn,
        bool conditionActive,
        double simTimeSec,
        double dtSec,
        double onDelaySec = 0.0)
    {
        if (conditionActive)
        {
            if (onDelaySec > 1e-6)
            {
                _pendingOnDelaySec.TryGetValue(alarmKey, out double acc);
                acc += dtSec;
                _pendingOnDelaySec[alarmKey] = acc;
                if (acc + 1e-9 < onDelaySec) return;
            }

            if (!_alarms.TryGetValue(alarmKey, out AlarmRecord? existing))
            {
                AlarmRecord rec = new(alarmKey, code, severity, sourceId, messagePt, messageEn,
                    AlarmLifecycleState.ActiveUnacked, simTimeSec, null, null, 1);
                _alarms[alarmKey] = rec;
                PushHistory(simTimeSec, alarmKey, "RAISED", severity, messagePt);
            }
            else if (existing.State is AlarmLifecycleState.Normalized or AlarmLifecycleState.ClearedUnacked)
            {
                AlarmRecord rec = existing with
                {
                    Severity = severity,
                    MessagePt = messagePt,
                    MessageEn = messageEn,
                    State = AlarmLifecycleState.ActiveUnacked,
                    RaisedSimTimeSec = simTimeSec,
                    ClearedSimTimeSec = null,
                    OccurrenceCount = existing.OccurrenceCount + 1
                };
                _alarms[alarmKey] = rec;
                PushHistory(simTimeSec, alarmKey, "RE-RAISED", severity, messagePt);
            }
            // Deduplication: if already ActiveUnacked or ActiveAcked, do NOT flood history!
        }
        else
        {
            _pendingOnDelaySec[alarmKey] = 0.0;
            if (_alarms.TryGetValue(alarmKey, out AlarmRecord? existing)
                && existing.State is AlarmLifecycleState.ActiveUnacked or AlarmLifecycleState.ActiveAcked)
            {
                AlarmLifecycleState nextState = existing.State == AlarmLifecycleState.ActiveAcked
                    ? AlarmLifecycleState.Normalized
                    : AlarmLifecycleState.ClearedUnacked;
                _alarms[alarmKey] = existing with { State = nextState, ClearedSimTimeSec = simTimeSec };
                PushHistory(simTimeSec, alarmKey, nextState == AlarmLifecycleState.Normalized ? "NORMALIZED" : "CLEARED_UNACKED", existing.Severity, existing.MessagePt);
            }
        }
    }

    public bool Acknowledge(string alarmKey, double simTimeSec)
    {
        if (!_alarms.TryGetValue(alarmKey, out AlarmRecord? existing)) return false;
        if (existing.State == AlarmLifecycleState.ActiveUnacked)
        {
            _alarms[alarmKey] = existing with { State = AlarmLifecycleState.ActiveAcked, AckedSimTimeSec = simTimeSec };
            PushHistory(simTimeSec, alarmKey, "ACKED", existing.Severity, existing.MessagePt);
            return true;
        }
        if (existing.State == AlarmLifecycleState.ClearedUnacked)
        {
            _alarms[alarmKey] = existing with { State = AlarmLifecycleState.Normalized, AckedSimTimeSec = simTimeSec };
            PushHistory(simTimeSec, alarmKey, "ACKED_NORMALIZED", existing.Severity, existing.MessagePt);
            return true;
        }
        return false;
    }

    public int AcknowledgeAll(double simTimeSec)
    {
        int n = 0;
        foreach (string key in _alarms.Keys.ToList())
        {
            if (Acknowledge(key, simTimeSec)) n++;
        }
        return n;
    }

    public int ActiveCount => _alarms.Values.Count(a => a.State is AlarmLifecycleState.ActiveUnacked or AlarmLifecycleState.ActiveAcked);
    public int UnacknowledgedCount => _alarms.Values.Count(a => a.State is AlarmLifecycleState.ActiveUnacked or AlarmLifecycleState.ClearedUnacked);

    private void PushHistory(double t, string key, string trans, AlarmSeverity sev, string msg)
    {
        _history.Enqueue(new AlarmHistoryEvent(t, key, trans, sev, msg));
        while (_history.Count > MaxHistoryEntries) _history.Dequeue();
    }

    public List<AlarmRecord> CreateSnapshot() => _alarms.Values.OrderBy(a => a.AlarmKey, StringComparer.Ordinal).ToList();

    public void RestoreSnapshot(IEnumerable<AlarmRecord> records)
    {
        _alarms.Clear();
        _pendingOnDelaySec.Clear();
        foreach (AlarmRecord r in records) _alarms[r.AlarmKey] = r;
    }
}

// ==================== TREND RING BUFFER & SNAPSHOTS ====================

public sealed record TrendSamplePoint(double SimTimeSec, double Value);

public sealed record ControllerSnapshotDto(
    string ControllerId,
    PlcRunState RunState,
    ControlOperationMode OperationMode,
    OutputStopPolicy StopPolicy,
    double ScanHz,
    double ScanAccumulatorSeconds,
    long ExecutedScans,
    string? LastFaultReason,
    SignalValue[] ValueSlots,
    SignalValue[] PreviousValueSlots,
    BlockRuntimeState[] StateSlots);

public sealed record AutomationEngineSnapshot(
    string SchemaVersion,
    long TotalLogicalCycles,
    bool CommissioningModeActive,
    List<ControllerSnapshotDto> Controllers,
    Dictionary<string, ControlOperationMode> EquipmentModes,
    Dictionary<string, SignalValue> ManualOverrideOutputs,
    List<AlarmRecord> Alarms,
    HydraulicEngineSnapshot? HydraulicSnapshot);

// ==================== DETERMINISTIC AUTOMATION EXECUTION ENGINE ====================

/// <summary>
/// Deterministic PLC + ISC Co-Simulation Engine (M4 0.5.0).
/// Strictly FPS-independent and LOD-independent. Executes explicit 8-phase PLC scan cycle:
/// 1) Read physical process signals -> SignalRegistry
/// 2) Snapshot InputImage per controller
/// 3) Execute compiled flat FBD plan in deterministic topological order
/// 4) Update stateful memory (timers, counters, latches, edges, PID integrator)
/// 5) Form OutputImage (honoring RUN / STOP / FAULT stop policies)
/// 6) Arbitrate Manual vs Auto vs Fault outputs (zero silent double-writers!)
/// 7) Enqueue accepted commands into authoritative M2 HydraulicSimulationEngine & step physics
/// 8) Publish updated physical signals, trends, and deterministic alarms.
/// </summary>
public sealed class AutomationExecutionEngine
{
    public const string CurrentSchemaVersion = "0.5.0-m4-automation-snapshot";

    private readonly List<VirtualControllerRuntime> _controllers = [];
    private readonly Dictionary<string, VirtualControllerRuntime> _controllerById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ControlOperationMode> _equipmentModes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SignalValue> _manualCommandOverrides = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Queue<TrendSamplePoint>> _trends = new(StringComparer.Ordinal);
    private readonly List<string> _commissioningAuditLog = [];

    // Pre-indexed tag -> ISC binding arrays for zero-allocation sync!
    private readonly List<(int TagIndex, string NetworkId, int NodeOrLinkIdx, string EquipmentId, string PropertyKey, bool IsNode)> _iscReadBindings = [];
    private readonly List<(int TagIndex, string NetworkId, string EntityId, string EquipmentId, string PropertyKey)> _iscWriteBindings = [];

    public SignalRegistry Registry { get; } = new();
    public AutomationAlarmManager AlarmManager { get; } = new();
    public HydraulicSimulationEngine? Hydraulics { get; private set; }
    public ProjectCompilationResult? ProjectCompilation { get; private set; }
    public IReadOnlyList<VirtualControllerRuntime> Controllers => _controllers;
    public IReadOnlyDictionary<string, ControlOperationMode> EquipmentModes => _equipmentModes;
    public IReadOnlyList<string> CommissioningLog => _commissioningAuditLog;
    public bool CommissioningModeActive { get; private set; }
    public long TotalLogicalScansExecuted { get; private set; }
    public double LastAutomationStepMs { get; private set; }
    public double LastHydraulicStepMs { get; private set; }
    public IReadOnlyDictionary<string, HydraulicStepResult> LatestHydraulicResults { get; private set; } = new Dictionary<string, HydraulicStepResult>();
    public int MaxTrendSamplesPerTag { get; } = 90;

    public VirtualControllerRuntime? GetController(string controllerId) =>
        _controllerById.TryGetValue(controllerId, out VirtualControllerRuntime? ctrl) ? ctrl : null;

    public bool ForceSignalInCommissioning(string tagId, SignalValue value)
    {
        if (!CommissioningModeActive) return false;
        bool ok = Registry.SetCommissioningForce(tagId, value);
        if (ok) _commissioningAuditLog.Add($"[{CurrentSimTimeSec:F1}s] FORCE {tagId} = {value.FormatShort()}");
        return ok;
    }

    public bool ReleaseForcedSignal(string tagId)
    {
        bool ok = Registry.ClearCommissioningForce(tagId);
        if (ok) _commissioningAuditLog.Add($"[{CurrentSimTimeSec:F1}s] RELEASE {tagId}");
        return ok;
    }

    /// <summary>
    /// Populates the central SignalRegistry automatically from an editable IndustrialProject + compiled M2 ISC engine.
    /// </summary>
    public void BindToCompiledProject(IndustrialProject project, IndustrialCatalog catalog, ProjectCompilationResult compilation)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(compilation);

        Hydraulics = compilation.Engine;
        ProjectCompilation = compilation;
        _iscReadBindings.Clear();
        _iscWriteBindings.Clear();

        foreach (ProjectEquipment eq in project.Equipments.OrderBy(e => e.Id.Value, StringComparer.Ordinal))
        {
            if (!catalog.TryGetItem(eq.CatalogId, out CatalogItemDefinition cat)) continue;
            string eid = eq.Id.Value;

            compilation.BindingsByEquipmentId.TryGetValue(eid, out CompiledEquipmentBinding? bind);
            HydraulicNetworkRuntime? net = null;
            if (bind is not null && Hydraulics is not null) Hydraulics.TryGetNetwork(bind.NetworkId, out net);

            switch (cat.PhysicalRole)
            {
                case PhysicalEquipmentRole.Tank:
                    RegisterBoundReadTag($"{eid}.level_m", $"{eq.DisplayName} Nível (m)", SignalDataType.Real, SignalCategory.AnalogInput, "m", eid, "tank_level_m", bind, net, true);
                    RegisterBoundReadTag($"{eid}.fill_pct", $"{eq.DisplayName} Nível (%)", SignalDataType.Real, SignalCategory.AnalogInput, "%", eid, "tank_fill_pct", bind, net, true);
                    RegisterBoundReadTag($"{eid}.volume_m3", $"{eq.DisplayName} Volume (m³)", SignalDataType.Real, SignalCategory.AnalogInput, "m³", eid, "tank_volume_m3", bind, net, true);
                    break;

                case PhysicalEquipmentRole.Pump:
                    RegisterBoundReadTag($"{eid}.running", $"{eq.DisplayName} Operando", SignalDataType.Bool, SignalCategory.DigitalInput, "", eid, "pump_running", bind, net, false);
                    RegisterBoundReadTag($"{eid}.powered", $"{eq.DisplayName} Energizada", SignalDataType.Bool, SignalCategory.DigitalInput, "", eid, "pump_powered", bind, net, false);
                    RegisterBoundReadTag($"{eid}.fault", $"{eq.DisplayName} Falha", SignalDataType.Bool, SignalCategory.DigitalInput, "", eid, "pump_fault", bind, net, false);
                    RegisterBoundReadTag($"{eid}.flow_m3h", $"{eq.DisplayName} Vazão", SignalDataType.Real, SignalCategory.AnalogInput, "m³/h", eid, "link_flow_m3h", bind, net, false);
                    RegisterBoundReadTag($"{eid}.power_kw", $"{eq.DisplayName} Potência", SignalDataType.Real, SignalCategory.AnalogInput, "kW", eid, "pump_power_kw", bind, net, false);

                    RegisterBoundWriteTag($"{eid}.cmd_run", $"{eq.DisplayName} Cmd Ligar", SignalDataType.Bool, SignalCategory.DigitalOutput, "", eid, "pump_cmd_run",
                        SignalValue.FromBool(eq.Parameters.PumpInitialRunning ?? true), SignalValue.FromBool(false), bind);
                    RegisterBoundWriteTag($"{eid}.cmd_speed", $"{eq.DisplayName} Ref Velocidade", SignalDataType.Real, SignalCategory.AnalogOutput, "pu", eid, "pump_cmd_speed",
                        SignalValue.FromReal(eq.Parameters.PumpRelativeSpeed ?? 1.0), SignalValue.FromReal(0.0), bind);
                    break;

                case PhysicalEquipmentRole.Valve when cat.ValveDefaults?.Kind != ValveKind.Check:
                    RegisterBoundReadTag($"{eid}.opening", $"{eq.DisplayName} Abertura", SignalDataType.Real, SignalCategory.AnalogInput, "pu", eid, "valve_opening", bind, net, false);
                    RegisterBoundReadTag($"{eid}.flow_m3h", $"{eq.DisplayName} Vazão", SignalDataType.Real, SignalCategory.AnalogInput, "m³/h", eid, "link_flow_m3h", bind, net, false);
                    RegisterBoundWriteTag($"{eid}.cmd_open", $"{eq.DisplayName} Cmd Abertura", SignalDataType.Real, SignalCategory.AnalogOutput, "pu", eid, "valve_cmd_open",
                        SignalValue.FromReal(eq.Parameters.ValveOpening ?? cat.ValveDefaults!.InitialOpening), SignalValue.FromReal(0.0), bind);
                    break;

                case PhysicalEquipmentRole.Instrument:
                    if (cat.InstrumentDefaults?.Kind == InstrumentMeasurementKind.GaugePressurePa)
                        RegisterBoundReadTag($"{eid}.pressure_bar", $"{eq.DisplayName} Pressão", SignalDataType.Real, SignalCategory.AnalogInput, "bar", eid, "node_pressure_bar", bind, net, true);
                    else if (cat.InstrumentDefaults?.Kind == InstrumentMeasurementKind.FlowRateM3s)
                        RegisterBoundReadTag($"{eid}.flow_m3h", $"{eq.DisplayName} Vazão", SignalDataType.Real, SignalCategory.AnalogInput, "m³/h", eid, "link_flow_m3h", bind, net, false);
                    else if (cat.InstrumentDefaults?.Kind == InstrumentMeasurementKind.TankLevelM)
                        RegisterBoundReadTag($"{eid}.level_m", $"{eq.DisplayName} Nível", SignalDataType.Real, SignalCategory.AnalogInput, "m", eid, "tank_level_m", bind, net, true);
                    break;

                case PhysicalEquipmentRole.Consumer:
                    RegisterBoundReadTag($"{eid}.pressure_bar", $"{eq.DisplayName} Pressão", SignalDataType.Real, SignalCategory.AnalogInput, "bar", eid, "node_pressure_bar", bind, net, true);
                    RegisterBoundReadTag($"{eid}.delivered_m3h", $"{eq.DisplayName} Vazão Entregue", SignalDataType.Real, SignalCategory.AnalogInput, "m³/h", eid, "consumer_delivered_m3h", bind, net, true);
                    RegisterBoundReadTag($"{eid}.unmet_m3h", $"{eq.DisplayName} Déficit", SignalDataType.Real, SignalCategory.AnalogInput, "m³/h", eid, "consumer_unmet_m3h", bind, net, true);
                    RegisterBoundWriteTag($"{eid}.cmd_demand_m3h", $"{eq.DisplayName} Demanda", SignalDataType.Real, SignalCategory.AnalogOutput, "m³/h", eid, "consumer_cmd_demand_m3h",
                        SignalValue.FromReal(UnitConversions.FlowM3sToM3h(eq.Parameters.ConsumerDemandM3s ?? cat.ConsumerDefaults!.InitialRequestedDemandM3s)),
                        SignalValue.FromReal(0.0), bind);
                    break;
            }
        }

        // Prime initial sensor readings from tick 0 so the very first PLC scan sees valid tank levels & equipment states!
        ReadPhysicalSignalsFromHydraulics();
    }

    public VirtualControllerRuntime AddController(VirtualControllerRuntime controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (_controllerById.ContainsKey(controller.ControllerId))
            throw new InvalidOperationException($"Controller '{controller.ControllerId}' already registered.");
        _controllers.Add(controller);
        _controllerById[controller.ControllerId] = controller;
        _controllers.Sort((a, b) => string.Compare(a.ControllerId, b.ControllerId, StringComparison.Ordinal));
        return controller;
    }

    public bool TryGetController(string controllerId, out VirtualControllerRuntime ctrl) =>
        _controllerById.TryGetValue(controllerId, out ctrl!);

    public void SetEquipmentMode(string equipmentId, ControlOperationMode mode)
    {
        _equipmentModes[equipmentId] = mode;
        if (CommissioningModeActive)
        {
            _commissioningAuditLog.Add($"[t={CurrentSimTimeSec:F1}s] Mode({equipmentId})={mode}");
        }
    }

    public ControlOperationMode GetEquipmentMode(string equipmentId) =>
        _equipmentModes.TryGetValue(equipmentId, out ControlOperationMode m) ? m : ControlOperationMode.Auto;

    public void SetManualCommand(string outputTagId, SignalValue value)
    {
        _manualCommandOverrides[outputTagId] = value;
        if (CommissioningModeActive)
        {
            _commissioningAuditLog.Add($"[t={CurrentSimTimeSec:F1}s] ManualCmd({outputTagId})={value.FormatShort()}");
        }
    }

    public void SetCommissioningMode(bool active)
    {
        if (CommissioningModeActive && !active)
        {
            // Section 18: exiting commissioning mode ALWAYS clears forced test signals automatically!
            Registry.ClearAllCommissioningForces();
            _commissioningAuditLog.Add($"[t={CurrentSimTimeSec:F1}s] Commissioning EXIT -> all forced signals cleared.");
        }
        else if (!CommissioningModeActive && active)
        {
            _commissioningAuditLog.Add($"[t={CurrentSimTimeSec:F1}s] Commissioning ENTER.");
        }
        CommissioningModeActive = active;
    }

    public bool ForceCommissioningSignal(string tagId, SignalValue forced)
    {
        if (!CommissioningModeActive) return false;
        bool ok = Registry.SetCommissioningForce(tagId, forced);
        if (ok) _commissioningAuditLog.Add($"[t={CurrentSimTimeSec:F1}s] Force({tagId})={forced.FormatShort()}");
        return ok;
    }

    public double CurrentSimTimeSec => Hydraulics?.Clock.ElapsedSeconds ?? _standaloneElapsedSec;
    private double _standaloneElapsedSec;

    public IReadOnlyList<TrendSamplePoint> GetTrend(string tagId) =>
        _trends.TryGetValue(tagId, out Queue<TrendSamplePoint>? q) ? q.ToList() : Array.Empty<TrendSamplePoint>();

    /// <summary>
    /// Executes one deterministic co-simulation step of duration dtSeconds (matching Hydraulics tickDtSeconds when coupled).
    /// Supports controllers running at independent frequencies via exact deterministic sub-step accumulators!
    /// </summary>
    public void StepCoSimulationTick(double? overrideDtSeconds = null)
    {
        double dt = overrideDtSeconds ?? Hydraulics?.Clock.TickDurationSeconds ?? 0.5;
        Stopwatch swAuto = Stopwatch.StartNew();

        // Phase 1: Read latest physical signals from ISC into SignalRegistry
        ReadPhysicalSignalsFromHydraulics();

        // Phase 2..5: Execute every controller deterministically (sorted by ControllerId) according to its own scan rate!
        for (int cIdx = 0; cIdx < _controllers.Count; cIdx++)
        {
            VirtualControllerRuntime ctrl = _controllers[cIdx];
            double period = ctrl.ScanPeriodSeconds;
            ctrl.ScanAccumulatorSeconds += dt;

            int scansDue = (int)Math.Floor((ctrl.ScanAccumulatorSeconds + 1e-12) / period);
            if (scansDue <= 0)
            {
                // Even if scan not due yet, enforce STOP/FAULT output policy
                if (ctrl.RunState != PlcRunState.Run) ApplyStoppedControllerOutputs(ctrl);
                continue;
            }

            // Cap backlog cleanly to prevent runaway spikes if a huge dt is ever passed
            scansDue = Math.Min(scansDue, 20);
            ctrl.ScanAccumulatorSeconds = Math.Max(0.0, ctrl.ScanAccumulatorSeconds - scansDue * period);

            for (int s = 0; s < scansDue; s++)
            {
                ExecuteSingleControllerScan(ctrl, period);
            }
        }

        // Phase 6: Arbitrate Manual vs Auto vs Faults and enqueue accepted commands into M2 ISC
        ArbitrateAndApplyActuatorOutputs();
        swAuto.Stop();
        LastAutomationStepMs = swAuto.Elapsed.TotalMilliseconds;

        // Phase 7: Advance M2 HydraulicSimulationEngine (if coupled)
        if (Hydraulics is not null)
        {
            Stopwatch swHyd = Stopwatch.StartNew();
            LatestHydraulicResults = Hydraulics.StepOneTick();
            swHyd.Stop();
            LastHydraulicStepMs = swHyd.Elapsed.TotalMilliseconds;
        }
        else
        {
            _standaloneElapsedSec += dt;
            LastHydraulicStepMs = 0.0;
        }

        // Phase 8: Publish post-tick physical signals, bounded trends, and deterministic alarms
        ReadPhysicalSignalsFromHydraulics();
        RecordBoundedTrends();
        EvaluateDeterministicAlarms(dt);
    }

    /// <summary>
    /// Standalone logical-only scan step (used for headless automation-only benchmarks & unit tests).
    /// </summary>
    public void StepLogicalOnly(double dtSeconds)
    {
        Stopwatch sw = Stopwatch.StartNew();
        for (int cIdx = 0; cIdx < _controllers.Count; cIdx++)
        {
            VirtualControllerRuntime ctrl = _controllers[cIdx];
            double period = ctrl.ScanPeriodSeconds;
            ctrl.ScanAccumulatorSeconds += dtSeconds;
            int scansDue = (int)Math.Floor((ctrl.ScanAccumulatorSeconds + 1e-12) / period);
            if (scansDue <= 0) continue;
            scansDue = Math.Min(scansDue, 20);
            ctrl.ScanAccumulatorSeconds = Math.Max(0.0, ctrl.ScanAccumulatorSeconds - scansDue * period);
            for (int s = 0; s < scansDue; s++) ExecuteSingleControllerScan(ctrl, period);
        }
        _standaloneElapsedSec += dtSeconds;
        sw.Stop();
        LastAutomationStepMs = sw.Elapsed.TotalMilliseconds;
    }

    private void ExecuteSingleControllerScan(VirtualControllerRuntime ctrl, double scanDt)
    {
        Stopwatch sw = Stopwatch.StartNew();

        if (ctrl.RunState != PlcRunState.Run)
        {
            ApplyStoppedControllerOutputs(ctrl);
            sw.Stop();
            ctrl.LastScanDurationMs = sw.Elapsed.TotalMilliseconds;
            return;
        }

        CompiledFbdPlan? plan = ctrl.CompiledPlan;
        if (plan is null)
        {
            ctrl.RunState = PlcRunState.Fault;
            ctrl.LastFaultReason = "PROGRAM_INVALID";
            ApplyStoppedControllerOutputs(ctrl);
            sw.Stop();
            ctrl.LastScanDurationMs = sw.Elapsed.TotalMilliseconds;
            return;
        }

        // Snapshot Input Image (PIIT): ensures consistent input readings throughout the entire scan!
        if (ctrl.InputImage.Length < Registry.Count)
        {
            ctrl.InputImage = new SignalValue[Math.Max(Registry.Count, 64)];
        }
        for (int r = 0; r < plan.ReadTagIndices.Count; r++)
        {
            int tIdx = plan.ReadTagIndices[r];
            ctrl.InputImage[tIdx] = Registry.ReadByIndex(tIdx);
        }

        // Save previous scan outputs for legitimate stateful feedback wires!
        if (ctrl.ValueSlots.Length > 0)
        {
            Array.Copy(ctrl.ValueSlots, ctrl.PreviousValueSlots, ctrl.ValueSlots.Length);
        }
        ctrl.OutputImage.Clear();

        // Execute flat compiled steps in deterministic topological order (zero graph traversal!)
        CompiledBlockStep[] steps = plan.Steps;
        SignalValue[] vals = ctrl.ValueSlots;
        SignalValue[] prevVals = ctrl.PreviousValueSlots;
        BlockRuntimeState[] states = ctrl.StateSlots;

        for (int i = 0; i < steps.Length; i++)
        {
            CompiledBlockStep st = steps[i];
            ExecuteStep(ctrl, st, scanDt, vals, prevVals, states);
        }

        // Commit internal variables written by controller directly to SignalRegistry;
        // external hardware output tags stay in OutputImage for deterministic Phase 6 arbitration!
        foreach (KeyValuePair<int, SignalValue> kv in ctrl.OutputImage)
        {
            SignalCategory cat = Registry.Definitions[kv.Key].Category;
            if (cat is SignalCategory.InternalVariable or SignalCategory.Setpoint)
            {
                Registry.WriteLogicalByIndex(kv.Key, kv.Value);
            }
        }

        ctrl.ExecutedScans++;
        TotalLogicalScansExecuted++;
        sw.Stop();
        ctrl.LastScanDurationMs = sw.Elapsed.TotalMilliseconds;
    }

    private void ApplyStoppedControllerOutputs(VirtualControllerRuntime ctrl)
    {
        if (ctrl.StopPolicy == OutputStopPolicy.HoldLast || ctrl.CompiledPlan is null) return;
        ctrl.OutputImage.Clear();
        foreach (int tagIdx in ctrl.CompiledPlan.WrittenTagIndices)
        {
            SignalTagDefinition def = Registry.Definitions[tagIdx];
            if (def.Category is SignalCategory.DigitalOutput or SignalCategory.AnalogOutput)
            {
                ctrl.OutputImage[tagIdx] = def.SafeFallbackValue;
            }
        }
    }

    private SignalValue ReadBoundInput(CompiledBlockStep st, int pin, SignalValue[] vals, SignalValue[] prevVals, SignalValue fallback)
    {
        if (pin >= st.InputBindings.Length) return fallback;
        CompiledInputBinding b = st.InputBindings[pin];
        if (b.SourceValueSlot < 0) return fallback;
        return b.ReadsPreviousScanState ? prevVals[b.SourceValueSlot] : vals[b.SourceValueSlot];
    }

    private void ExecuteStep(
        VirtualControllerRuntime ctrl,
        CompiledBlockStep st,
        double dt,
        SignalValue[] vals,
        SignalValue[] prevVals,
        BlockRuntimeState[] states)
    {
        int o = st.OutputStartSlot;
        FbdBlockParameters p = st.Parameters;

        switch (st.Kind)
        {
            case FbdBlockKind.ConstBool:
                vals[o] = SignalValue.FromBool(p.BoolConst);
                break;
            case FbdBlockKind.ConstInt:
                vals[o] = SignalValue.FromInt(p.IntConst);
                break;
            case FbdBlockKind.ConstReal:
                vals[o] = SignalValue.FromReal(p.RealConst);
                break;
            case FbdBlockKind.TagRead:
            {
                SignalValue v = st.TagRegistryIndex >= 0 ? ctrl.InputImage[st.TagRegistryIndex] : SignalValue.FromReal(0.0, SignalQuality.BadDisconnected);
                vals[o] = v;
                vals[o + 1] = SignalValue.FromBool(v.IsGoodOrForced);
                break;
            }
            case FbdBlockKind.TagWrite:
            {
                if (st.TagRegistryIndex >= 0)
                {
                    SignalValue v = ReadBoundInput(st, 0, vals, prevVals, Registry.Definitions[st.TagRegistryIndex].SafeFallbackValue);
                    ctrl.OutputImage[st.TagRegistryIndex] = v;
                }
                break;
            }
            case FbdBlockKind.And:
            {
                SignalValue a = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false));
                SignalValue b = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromBool(false));
                vals[o] = SignalValue.FromBool(a.BoolValue && b.BoolValue, CombineQuality(a.Quality, b.Quality));
                break;
            }
            case FbdBlockKind.Or:
            {
                SignalValue a = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false));
                SignalValue b = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromBool(false));
                vals[o] = SignalValue.FromBool(a.BoolValue || b.BoolValue, CombineQuality(a.Quality, b.Quality));
                break;
            }
            case FbdBlockKind.Not:
            {
                SignalValue a = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false));
                vals[o] = SignalValue.FromBool(!a.BoolValue, a.Quality);
                break;
            }
            case FbdBlockKind.Xor:
            {
                SignalValue a = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false));
                SignalValue b = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromBool(false));
                vals[o] = SignalValue.FromBool(a.BoolValue ^ b.BoolValue, CombineQuality(a.Quality, b.Quality));
                break;
            }
            case FbdBlockKind.Gt:
            case FbdBlockKind.Ge:
            case FbdBlockKind.Lt:
            case FbdBlockKind.Le:
            case FbdBlockKind.Eq:
            case FbdBlockKind.Ne:
            {
                SignalValue a = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromReal(0.0));
                SignalValue b = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromReal(0.0));
                SignalQuality q = CombineQuality(a.Quality, b.Quality);
                bool res = st.Kind switch
                {
                    FbdBlockKind.Gt => a.RealValue > b.RealValue,
                    FbdBlockKind.Ge => a.RealValue >= b.RealValue - 1e-12,
                    FbdBlockKind.Lt => a.RealValue < b.RealValue,
                    FbdBlockKind.Le => a.RealValue <= b.RealValue + 1e-12,
                    FbdBlockKind.Eq => a.DataType == SignalDataType.Bool && b.DataType == SignalDataType.Bool
                        ? a.BoolValue == b.BoolValue
                        : Math.Abs(a.RealValue - b.RealValue) <= 1e-9,
                    _ => a.DataType == SignalDataType.Bool && b.DataType == SignalDataType.Bool
                        ? a.BoolValue != b.BoolValue
                        : Math.Abs(a.RealValue - b.RealValue) > 1e-9
                };
                vals[o] = SignalValue.FromBool(res, q);
                break;
            }
            case FbdBlockKind.Add:
            case FbdBlockKind.Sub:
            case FbdBlockKind.Mul:
            case FbdBlockKind.Min:
            case FbdBlockKind.Max:
            {
                SignalValue a = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromReal(0.0));
                SignalValue b = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromReal(0.0));
                double r = st.Kind switch
                {
                    FbdBlockKind.Add => a.RealValue + b.RealValue,
                    FbdBlockKind.Sub => a.RealValue - b.RealValue,
                    FbdBlockKind.Mul => a.RealValue * b.RealValue,
                    FbdBlockKind.Min => Math.Min(a.RealValue, b.RealValue),
                    _ => Math.Max(a.RealValue, b.RealValue)
                };
                vals[o] = SignalValue.FromReal(r, CombineQuality(a.Quality, b.Quality));
                break;
            }
            case FbdBlockKind.Div:
            {
                SignalValue a = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromReal(0.0));
                SignalValue b = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromReal(1.0));
                if (Math.Abs(b.RealValue) < 1e-12)
                {
                    // Explicit deterministic divide-by-zero protection: safe output + BadOverflow + ERR=true!
                    vals[o] = SignalValue.FromReal(p.SafeOutputReal, SignalQuality.BadOverflow);
                    vals[o + 1] = SignalValue.FromBool(true);
                }
                else
                {
                    vals[o] = SignalValue.FromReal(a.RealValue / b.RealValue, CombineQuality(a.Quality, b.Quality));
                    vals[o + 1] = SignalValue.FromBool(false);
                }
                break;
            }
            case FbdBlockKind.Abs:
            {
                SignalValue a = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromReal(0.0));
                vals[o] = SignalValue.FromReal(Math.Abs(a.RealValue), a.Quality);
                break;
            }
            case FbdBlockKind.Limit:
            {
                SignalValue a = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromReal(0.0));
                vals[o] = SignalValue.FromReal(Math.Clamp(a.RealValue, p.OutMin, p.OutMax), a.Quality);
                break;
            }
            case FbdBlockKind.Sr:
            {
                ref BlockRuntimeState s = ref states[st.StateSlotIndex];
                bool s1 = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                bool r = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                s.BoolState = s1 || (!r && s.BoolState); // Set-dominant
                vals[o] = SignalValue.FromBool(s.BoolState);
                break;
            }
            case FbdBlockKind.Rs:
            {
                ref BlockRuntimeState s = ref states[st.StateSlotIndex];
                bool set = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                bool r1 = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                s.BoolState = !r1 && (set || s.BoolState); // Reset-dominant
                vals[o] = SignalValue.FromBool(s.BoolState);
                break;
            }
            case FbdBlockKind.RTrig:
            {
                ref BlockRuntimeState s = ref states[st.StateSlotIndex];
                bool clk = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                bool q = clk && !s.PrevClk;
                s.PrevClk = clk;
                vals[o] = SignalValue.FromBool(q);
                break;
            }
            case FbdBlockKind.FTrig:
            {
                ref BlockRuntimeState s = ref states[st.StateSlotIndex];
                bool clk = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                bool q = !clk && s.PrevClk && s.Initialized;
                s.PrevClk = clk;
                s.Initialized = true;
                vals[o] = SignalValue.FromBool(q);
                break;
            }
            case FbdBlockKind.DelayMemory:
            {
                ref BlockRuntimeState s = ref states[st.StateSlotIndex];
                SignalValue curIn = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromReal(p.SafeOutputReal));
                if (!s.Initialized)
                {
                    s.DelayedValue = curIn.DataType == SignalDataType.Bool
                        ? SignalValue.FromBool(p.SafeOutputBool)
                        : SignalValue.FromReal(p.SafeOutputReal);
                    s.Initialized = true;
                }
                vals[o] = s.DelayedValue;
                s.DelayedValue = curIn;
                break;
            }
            case FbdBlockKind.Ton:
            {
                ref BlockRuntimeState s = ref states[st.StateSlotIndex];
                bool inp = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                if (inp)
                {
                    s.ElapsedSeconds = Math.Min(p.PresetTimeSec, s.ElapsedSeconds + dt);
                    s.BoolState = s.ElapsedSeconds + 1e-9 >= p.PresetTimeSec;
                }
                else
                {
                    s.ElapsedSeconds = 0.0;
                    s.BoolState = false;
                }
                vals[o] = SignalValue.FromBool(s.BoolState);
                vals[o + 1] = SignalValue.FromReal(s.ElapsedSeconds);
                break;
            }
            case FbdBlockKind.Tof:
            {
                ref BlockRuntimeState s = ref states[st.StateSlotIndex];
                bool inp = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                if (inp)
                {
                    s.ElapsedSeconds = 0.0;
                    s.BoolState = true;
                    s.ActiveFlag = true;
                }
                else if (s.ActiveFlag)
                {
                    s.ElapsedSeconds = Math.Min(p.PresetTimeSec, s.ElapsedSeconds + dt);
                    s.BoolState = s.ElapsedSeconds + 1e-9 < p.PresetTimeSec;
                    if (!s.BoolState) s.ActiveFlag = false;
                }
                else
                {
                    s.BoolState = false;
                }
                vals[o] = SignalValue.FromBool(s.BoolState);
                vals[o + 1] = SignalValue.FromReal(s.ElapsedSeconds);
                break;
            }
            case FbdBlockKind.Tp:
            {
                ref BlockRuntimeState s = ref states[st.StateSlotIndex];
                bool inp = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                if (!s.ActiveFlag && inp && !s.PrevClk)
                {
                    s.ActiveFlag = true;
                    s.ElapsedSeconds = 0.0;
                }
                s.PrevClk = inp;

                if (s.ActiveFlag)
                {
                    s.ElapsedSeconds += dt;
                    if (s.ElapsedSeconds + 1e-9 >= p.PresetTimeSec)
                    {
                        s.ElapsedSeconds = p.PresetTimeSec;
                        s.ActiveFlag = false;
                        s.BoolState = false;
                    }
                    else
                    {
                        s.BoolState = true;
                    }
                }
                else
                {
                    if (!inp) s.ElapsedSeconds = 0.0;
                    s.BoolState = false;
                }
                vals[o] = SignalValue.FromBool(s.BoolState);
                vals[o + 1] = SignalValue.FromReal(s.ElapsedSeconds);
                break;
            }
            case FbdBlockKind.Ctu:
            {
                ref BlockRuntimeState s = ref states[st.StateSlotIndex];
                bool cu = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                bool reset = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                if (reset) s.CounterValue = 0;
                else if (cu && !s.PrevClk && s.CounterValue < long.MaxValue - 1) s.CounterValue++;
                s.PrevClk = cu;
                vals[o] = SignalValue.FromBool(s.CounterValue >= p.PresetCount);
                vals[o + 1] = SignalValue.FromInt(s.CounterValue);
                break;
            }
            case FbdBlockKind.Ctd:
            {
                ref BlockRuntimeState s = ref states[st.StateSlotIndex];
                if (!s.Initialized) { s.CounterValue = p.PresetCount; s.Initialized = true; }
                bool cd = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                bool load = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                if (load) s.CounterValue = p.PresetCount;
                else if (cd && !s.PrevClk && s.CounterValue > 0) s.CounterValue--;
                s.PrevClk = cd;
                vals[o] = SignalValue.FromBool(s.CounterValue <= 0);
                vals[o + 1] = SignalValue.FromInt(s.CounterValue);
                break;
            }
            case FbdBlockKind.Scale:
            {
                SignalValue inp = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromReal(p.InMin));
                double norm = (inp.RealValue - p.InMin) / (p.InMax - p.InMin);
                double mapped = p.OutMin + Math.Clamp(norm, 0.0, 1.0) * (p.OutMax - p.OutMin);
                vals[o] = SignalValue.FromReal(mapped, inp.Quality);
                break;
            }
            case FbdBlockKind.SelectMux:
            {
                bool g = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                SignalValue in0 = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromReal(0.0));
                SignalValue in1 = ReadBoundInput(st, 2, vals, prevVals, SignalValue.FromReal(0.0));
                vals[o] = g ? in1 : in0;
                break;
            }
            case FbdBlockKind.Hysteresis:
            case FbdBlockKind.OnOffControl:
            {
                ref BlockRuntimeState s = ref states[st.StateSlotIndex];
                SignalValue pv = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromReal(0.0));
                bool en = st.Kind == FbdBlockKind.OnOffControl
                    ? ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromBool(true)).BoolValue
                    : true;

                if (!en || !pv.IsGoodOrForced)
                {
                    s.BoolState = p.SafeOutputBool;
                }
                else if (!p.ReverseActing)
                {
                    // Direct acting (e.g., drain pump / high-level alarm): ON >= High, OFF <= Low
                    if (pv.RealValue >= p.HighThreshold) s.BoolState = true;
                    else if (pv.RealValue <= p.LowThreshold) s.BoolState = false;
                }
                else
                {
                    // Reverse acting (e.g., fill pump): ON <= Low, OFF >= High
                    if (pv.RealValue <= p.LowThreshold) s.BoolState = true;
                    else if (pv.RealValue >= p.HighThreshold) s.BoolState = false;
                }
                vals[o] = SignalValue.FromBool(s.BoolState, pv.Quality);
                break;
            }
            case FbdBlockKind.PumpDrive:
            {
                bool runReq = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                bool perm = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromBool(true)).BoolValue;
                double spd = Math.Clamp(ReadBoundInput(st, 2, vals, prevVals, SignalValue.FromReal(1.0)).RealValue, 0.25, 1.20);
                bool finalRun = runReq && perm;
                vals[o] = SignalValue.FromBool(finalRun);
                vals[o + 1] = SignalValue.FromReal(finalRun ? spd : 0.0);
                if (st.TagRegistryIndex >= 0) ctrl.OutputImage[st.TagRegistryIndex] = vals[o];
                if (st.SecondaryTagRegistryIndex >= 0) ctrl.OutputImage[st.SecondaryTagRegistryIndex] = SignalValue.FromReal(spd);
                break;
            }
            case FbdBlockKind.ValveDrive:
            {
                double openReq = Math.Clamp(ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromReal(0.0)).RealValue, 0.0, 1.0);
                bool perm = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromBool(true)).BoolValue;
                double finalOpen = perm ? openReq : Math.Clamp(p.SafeOutputReal, 0.0, 1.0);
                vals[o] = SignalValue.FromReal(finalOpen);
                if (st.TagRegistryIndex >= 0) ctrl.OutputImage[st.TagRegistryIndex] = vals[o];
                break;
            }
            case FbdBlockKind.PidDiscrete:
            {
                // Discrete positional PID: derivative-on-PV (no setpoint kick), clamping anti-windup, bumpless Manual<->Auto!
                ref BlockRuntimeState s = ref states[st.StateSlotIndex];
                SignalValue spVal = ReadBoundInput(st, 0, vals, prevVals, SignalValue.FromReal(0.0));
                SignalValue pvVal = ReadBoundInput(st, 1, vals, prevVals, SignalValue.FromReal(0.0));
                bool manual = ReadBoundInput(st, 2, vals, prevVals, SignalValue.FromBool(false)).BoolValue;
                double manVal = Math.Clamp(ReadBoundInput(st, 3, vals, prevVals, SignalValue.FromReal(p.SafeOutputReal)).RealValue, p.OutMin, p.OutMax);

                if (!pvVal.IsGoodOrForced || !spVal.IsGoodOrForced)
                {
                    vals[o] = SignalValue.FromReal(Math.Clamp(p.SafeOutputReal, p.OutMin, p.OutMax), SignalQuality.BadSensorFault);
                    vals[o + 1] = SignalValue.FromReal(0.0, SignalQuality.BadSensorFault);
                    vals[o + 2] = SignalValue.FromBool(true);
                    break;
                }

                double error = p.ReverseActing ? (pvVal.RealValue - spVal.RealValue) : (spVal.RealValue - pvVal.RealValue);
                if (!s.Initialized)
                {
                    s.LastPv = pvVal.RealValue;
                    s.Initialized = true;
                }

                double pTerm = p.Kp * error;
                double dTerm = dt > 1e-9
                    ? (p.ReverseActing ? p.Kd * (pvVal.RealValue - s.LastPv) / dt : -p.Kd * (pvVal.RealValue - s.LastPv) / dt)
                    : 0.0;

                double mv;
                bool saturated = false;
                if (manual)
                {
                    mv = manVal;
                    // Bumpless tracking: align integrator to manual output so Auto transition has zero bump!
                    s.IntegralTerm = mv - pTerm - dTerm;
                }
                else
                {
                    double rawPre = pTerm + s.IntegralTerm + dTerm;
                    bool pushingHigh = rawPre >= p.OutMax && error > 0.0;
                    bool pushingLow = rawPre <= p.OutMin && error < 0.0;
                    if (!pushingHigh && !pushingLow)
                    {
                        s.IntegralTerm += p.Ki * error * dt;
                    }

                    double raw = pTerm + s.IntegralTerm + dTerm;
                    if (raw > p.OutMax) { mv = p.OutMax; saturated = true; }
                    else if (raw < p.OutMin) { mv = p.OutMin; saturated = true; }
                    else mv = raw;
                }

                s.LastPv = pvVal.RealValue;
                vals[o] = SignalValue.FromReal(mv);
                vals[o + 1] = SignalValue.FromReal(error);
                vals[o + 2] = SignalValue.FromBool(saturated);
                break;
            }
        }
    }

    private void ArbitrateAndApplyActuatorOutputs()
    {
        if (Hydraulics is null) return;

        // Collect all controller output requests per tag index (deterministic conflict check across multiple PLCs!)
        Dictionary<int, (string ControllerId, SignalValue Value, ControlOperationMode CtrlMode)> plcRequests = new();
        HashSet<int> multiPlcConflictTags = [];

        foreach (VirtualControllerRuntime ctrl in _controllers)
        {
            foreach (KeyValuePair<int, SignalValue> kv in ctrl.OutputImage)
            {
                if (plcRequests.ContainsKey(kv.Key))
                {
                    multiPlcConflictTags.Add(kv.Key);
                }
                else
                {
                    plcRequests[kv.Key] = (ctrl.ControllerId, kv.Value, ctrl.OperationMode);
                }
            }
        }

        for (int i = 0; i < _iscWriteBindings.Count; i++)
        {
            var wb = _iscWriteBindings[i];
            SignalTagDefinition def = Registry.Definitions[wb.TagIndex];
            ControlOperationMode equipMode = GetEquipmentMode(wb.EquipmentId);

            bool hasManual = _manualCommandOverrides.TryGetValue(def.TagId, out SignalValue manualVal);
            bool hasPlc = plcRequests.TryGetValue(wb.TagIndex, out var plcReq);
            bool multiConflict = multiPlcConflictTags.Contains(wb.TagIndex);

            // Explicit deterministic arbitration policy (Section 12):
            // 1) Equipment Manual Mode -> Manual operator override wins; PLC command is logged as rejected.
            // 2) Multi-PLC conflict on same output -> Reject & apply SafeFallback (never silent race!).
            // 3) Controller Manual Mode -> Ignore PLC auto output, honor manual override if present.
            // 4) Auto Mode -> Accept PLC output (with BadQuality fallback guard).
            SignalValue? toApply = null;
            string actor = "NONE";
            SignalValue requested = def.DefaultValue;
            bool rejected = false;
            string? rejectReason = null;

            if (equipMode == ControlOperationMode.Manual)
            {
                if (hasManual)
                {
                    toApply = manualVal;
                    actor = "MANUAL_OPERATOR";
                    requested = manualVal;
                }
                else if (hasPlc)
                {
                    requested = plcReq.Value;
                    actor = plcReq.ControllerId;
                    rejected = true;
                    rejectReason = "EQUIPMENT_IN_MANUAL_MODE";
                }
            }
            else if (multiConflict)
            {
                requested = plcReq.Value;
                actor = "MULTI_PLC_CONFLICT";
                toApply = def.SafeFallbackValue;
                rejected = true;
                rejectReason = "CONCURRENT_MULTI_PLC_WRITERS";
            }
            else if (hasPlc)
            {
                requested = plcReq.Value;
                actor = plcReq.ControllerId;
                if (plcReq.CtrlMode == ControlOperationMode.Manual)
                {
                    rejected = true;
                    rejectReason = "CONTROLLER_IN_MANUAL_MODE";
                    if (hasManual)
                    {
                        toApply = manualVal;
                        actor = "MANUAL_OPERATOR";
                    }
                }
                else if (!plcReq.Value.IsGoodOrForced)
                {
                    toApply = def.SafeFallbackValue;
                    rejected = true;
                    rejectReason = $"BAD_OUTPUT_QUALITY_{plcReq.Value.Quality}";
                }
                else
                {
                    toApply = plcReq.Value;
                }
            }
            else if (hasManual)
            {
                toApply = manualVal;
                actor = "MANUAL_OPERATOR";
                requested = manualVal;
            }

            if (toApply.HasValue || rejected)
            {
                SignalValue accepted = toApply ?? Registry.ReadByIndex(wb.TagIndex);
                Registry.WriteLogicalByIndex(wb.TagIndex, accepted);
                Registry.RecordArbitration(new ActuatorArbitrationRecord(
                    def.TagId, wb.EquipmentId, wb.PropertyKey, equipMode, actor, requested, accepted, rejected, rejectReason));

                if (toApply.HasValue)
                {
                    ApplyOutputToHydraulics(wb.NetworkId, wb.EntityId, wb.PropertyKey, toApply.Value);
                }
            }
        }
    }

    private void ApplyOutputToHydraulics(string netId, string entityId, string propKey, SignalValue val)
    {
        if (Hydraulics is null) return;
        switch (propKey)
        {
            case "pump_cmd_run":
                Hydraulics.EnqueueCommand(netId, entityId, HydraulicCommandKind.SetPumpRunning, boolValue: val.BoolValue, reason: "M4_AUTO");
                break;
            case "pump_cmd_speed":
                Hydraulics.EnqueueCommand(netId, entityId, HydraulicCommandKind.SetPumpSpeed, numericValue: Math.Clamp(val.RealValue, 0.25, 1.20), reason: "M4_AUTO");
                break;
            case "valve_cmd_open":
                Hydraulics.EnqueueCommand(netId, entityId, HydraulicCommandKind.SetValveOpening, numericValue: Math.Clamp(val.RealValue, 0.0, 1.0), reason: "M4_AUTO");
                break;
            case "consumer_cmd_demand_m3h":
                Hydraulics.EnqueueCommand(netId, entityId, HydraulicCommandKind.SetConsumerDemand, numericValue: UnitConversions.FlowM3hToM3s(Math.Max(0.0, val.RealValue)), reason: "M4_AUTO");
                break;
        }
    }

    private void ReadPhysicalSignalsFromHydraulics()
    {
        if (Hydraulics is null) return;

        for (int i = 0; i < _iscReadBindings.Count; i++)
        {
            var rb = _iscReadBindings[i];
            if (!Hydraulics.TryGetNetwork(rb.NetworkId, out HydraulicNetworkRuntime? rt) || rt is null)
            {
                Registry.WritePhysicalByIndex(rb.TagIndex, SignalValue.DefaultFor(Registry.Definitions[rb.TagIndex].DataType, SignalQuality.BadDisconnected));
                continue;
            }

            LatestHydraulicResults.TryGetValue(rb.NetworkId, out HydraulicStepResult? step);
            int idx = rb.NodeOrLinkIdx;

            SignalValue val = rb.PropertyKey switch
            {
                "tank_level_m" => SignalValue.FromReal(rt.TankVolumesM3[idx] / Math.Max(1e-9, rt.Definition.Nodes[idx].Tank!.CrossSectionAreaM2)),
                "tank_fill_pct" => SignalValue.FromReal((rt.TankVolumesM3[idx] / Math.Max(1e-9, rt.Definition.Nodes[idx].Tank!.CapacityM3)) * 100.0),
                "tank_volume_m3" => SignalValue.FromReal(rt.TankVolumesM3[idx]),
                "pump_running" => SignalValue.FromBool(rt.PumpRunning[idx] && rt.PumpPowered[idx] && !rt.PumpFaulted[idx]),
                "pump_powered" => SignalValue.FromBool(rt.PumpPowered[idx]),
                "pump_fault" => SignalValue.FromBool(rt.PumpFaulted[idx]),
                "valve_opening" => SignalValue.FromReal(rt.ValveOpening[idx]),
                "link_flow_m3h" => SignalValue.FromReal(step is not null && idx < step.Links.Count ? UnitConversions.FlowM3sToM3h(step.Links[idx].FlowRateM3s) : 0.0),
                "pump_power_kw" => SignalValue.FromReal(step is not null && idx < step.Links.Count ? UnitConversions.WattsToKilowatts(step.Links[idx].ElectricalPowerW) : 0.0),
                "node_pressure_bar" => SignalValue.FromReal(step is not null && idx < step.Nodes.Count ? UnitConversions.PaToBar(step.Nodes[idx].GaugePressurePa) : 0.0),
                "consumer_delivered_m3h" => SignalValue.FromReal(step is not null && idx < step.Nodes.Count ? UnitConversions.FlowM3sToM3h(step.Nodes[idx].DeliveredDemandM3s) : 0.0),
                "consumer_unmet_m3h" => SignalValue.FromReal(step is not null && idx < step.Nodes.Count ? UnitConversions.FlowM3sToM3h(step.Nodes[idx].UnmetDemandM3s) : 0.0),
                _ => SignalValue.FromReal(0.0, SignalQuality.Uncertain)
            };

            Registry.WritePhysicalByIndex(rb.TagIndex, val);
        }
    }

    private void RecordBoundedTrends()
    {
        double t = CurrentSimTimeSec;
        for (int i = 0; i < Registry.Count; i++)
        {
            SignalTagDefinition def = Registry.Definitions[i];
            if (def.Category is not (SignalCategory.AnalogInput or SignalCategory.AnalogOutput)) continue;
            if (!_trends.TryGetValue(def.TagId, out Queue<TrendSamplePoint>? q))
            {
                q = new Queue<TrendSamplePoint>(MaxTrendSamplesPerTag + 1);
                _trends[def.TagId] = q;
            }
            q.Enqueue(new TrendSamplePoint(t, Registry.ReadByIndex(i).RealValue));
            while (q.Count > MaxTrendSamplesPerTag) q.Dequeue();
        }
    }

    private void EvaluateDeterministicAlarms(double dt)
    {
        double t = CurrentSimTimeSec;

        // 1. Controller state & invalid program alarms
        foreach (VirtualControllerRuntime ctrl in _controllers)
        {
            AlarmManager.EvaluateCondition($"PLC_STOP:{ctrl.ControllerId}", "PLC_STOPPED", AlarmSeverity.Warning, ctrl.ControllerId,
                $"Controlador '{ctrl.DisplayName}' está em modo STOP.", $"Controller '{ctrl.DisplayName}' is in STOP mode.",
                ctrl.RunState == PlcRunState.Stop, t, dt);

            AlarmManager.EvaluateCondition($"PLC_FAULT:{ctrl.ControllerId}", "PLC_FAULT", AlarmSeverity.Critical, ctrl.ControllerId,
                $"Falha no controlador '{ctrl.DisplayName}': {ctrl.LastFaultReason ?? "FAULT"}.",
                $"Controller '{ctrl.DisplayName}' FAULT: {ctrl.LastFaultReason ?? "FAULT"}.",
                ctrl.RunState == PlcRunState.Fault, t, dt);
        }

        // 2. Signal quality & process limit alarms
        for (int i = 0; i < Registry.Count; i++)
        {
            SignalTagDefinition def = Registry.Definitions[i];
            SignalValue val = Registry.ReadByIndex(i);

            AlarmManager.EvaluateCondition($"BAD_SIG:{def.TagId}", "BAD_SIGNAL", AlarmSeverity.Warning, def.EquipmentId ?? def.TagId,
                $"Sinal inválido em '{def.DisplayName}' ({val.Quality}).",
                $"Invalid signal quality on '{def.DisplayName}' ({val.Quality}).",
                !val.IsGoodOrForced && val.Quality != SignalQuality.Uncertain, t, dt);

            if (def.PropertyKey == "tank_fill_pct")
            {
                AlarmManager.EvaluateCondition($"LVL_HH:{def.TagId}", "LEVEL_HIGH", AlarmSeverity.Warning, def.EquipmentId ?? def.TagId,
                    $"Nível alto em '{def.DisplayName}' ({val.RealValue:F1}%).", $"High level on '{def.DisplayName}' ({val.RealValue:F1}%).",
                    val.RealValue >= 92.0, t, dt);
                AlarmManager.EvaluateCondition($"LVL_LL:{def.TagId}", "LEVEL_LOW", AlarmSeverity.Warning, def.EquipmentId ?? def.TagId,
                    $"Nível baixo em '{def.DisplayName}' ({val.RealValue:F1}%).", $"Low level on '{def.DisplayName}' ({val.RealValue:F1}%).",
                    val.RealValue <= 10.0, t, dt);
            }
            else if (def.PropertyKey == "pump_fault")
            {
                AlarmManager.EvaluateCondition($"EQ_FAULT:{def.TagId}", "EQUIP_FAULT", AlarmSeverity.Critical, def.EquipmentId ?? def.TagId,
                    $"Falha de equipamento ativa em '{def.DisplayName}'.", $"Equipment fault active on '{def.DisplayName}'.",
                    val.BoolValue, t, dt);
            }
            else if (def.PropertyKey == "consumer_unmet_m3h")
            {
                AlarmManager.EvaluateCondition($"UNMET:{def.TagId}", "DEMAND_UNMET", AlarmSeverity.Warning, def.EquipmentId ?? def.TagId,
                    $"Demanda não atendida em '{def.DisplayName}' (déficit {val.RealValue:F1} m³/h).",
                    $"Unmet process demand on '{def.DisplayName}' (deficit {val.RealValue:F1} m³/h).",
                    val.RealValue > 0.5, t, dt);
            }
        }

        // 3. Rejected actuator command alarms
        foreach (ActuatorArbitrationRecord arb in Registry.LastArbitrations.Values)
        {
            AlarmManager.EvaluateCondition($"CMD_REJ:{arb.TagId}", "COMMAND_REJECTED", AlarmSeverity.Info, arb.EquipmentId,
                $"Comando rejeitado em '{arb.TagId}' ({arb.RejectionReason}).",
                $"Command rejected on '{arb.TagId}' ({arb.RejectionReason}).",
                arb.WasRejected, t, dt);
        }
    }

    public AutomationEngineSnapshot CreateSnapshot()
    {
        List<ControllerSnapshotDto> ctrlSnaps = _controllers.Select(c => new ControllerSnapshotDto(
            c.ControllerId, c.RunState, c.OperationMode, c.StopPolicy, c.ScanHz, c.ScanAccumulatorSeconds,
            c.ExecutedScans, c.LastFaultReason,
            (SignalValue[])c.ValueSlots.Clone(),
            (SignalValue[])c.PreviousValueSlots.Clone(),
            (BlockRuntimeState[])c.StateSlots.Clone())).ToList();

        return new AutomationEngineSnapshot(
            CurrentSchemaVersion,
            TotalLogicalScansExecuted,
            CommissioningModeActive,
            ctrlSnaps,
            new Dictionary<string, ControlOperationMode>(_equipmentModes, StringComparer.Ordinal),
            new Dictionary<string, SignalValue>(_manualCommandOverrides, StringComparer.Ordinal),
            AlarmManager.CreateSnapshot(),
            Hydraulics?.CreateSnapshot());
    }

    public void RestoreSnapshot(AutomationEngineSnapshot snap)
    {
        ArgumentNullException.ThrowIfNull(snap);
        TotalLogicalScansExecuted = snap.TotalLogicalCycles;
        CommissioningModeActive = snap.CommissioningModeActive;

        _equipmentModes.Clear();
        foreach (var kv in snap.EquipmentModes) _equipmentModes[kv.Key] = kv.Value;

        _manualCommandOverrides.Clear();
        foreach (var kv in snap.ManualOverrideOutputs) _manualCommandOverrides[kv.Key] = kv.Value;

        foreach (ControllerSnapshotDto cs in snap.Controllers)
        {
            if (_controllerById.TryGetValue(cs.ControllerId, out VirtualControllerRuntime? ctrl))
            {
                ctrl.RunState = cs.RunState;
                ctrl.OperationMode = cs.OperationMode;
                ctrl.StopPolicy = cs.StopPolicy;
                ctrl.ScanHz = cs.ScanHz;
                ctrl.ScanAccumulatorSeconds = cs.ScanAccumulatorSeconds;
                ctrl.ExecutedScans = cs.ExecutedScans;
                ctrl.LastFaultReason = cs.LastFaultReason;
                ctrl.RestoreInternalBuffers(cs.ValueSlots, cs.PreviousValueSlots, cs.StateSlots);
            }
        }

        AlarmManager.RestoreSnapshot(snap.Alarms);
        if (Hydraulics is not null && snap.HydraulicSnapshot is not null)
        {
            Hydraulics.RestoreSnapshot(snap.HydraulicSnapshot);
            ReadPhysicalSignalsFromHydraulics();
        }
    }

    public string ComputeCanonicalDigest()
    {
        StringBuilder sb = new();
        sb.Append("cycles=").Append(TotalLogicalScansExecuted).Append('\n');
        foreach (VirtualControllerRuntime c in _controllers)
        {
            sb.Append("ctrl=").Append(c.ControllerId).Append('|').Append(c.RunState).Append('|').Append(c.ExecutedScans).Append('|')
                .Append(c.ScanAccumulatorSeconds.ToString("G12", CultureInfo.InvariantCulture)).Append('\n');
            for (int i = 0; i < c.ValueSlots.Length; i++)
            {
                SignalValue v = c.ValueSlots[i];
                sb.Append(v.DataType).Append(':').Append(v.BoolValue).Append(':').Append(v.IntValue).Append(':')
                    .Append(v.RealValue.ToString("G12", CultureInfo.InvariantCulture)).Append(';');
            }
            sb.Append('\n');
        }
        if (Hydraulics is not null)
        {
            sb.Append("hyd=").Append(Hydraulics.ComputeCanonicalDigest()).Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }

    private void RegisterBoundReadTag(
        string tagId, string name, SignalDataType dt, SignalCategory cat, string unit,
        string eqId, string propKey, CompiledEquipmentBinding? bind, HydraulicNetworkRuntime? net, bool isNode)
    {
        int tagIdx = Registry.RegisterTag(new SignalTagDefinition(
            tagId, name, dt, cat, unit, eqId, propKey, SignalValue.DefaultFor(dt), SignalValue.DefaultFor(dt)));

        if (bind is null || net is null) return;
        if (isNode && bind.HydraulicNodeId is not null && net.Definition.TryGetNodeIndex(bind.HydraulicNodeId, out int nIdx))
            _iscReadBindings.Add((tagIdx, bind.NetworkId, nIdx, eqId, propKey, true));
        else if (!isNode && bind.HydraulicLinkId is not null && net.Definition.TryGetLinkIndex(bind.HydraulicLinkId, out int lIdx))
            _iscReadBindings.Add((tagIdx, bind.NetworkId, lIdx, eqId, propKey, false));
    }

    private void RegisterBoundWriteTag(
        string tagId, string name, SignalDataType dt, SignalCategory cat, string unit,
        string eqId, string propKey, SignalValue defVal, SignalValue safeVal, CompiledEquipmentBinding? bind)
    {
        int tagIdx = Registry.RegisterTag(new SignalTagDefinition(tagId, name, dt, cat, unit, eqId, propKey, defVal, safeVal));
        if (bind is null) return;
        string? entityId = propKey.StartsWith("consumer_", StringComparison.Ordinal) ? bind.HydraulicNodeId : bind.HydraulicLinkId;
        if (entityId is not null)
            _iscWriteBindings.Add((tagIdx, bind.NetworkId, entityId, eqId, propKey));
    }

    private static SignalQuality CombineQuality(SignalQuality a, SignalQuality b)
    {
        if (a == SignalQuality.BadOverflow || b == SignalQuality.BadOverflow) return SignalQuality.BadOverflow;
        if (a == SignalQuality.BadSensorFault || b == SignalQuality.BadSensorFault) return SignalQuality.BadSensorFault;
        if (a == SignalQuality.BadDisconnected || b == SignalQuality.BadDisconnected) return SignalQuality.BadDisconnected;
        if (a == SignalQuality.Uncertain || b == SignalQuality.Uncertain) return SignalQuality.Uncertain;
        if (a == SignalQuality.ForcedTest || b == SignalQuality.ForcedTest) return SignalQuality.ForcedTest;
        return SignalQuality.Good;
    }
}
