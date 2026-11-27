namespace IndustrialEmpire.Core.Hydraulics;

public enum HydraulicNodeKind
{
    Junction = 0,
    Tank = 1,
    Reservoir = 2,
    Consumer = 3
}

public enum HydraulicLinkKind
{
    Pipe = 0,
    Pump = 1,
    Valve = 2
}

public enum ValveKind
{
    Gate = 0,
    ControlGlobe = 1,
    Check = 2
}

public enum InstrumentMeasurementKind
{
    FlowRateM3s = 0,
    GaugePressurePa = 1,
    TankLevelM = 2
}

public enum SignalQuality
{
    Good = 0,
    Uncertain = 1,
    BadSensorFault = 2,
    PowerLoss = 3
}

public enum InstrumentFaultKind
{
    None = 0,
    Offline = 1,
    StuckValue = 2,
    FixedBias = 3
}

public enum NetworkOperationalStatus
{
    Active = 0,
    PausedByUser = 1,
    HaltedConvergenceFailure = 2,
    InvalidTopology = 3
}

public enum HydraulicAlarmSeverity
{
    Info = 0,
    Warning = 1,
    Critical = 2
}

public enum HydraulicAlarmCode
{
    None = 0,
    TankLowLevel = 1,
    TankEmpty = 2,
    TankHighLevel = 3,
    TankFull = 4,
    TankOverflow = 5,
    PumpDeadHead = 6,
    PumpRunout = 7,
    PumpLowSuctionPressure = 8,
    PumpPowerLoss = 9,
    PumpFaulted = 10,
    DemandUnmet = 11,
    ReverseFlowBlocked = 12,
    IsolatedComponentNoReferenceHead = 13,
    SolverConvergenceFailure = 14,
    InvalidTopology = 15,
    InstrumentFault = 16
}

public enum HydraulicCommandKind
{
    SetPumpRunning = 0,
    SetPumpSpeed = 1,
    SetPumpPower = 2,
    SetValveOpening = 3,
    SetConsumerDemand = 4,
    SetReservoirHead = 5,
    InjectEquipmentFault = 6,
    ClearEquipmentFault = 7,
    InjectInstrumentFault = 8,
    ClearInstrumentFault = 9,
    SetNetworkPaused = 10
}

/// <summary>
/// Immutable physical specification of a cylindrical/prismatic vertical atmospheric storage tank.
/// </summary>
public sealed record TankSpec(
    double CrossSectionAreaM2,
    double MaxHeightM,
    double InitialVolumeM3,
    bool AllowOverflow = true,
    double LowLevelAlarmFraction = 0.15,
    double HighLevelAlarmFraction = 0.90)
{
    public double CapacityM3 => CrossSectionAreaM2 * MaxHeightM;

    public void Validate()
    {
        PhysicalValidation.RequirePositive(CrossSectionAreaM2, nameof(CrossSectionAreaM2));
        PhysicalValidation.RequirePositive(MaxHeightM, nameof(MaxHeightM));
        PhysicalValidation.RequireInRange(InitialVolumeM3, 0.0, CapacityM3, nameof(InitialVolumeM3));
        PhysicalValidation.RequireInRange(LowLevelAlarmFraction, 0.0, 1.0, nameof(LowLevelAlarmFraction));
        PhysicalValidation.RequireInRange(HighLevelAlarmFraction, 0.0, 1.0, nameof(HighLevelAlarmFraction));
    }
}

/// <summary>
/// Immutable fixed-head boundary reservoir (external utility main, river intake, elevated header).
/// </summary>
public sealed record ReservoirSpec(double InitialHeadM, bool IsExternalSupply = true)
{
    public void Validate()
    {
        PhysicalValidation.RequireFinite(InitialHeadM, nameof(InitialHeadM));
    }
}

/// <summary>
/// Pressure-Driven Analysis (PDA, Wagner 1988 / EPANET 2.2) process consumer boundary specification.
/// Differentiates RequestedDemand from DeliveredFlow when nodal pressure falls below RequiredPressurePa.
/// </summary>
public sealed record ConsumerSpec(
    double InitialRequestedDemandM3s,
    double MinPressurePa = 0.0,
    double RequiredPressurePa = 150_000.0,
    double PressureExponent = 0.5)
{
    public void Validate()
    {
        PhysicalValidation.RequireNonNegative(InitialRequestedDemandM3s, nameof(InitialRequestedDemandM3s));
        PhysicalValidation.RequireFinite(MinPressurePa, nameof(MinPressurePa));
        PhysicalValidation.RequireFinite(RequiredPressurePa, nameof(RequiredPressurePa));
        if (RequiredPressurePa <= MinPressurePa)
        {
            throw new ArgumentOutOfRangeException(nameof(RequiredPressurePa), "RequiredPressurePa must exceed MinPressurePa.");
        }
        PhysicalValidation.RequireInRange(PressureExponent, 0.25, 1.0, nameof(PressureExponent));
    }
}

/// <summary>
/// Immutable pipe geometry and roughness specification (Darcy-Weisbach + Churchill friction + minor loss K).
/// </summary>
public sealed record PipeSpec(
    double LengthM,
    double InnerDiameterM,
    double RoughnessM,
    double MinorLossK = 0.0)
{
    public double CrossSectionAreaM2 => 0.25 * Math.PI * InnerDiameterM * InnerDiameterM;

    public void Validate()
    {
        PhysicalValidation.RequirePositive(LengthM, nameof(LengthM));
        PhysicalValidation.RequirePositive(InnerDiameterM, nameof(InnerDiameterM));
        PhysicalValidation.RequireNonNegative(RoughnessM, nameof(RoughnessM));
        PhysicalValidation.RequireNonNegative(MinorLossK, nameof(MinorLossK));
    }
}

/// <summary>
/// Concave 3-parameter centrifugal pump characteristic curve with affinity laws and documented shutoff power model:
///   H(Q, alpha) = alpha^2 * H0 - r * alpha^(2 - n) * Q^n, where r = (H0 - H_rated) / Q_rated^n.
/// Validated for entertainment simulation; NPSH warning is a simplified low-suction heuristic, NOT certified cavitation modeling.
/// </summary>
public sealed record PumpCurveSpec(
    double ShutoffHeadM,
    double RatedFlowM3s,
    double RatedHeadM,
    double RatedSpeedRpm,
    double BestEfficiencyFraction,
    double RatedElectricalPowerW,
    double ShutoffPowerFraction = 0.35,
    double CurveExponent = 2.0,
    double MinRelativeSpeed = 0.25,
    double MaxRelativeSpeed = 1.20,
    double LowSuctionWarningGaugePa = -15_000.0,
    bool BuiltInCheckValve = true,
    bool InitialRunning = true,
    double InitialRelativeSpeed = 1.0)
{
    public double CurveCoefficientR => (ShutoffHeadM - RatedHeadM) / Math.Pow(RatedFlowM3s, CurveExponent);
    public double NominalRunoutFlowM3s => Math.Pow(ShutoffHeadM / CurveCoefficientR, 1.0 / CurveExponent);

    public void Validate()
    {
        PhysicalValidation.RequirePositive(ShutoffHeadM, nameof(ShutoffHeadM));
        PhysicalValidation.RequirePositive(RatedFlowM3s, nameof(RatedFlowM3s));
        PhysicalValidation.RequirePositive(RatedHeadM, nameof(RatedHeadM));
        if (RatedHeadM >= ShutoffHeadM)
        {
            throw new ArgumentOutOfRangeException(nameof(RatedHeadM), "Pump ShutoffHeadM must strictly exceed RatedHeadM.");
        }
        PhysicalValidation.RequirePositive(RatedSpeedRpm, nameof(RatedSpeedRpm));
        PhysicalValidation.RequireInRange(BestEfficiencyFraction, 0.10, 0.95, nameof(BestEfficiencyFraction));
        PhysicalValidation.RequirePositive(RatedElectricalPowerW, nameof(RatedElectricalPowerW));
        PhysicalValidation.RequireInRange(ShutoffPowerFraction, 0.05, 0.85, nameof(ShutoffPowerFraction));
        PhysicalValidation.RequireInRange(CurveExponent, 1.5, 3.0, nameof(CurveExponent));
        PhysicalValidation.RequireInRange(MinRelativeSpeed, 0.05, 1.0, nameof(MinRelativeSpeed));
        PhysicalValidation.RequireInRange(MaxRelativeSpeed, 1.0, 1.5, nameof(MaxRelativeSpeed));
        PhysicalValidation.RequireFinite(LowSuctionWarningGaugePa, nameof(LowSuctionWarningGaugePa));
        PhysicalValidation.RequireInRange(InitialRelativeSpeed, MinRelativeSpeed, MaxRelativeSpeed, nameof(InitialRelativeSpeed));
    }

    public double EvaluateHeadGainM(double flowM3s, double relativeSpeed)
    {
        double q = Math.Max(0.0, flowM3s);
        double a = Math.Clamp(relativeSpeed, MinRelativeSpeed, MaxRelativeSpeed);
        double a2 = a * a;
        double rEff = CurveCoefficientR * Math.Pow(a, 2.0 - CurveExponent);
        return a2 * ShutoffHeadM - rEff * Math.Pow(q, CurveExponent);
    }

    /// <summary>
    /// Derivative d(HeadLoss)/dQ = -d(H_pump)/dQ >= 0.
    /// Minimum floor (1.0 s/m²) matches the negative-flow continuation slope so h_e(Q) is C^1-smooth across Q = 0 (dead-head stability).
    /// </summary>
    public double EvaluateHeadLossDerivative(double flowM3s, double relativeSpeed)
    {
        double q = Math.Max(0.0, flowM3s);
        double a = Math.Clamp(relativeSpeed, MinRelativeSpeed, MaxRelativeSpeed);
        double rEff = CurveCoefficientR * Math.Pow(a, 2.0 - CurveExponent);
        double deriv = CurveExponent * rEff * Math.Pow(q, CurveExponent - 1.0);
        return Math.Max(deriv, 1.0);
    }

    public (double HydraulicPowerW, double ElectricalPowerW, double EfficiencyFraction) EvaluatePowers(
        double flowM3s,
        double headGainM,
        double relativeSpeed,
        bool isRunningAndPowered,
        FluidProperties fluid)
    {
        if (!isRunningAndPowered)
        {
            return (0.0, 0.0, 0.0);
        }

        double a = Math.Clamp(relativeSpeed, MinRelativeSpeed, MaxRelativeSpeed);
        double a3 = a * a * a;
        double qPos = Math.Max(0.0, flowM3s);
        double hPos = Math.Max(0.0, headGainM);

        double hydraulicW = fluid.DensityKgPerM3 * PhysicalConstants.StandardGravity * qPos * hPos;
        double shutoffElecW = RatedElectricalPowerW * ShutoffPowerFraction * a3;

        if (qPos <= 1e-10)
        {
            // Dead-heading: zero useful hydraulic power, non-zero churning/mechanical electrical draw!
            return (0.0, shutoffElecW, 0.0);
        }

        double qBepAtSpeed = RatedFlowM3s * a;
        double ratio = qPos / Math.Max(1e-9, qBepAtSpeed);
        double diff = ratio - 1.0;
        double etaHydraulic = Math.Clamp(BestEfficiencyFraction * (1.0 - 0.55 * diff * diff), 0.15, BestEfficiencyFraction);
        double shaftPowerW = hydraulicW / etaHydraulic;
        double elecFromLoadW = shaftPowerW / PhysicalConstants.DefaultMotorEfficiency;
        double totalElecW = Math.Max(shutoffElecW, elecFromLoadW);
        double overallEta = totalElecW > 1e-9 ? Math.Clamp(hydraulicW / totalElecW, 0.0, 0.95) : 0.0;
        return (hydraulicW, totalElecW, overallEta);
    }
}

/// <summary>
/// Immutable valve specification. Completely closed valves (opening <= ValveClosedThreshold) are handled topologically,
/// never via ill-conditioned 1e12 resistance numbers.
/// </summary>
public sealed record ValveSpec(
    double InnerDiameterM,
    ValveKind Kind = ValveKind.Gate,
    double FullyOpenLossK = 0.25,
    double RangeabilityR = 25.0,
    double InitialOpening = 1.0)
{
    public double CrossSectionAreaM2 => 0.25 * Math.PI * InnerDiameterM * InnerDiameterM;

    public void Validate()
    {
        PhysicalValidation.RequirePositive(InnerDiameterM, nameof(InnerDiameterM));
        PhysicalValidation.RequirePositive(FullyOpenLossK, nameof(FullyOpenLossK));
        PhysicalValidation.RequireInRange(RangeabilityR, 2.0, 100.0, nameof(RangeabilityR));
        PhysicalValidation.RequireInRange(InitialOpening, 0.0, 1.0, nameof(InitialOpening));
    }

    public double EvaluateEffectiveLossK(double opening)
    {
        double u = Math.Clamp(opening, 0.0, 1.0);
        if (Kind == ValveKind.Check)
        {
            return FullyOpenLossK;
        }

        double flowFactor = Kind == ValveKind.ControlGlobe
            ? (Math.Pow(RangeabilityR, u) - 1.0) / (RangeabilityR - 1.0)
            : u * u; // Gate valve quadratic area closure characteristic

        double safeFactor = Math.Max(flowFactor, 1.0e-3);
        return FullyOpenLossK / (safeFactor * safeFactor);
    }
}

public sealed record InstrumentSpec(
    string InstrumentId,
    string DisplayName,
    InstrumentMeasurementKind Kind,
    string TargetId,
    string EngineeringUnit,
    StableId? EquipmentId = null,
    double Resolution = 0.0,
    double NoiseAmplitude = 0.0);

public sealed record HydraulicNodeDefinition(
    string NodeId,
    string DisplayName,
    HydraulicNodeKind Kind,
    double ElevationM,
    StableId? EquipmentId = null,
    string? PortId = null,
    TankSpec? Tank = null,
    ReservoirSpec? Reservoir = null,
    ConsumerSpec? Consumer = null);

public sealed record HydraulicLinkDefinition(
    string LinkId,
    string DisplayName,
    HydraulicLinkKind Kind,
    string FromNodeId,
    string ToNodeId,
    StableId? EquipmentId = null,
    string? FromPortId = null,
    string? ToPortId = null,
    PipeSpec? Pipe = null,
    PumpCurveSpec? Pump = null,
    ValveSpec? Valve = null);

public sealed record HydraulicTopologyValidationResult(
    bool IsValid,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Immutable graph topology definition of an industrial hydraulic network (or coupled plant).
/// Strictly separated from runtime operational state and calculated solver results.
/// </summary>
public sealed class HydraulicNetworkDefinition
{
    public string NetworkId { get; }
    public string DisplayName { get; }
    public string FacilityId { get; }
    public FluidProperties Fluid { get; }
    public IReadOnlyList<HydraulicNodeDefinition> Nodes { get; }
    public IReadOnlyList<HydraulicLinkDefinition> Links { get; }
    public IReadOnlyList<InstrumentSpec> Instruments { get; }

    private readonly Dictionary<string, int> _nodeIndexById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _linkIndexById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _instrumentIndexById = new(StringComparer.Ordinal);

    public HydraulicNetworkDefinition(
        string networkId,
        string displayName,
        string facilityId,
        FluidProperties fluid,
        IReadOnlyList<HydraulicNodeDefinition> nodes,
        IReadOnlyList<HydraulicLinkDefinition> links,
        IReadOnlyList<InstrumentSpec>? instruments = null)
    {
        if (string.IsNullOrWhiteSpace(networkId)) throw new ArgumentException("NetworkId required.", nameof(networkId));
        if (string.IsNullOrWhiteSpace(displayName)) throw new ArgumentException("DisplayName required.", nameof(displayName));
        if (string.IsNullOrWhiteSpace(facilityId)) throw new ArgumentException("FacilityId required.", nameof(facilityId));
        ArgumentNullException.ThrowIfNull(fluid);
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(links);

        NetworkId = networkId.Trim();
        DisplayName = displayName.Trim();
        FacilityId = facilityId.Trim();
        Fluid = fluid;
        Nodes = nodes;
        Links = links;
        Instruments = instruments ?? [];

        for (int i = 0; i < Nodes.Count; i++)
        {
            _nodeIndexById.TryAdd(Nodes[i].NodeId, i);
        }

        for (int i = 0; i < Links.Count; i++)
        {
            _linkIndexById.TryAdd(Links[i].LinkId, i);
        }

        for (int i = 0; i < Instruments.Count; i++)
        {
            _instrumentIndexById.TryAdd(Instruments[i].InstrumentId, i);
        }
    }

    public bool TryGetNodeIndex(string nodeId, out int index) => _nodeIndexById.TryGetValue(nodeId, out index);
    public bool TryGetLinkIndex(string linkId, out int index) => _linkIndexById.TryGetValue(linkId, out index);
    public bool TryGetInstrumentIndex(string instrumentId, out int index) => _instrumentIndexById.TryGetValue(instrumentId, out index);

    public HydraulicTopologyValidationResult ValidateTopology()
    {
        List<string> errors = [];
        List<string> warnings = [];

        try { Fluid.Validate(); }
        catch (Exception ex) { errors.Add($"Invalid fluid properties: {ex.Message}"); }

        if (Nodes.Count == 0)
        {
            errors.Add("Network contains zero hydraulic nodes.");
        }

        HashSet<string> nodeIds = new(StringComparer.Ordinal);
        int fixedHeadCount = 0;
        for (int i = 0; i < Nodes.Count; i++)
        {
            HydraulicNodeDefinition n = Nodes[i];
            if (string.IsNullOrWhiteSpace(n.NodeId))
            {
                errors.Add($"Node[{i}] has empty NodeId.");
                continue;
            }
            if (!nodeIds.Add(n.NodeId))
            {
                errors.Add($"Duplicate NodeId '{n.NodeId}'.");
            }
            if (!double.IsFinite(n.ElevationM))
            {
                errors.Add($"Node '{n.NodeId}' has non-finite elevation.");
            }

            switch (n.Kind)
            {
                case HydraulicNodeKind.Tank:
                    fixedHeadCount++;
                    if (n.Tank is null) errors.Add($"Tank node '{n.NodeId}' is missing TankSpec.");
                    else
                    {
                        try { n.Tank.Validate(); }
                        catch (Exception ex) { errors.Add($"Tank '{n.NodeId}': {ex.Message}"); }
                    }
                    break;
                case HydraulicNodeKind.Reservoir:
                    fixedHeadCount++;
                    if (n.Reservoir is null) errors.Add($"Reservoir node '{n.NodeId}' is missing ReservoirSpec.");
                    else
                    {
                        try { n.Reservoir.Validate(); }
                        catch (Exception ex) { errors.Add($"Reservoir '{n.NodeId}': {ex.Message}"); }
                    }
                    break;
                case HydraulicNodeKind.Consumer:
                    if (n.Consumer is null) errors.Add($"Consumer node '{n.NodeId}' is missing ConsumerSpec.");
                    else
                    {
                        try { n.Consumer.Validate(); }
                        catch (Exception ex) { errors.Add($"Consumer '{n.NodeId}': {ex.Message}"); }
                    }
                    break;
            }
        }

        if (fixedHeadCount == 0 && Nodes.Count > 0)
        {
            warnings.Add("Network has zero fixed-head boundary nodes (no Tank or Reservoir); all components will be isolated with zero flow.");
        }

        HashSet<string> linkIds = new(StringComparer.Ordinal);
        for (int i = 0; i < Links.Count; i++)
        {
            HydraulicLinkDefinition l = Links[i];
            if (string.IsNullOrWhiteSpace(l.LinkId))
            {
                errors.Add($"Link[{i}] has empty LinkId.");
                continue;
            }
            if (!linkIds.Add(l.LinkId))
            {
                errors.Add($"Duplicate LinkId '{l.LinkId}'.");
            }
            if (!nodeIds.Contains(l.FromNodeId))
            {
                errors.Add($"Link '{l.LinkId}' references unknown FromNodeId '{l.FromNodeId}'.");
            }
            if (!nodeIds.Contains(l.ToNodeId))
            {
                errors.Add($"Link '{l.LinkId}' references unknown ToNodeId '{l.ToNodeId}'.");
            }
            if (string.Equals(l.FromNodeId, l.ToNodeId, StringComparison.Ordinal))
            {
                errors.Add($"Link '{l.LinkId}' cannot connect node '{l.FromNodeId}' to itself.");
            }

            switch (l.Kind)
            {
                case HydraulicLinkKind.Pipe:
                    if (l.Pipe is null) errors.Add($"Pipe link '{l.LinkId}' is missing PipeSpec.");
                    else
                    {
                        try { l.Pipe.Validate(); }
                        catch (Exception ex) { errors.Add($"Pipe '{l.LinkId}': {ex.Message}"); }
                    }
                    break;
                case HydraulicLinkKind.Pump:
                    if (l.Pump is null) errors.Add($"Pump link '{l.LinkId}' is missing PumpCurveSpec.");
                    else
                    {
                        try { l.Pump.Validate(); }
                        catch (Exception ex) { errors.Add($"Pump '{l.LinkId}': {ex.Message}"); }
                    }
                    break;
                case HydraulicLinkKind.Valve:
                    if (l.Valve is null) errors.Add($"Valve link '{l.LinkId}' is missing ValveSpec.");
                    else
                    {
                        try { l.Valve.Validate(); }
                        catch (Exception ex) { errors.Add($"Valve '{l.LinkId}': {ex.Message}"); }
                    }
                    break;
            }
        }

        HashSet<string> instIds = new(StringComparer.Ordinal);
        for (int i = 0; i < Instruments.Count; i++)
        {
            InstrumentSpec inst = Instruments[i];
            if (string.IsNullOrWhiteSpace(inst.InstrumentId) || !instIds.Add(inst.InstrumentId))
            {
                errors.Add($"Duplicate or empty InstrumentId '{inst.InstrumentId}'.");
            }
            bool targetOk = inst.Kind switch
            {
                InstrumentMeasurementKind.FlowRateM3s => linkIds.Contains(inst.TargetId),
                InstrumentMeasurementKind.GaugePressurePa => nodeIds.Contains(inst.TargetId),
                InstrumentMeasurementKind.TankLevelM => nodeIds.Contains(inst.TargetId),
                _ => false
            };
            if (!targetOk)
            {
                errors.Add($"Instrument '{inst.InstrumentId}' references unknown target '{inst.TargetId}' for {inst.Kind}.");
            }
        }

        return new HydraulicTopologyValidationResult(errors.Count == 0, errors, warnings);
    }
}

/// <summary>
/// Solver numerical tolerances and control parameters. All defaults are documented in HYDRAULIC_SIMULATION_MATH.md.
/// </summary>
public sealed record HydraulicSolverOptions(
    int MaxGgaIterations = 60,
    int MaxActiveSetIterations = 24,
    double RelativeFlowTolerance = 1.0e-7,
    double AbsoluteFlowToleranceM3s = 1.0e-11,
    double NodalContinuityToleranceM3s = 1.0e-9,
    double MassBalanceAbsoluteToleranceM3 = 1.0e-9,
    double MassBalanceRelativeTolerance = 1.0e-9,
    double ValveClosedThreshold = 1.0e-4,
    double MinBoundaryEventStepSeconds = 1.0e-6,
    int MaxSubStepsPerTick = 16);

public sealed record HydraulicCommand(
    long Sequence,
    long TargetTick,
    string NetworkId,
    string TargetId,
    HydraulicCommandKind Kind,
    double NumericValue = 0.0,
    bool BoolValue = false,
    string Reason = "");

public sealed record HydraulicAlarm(
    long Tick,
    string NetworkId,
    string EntityId,
    HydraulicAlarmCode Code,
    HydraulicAlarmSeverity Severity,
    string Message);

public sealed record HydraulicNodeResult(
    string NodeId,
    HydraulicNodeKind Kind,
    double HydraulicHeadM,
    double ElevationM,
    double GaugePressurePa,
    double AbsolutePressurePa,
    double RequestedDemandM3s,
    double DeliveredDemandM3s,
    double UnmetDemandM3s,
    double ContinuityResidualM3s);

public sealed record HydraulicLinkResult(
    string LinkId,
    HydraulicLinkKind Kind,
    double FlowRateM3s,
    double MeanVelocityMps,
    double HeadLossM,
    double PumpHeadGainM,
    double HydraulicPowerW,
    double ElectricalPowerW,
    double EfficiencyFraction,
    bool IsTopologicallyOpen,
    bool IsReverseFlow);

public sealed record HydraulicTankResult(
    string NodeId,
    double VolumeM3,
    double CapacityM3,
    double LevelM,
    double MaxHeightM,
    double FillFraction,
    double NetInflowM3s,
    double StepOverflowVolumeM3,
    double CumulativeOverflowVolumeM3,
    bool IsEmpty,
    bool IsFull);

public sealed record InstrumentReading(
    string InstrumentId,
    InstrumentMeasurementKind Kind,
    string TargetId,
    double RawValueSi,
    double ReportedValueSi,
    string EngineeringUnit,
    SignalQuality Quality);

/// <summary>
/// Clean read-only interface for process instruments, prepared for M4 Virtual PLC integration.
/// </summary>
public interface IProcessSignalSource
{
    bool TryReadSignal(string networkId, string instrumentId, out InstrumentReading reading);
    IReadOnlyList<InstrumentReading> GetAllReadings(string networkId);
}

public sealed record ComponentSolveDiagnostic(
    int ComponentIndex,
    int NodeCount,
    int ActiveLinkCount,
    int FixedHeadNodeCount,
    bool Converged,
    bool IsIsolatedNoReferenceHead,
    int GgaIterations,
    int ActiveSetIterations,
    double MaxNodalResidualM3s,
    string StatusMessage);

public sealed record MassEnergyAudit(
    double StepExternalInflowM3,
    double StepExternalOutflowM3,
    double StepStorageDeltaM3,
    double StepOverflowM3,
    double StepMassBalanceErrorM3,
    double CumulativeInflowM3,
    double CumulativeOutflowM3,
    double CumulativeStorageDeltaM3,
    double CumulativeOverflowM3,
    double CumulativeMassBalanceErrorM3,
    double MaxLocalNodeResidualM3s,
    double StepHydraulicEnergyJ,
    double StepElectricalEnergyJ,
    double StepFrictionDissipatedEnergyJ,
    double TotalElectricalPowerW,
    double TotalHydraulicPowerW,
    bool MassConservedWithinTolerance);

public sealed record HydraulicStepResult(
    string NetworkId,
    long Tick,
    double SimulatedTimeSeconds,
    double DeltaTimeSeconds,
    int SubStepCount,
    bool Converged,
    int TotalGgaIterations,
    double SolveTimeMs,
    NetworkOperationalStatus Status,
    MassEnergyAudit Audit,
    IReadOnlyList<HydraulicNodeResult> Nodes,
    IReadOnlyList<HydraulicLinkResult> Links,
    IReadOnlyList<HydraulicTankResult> Tanks,
    IReadOnlyList<InstrumentReading> Instruments,
    IReadOnlyList<ComponentSolveDiagnostic> Components,
    IReadOnlyList<HydraulicAlarm> Alarms);
