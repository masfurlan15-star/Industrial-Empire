using IndustrialEmpire.Core.Engineering;

namespace IndustrialEmpire.Core.Automation;

/// <summary>
/// Full initial M4 Function Block library across all 10 required categories (Section 9).
/// Inspired by IEC 61131-3 FBD concepts for entertainment simulation; not a certified industrial PLC standard runtime.
/// </summary>
public enum FbdBlockKind
{
    // 1. Constants & Instrumentation I/O
    ConstBool = 0,
    ConstInt = 1,
    ConstReal = 2,
    TagRead = 3,
    TagWrite = 4,

    // 2. Logic
    And = 10,
    Or = 11,
    Not = 12,
    Xor = 13,

    // 3. Comparison (explicit typed inputs -> Bool output)
    Gt = 20,
    Ge = 21,
    Lt = 22,
    Le = 23,
    Eq = 24,
    Ne = 25,

    // 4. Math (explicit div-by-zero / NaN / overflow guards)
    Add = 30,
    Sub = 31,
    Mul = 32,
    Div = 33,
    Min = 34,
    Max = 35,
    Abs = 36,
    Limit = 37,

    // 5. Memory & Edge Detection (legitimate stateful feedback breakers!)
    Sr = 40,          // Set-dominant bistable latch
    Rs = 41,          // Reset-dominant bistable latch
    RTrig = 42,       // Rising-edge detector
    FTrig = 43,       // Falling-edge detector
    DelayMemory = 44, // Explicit 1-scan unit delay for stateful feedback loops

    // 6. Timers (FPS-independent simulation-clock accumulators)
    Ton = 50,         // On-Delay Timer
    Tof = 51,         // Off-Delay Timer
    Tp = 52,          // Pulse Timer

    // 7. Counters
    Ctu = 60,         // Count Up
    Ctd = 61,         // Count Down

    // 8. Analog Signal Conditioning
    Scale = 70,       // Linear scaling [InMin..InMax] -> [OutMin..OutMax]
    SelectMux = 71,   // SEL(G, In0, In1)
    Hysteresis = 72,  // Schmitt trigger with High/Low thresholds

    // 9. Actuation Drives (structured commands to M2 ISC pumps & valves)
    PumpDrive = 80,   // Auto/Manual + Permissive + RunCmd + SpeedRef -> pump_cmd_run & pump_speed_rel
    ValveDrive = 81,  // Auto/Manual + Permissive + AutoOpening -> valve_cmd_open

    // 10. Process Control
    OnOffControl = 90, // On/Off hysteresis controller (Direct or Reverse acting)
    PidDiscrete = 91   // Discrete PID: clamping anti-windup, derivative-on-PV, bumpless Manual<->Auto
}

public enum FbdBlockCategory
{
    InstrumentationAndIO = 0,
    Logic = 1,
    Comparison = 2,
    Math = 3,
    MemoryAndEdge = 4,
    Timers = 5,
    Counters = 6,
    AnalogConditioning = 7,
    Actuation = 8,
    Control = 9
}

public sealed record FbdPortSpec(
    string Name,
    SignalDataType DataType,
    bool IsInput,
    bool IsRequired,
    bool AcceptsAnyNumeric = false,
    bool AcceptsAnyType = false);

public sealed record FbdBlockDescriptor(
    FbdBlockKind Kind,
    string Code,
    FbdBlockCategory Category,
    string DisplayNamePt,
    string DisplayNameEn,
    bool IsStatefulFeedbackBreaker,
    IReadOnlyList<FbdPortSpec> Inputs,
    IReadOnlyList<FbdPortSpec> Outputs);

/// <summary>
/// Configurable parameter bag for a Function Block instance.
/// Strictly validated during compilation before entering execution.
/// </summary>
public sealed record FbdBlockParameters(
    string? TagId = null,
    string? SecondaryTagId = null,
    bool BoolConst = false,
    long IntConst = 0,
    double RealConst = 0.0,
    double PresetTimeSec = 2.0,
    long PresetCount = 5,
    double LowThreshold = 20.0,
    double HighThreshold = 80.0,
    double InMin = 0.0,
    double InMax = 100.0,
    double OutMin = 0.0,
    double OutMax = 1.0,
    bool ReverseActing = false,
    double Kp = 1.0,
    double Ki = 0.15,
    double Kd = 0.0,
    double SafeOutputReal = 0.0,
    bool SafeOutputBool = false);

public sealed class FbdBlockNode
{
    public string BlockId { get; }
    public FbdBlockKind Kind { get; }
    public string Label { get; set; }
    public string Comment { get; set; }
    public Vec2D Position2D { get; set; }
    public FbdBlockParameters Parameters { get; set; }

    public FbdBlockNode(
        string blockId,
        FbdBlockKind kind,
        string label,
        Vec2D position2D,
        FbdBlockParameters? parameters = null,
        string comment = "")
    {
        if (string.IsNullOrWhiteSpace(blockId)) throw new ArgumentException("BlockId required.", nameof(blockId));
        BlockId = blockId.Trim();
        Kind = kind;
        Label = string.IsNullOrWhiteSpace(label) ? blockId.Trim() : label.Trim();
        Position2D = position2D;
        Parameters = parameters ?? new FbdBlockParameters();
        Comment = comment ?? "";
    }

    public FbdBlockNode DeepClone() => new(BlockId, Kind, Label, Position2D with { }, Parameters with { }, Comment);
}

public sealed record FbdWire(
    string WireId,
    string FromBlockId,
    string FromPort,
    string ToBlockId,
    string ToPort);

/// <summary>
/// Authoritative typed FBD program graph owned by a virtual controller (or saved as a reusable template).
/// </summary>
public sealed class FbdProgramDefinition
{
    public string ProgramId { get; }
    public string Name { get; set; }
    public string Description { get; set; }
    public string SchemaVersion { get; }
    public int ProgramVersion { get; set; } = 1;
    public string? BoundControllerId { get; set; }
    public string? TemplateOriginId { get; set; }
    public List<FbdBlockNode> Blocks { get; } = [];
    public List<FbdWire> Wires { get; } = [];
    public int NextCounter { get; set; } = 1;

    public const string CurrentSchemaVersion = "0.5.0-m4-fbd";

    public FbdProgramDefinition(
        string programId,
        string name,
        string description = "",
        string? boundControllerId = null,
        string? templateOriginId = null,
        string schemaVersion = CurrentSchemaVersion)
    {
        if (string.IsNullOrWhiteSpace(programId)) throw new ArgumentException("ProgramId required.", nameof(programId));
        ProgramId = programId.Trim();
        Name = string.IsNullOrWhiteSpace(name) ? programId.Trim() : name.Trim();
        Description = description ?? "";
        BoundControllerId = boundControllerId;
        TemplateOriginId = templateOriginId;
        SchemaVersion = schemaVersion;
    }

    public string AllocateBlockId(FbdBlockKind kind) => $"{kind.ToString().ToLowerInvariant()}_{NextCounter++:000}";
    public string AllocateWireId() => $"w_{NextCounter++:0000}";

    public FbdBlockNode? FindBlock(string blockId) => Blocks.FirstOrDefault(b => string.Equals(b.BlockId, blockId, StringComparison.Ordinal));

    public bool TryGetBlock(string blockId, out FbdBlockNode block)
    {
        FbdBlockNode? found = FindBlock(blockId);
        if (found is not null) { block = found; return true; }
        block = null!;
        return false;
    }

    public FbdProgramDefinition DeepClone(string? newProgramId = null, string? newName = null)
    {
        FbdProgramDefinition copy = new(
            newProgramId ?? ProgramId,
            newName ?? Name,
            Description,
            BoundControllerId,
            TemplateOriginId,
            SchemaVersion)
        {
            ProgramVersion = ProgramVersion,
            NextCounter = NextCounter
        };
        foreach (FbdBlockNode b in Blocks) copy.Blocks.Add(b.DeepClone());
        foreach (FbdWire w in Wires) copy.Wires.Add(w with { });
        return copy;
    }
}

/// <summary>
/// Central descriptor catalog for every supported M4 Function Block (port schemas, typing, stateful flags).
/// </summary>
public static class FbdBlockCatalog
{
    private static readonly Dictionary<FbdBlockKind, FbdBlockDescriptor> Descriptors;

    static FbdBlockCatalog()
    {
        List<FbdBlockDescriptor> list =
        [
            // 1. Constants & I/O
            Desc(FbdBlockKind.ConstBool, "CONST_B", FbdBlockCategory.InstrumentationAndIO, "Constante Booleana", "Bool Constant", false,
                [], [Out("OUT", SignalDataType.Bool)]),
            Desc(FbdBlockKind.ConstInt, "CONST_I", FbdBlockCategory.InstrumentationAndIO, "Constante Inteira", "Int Constant", false,
                [], [Out("OUT", SignalDataType.Int)]),
            Desc(FbdBlockKind.ConstReal, "CONST_R", FbdBlockCategory.InstrumentationAndIO, "Constante Real / Setpoint", "Real Constant / SP", false,
                [], [Out("OUT", SignalDataType.Real)]),
            Desc(FbdBlockKind.TagRead, "TAG_IN", FbdBlockCategory.InstrumentationAndIO, "Leitura de Sinal (Tag)", "Read Signal (Tag)", false,
                [], [Out("VAL", SignalDataType.Real, anyType: true), Out("Q_OK", SignalDataType.Bool)]),
            Desc(FbdBlockKind.TagWrite, "TAG_OUT", FbdBlockCategory.InstrumentationAndIO, "Escrita em Saída (Tag)", "Write Output (Tag)", false,
                [In("IN", SignalDataType.Real, req: true, anyType: true)], []),

            // 2. Logic
            Desc(FbdBlockKind.And, "AND", FbdBlockCategory.Logic, "Porta Lógica E (AND)", "Logical AND", false,
                [In("IN1", SignalDataType.Bool, true), In("IN2", SignalDataType.Bool, true)], [Out("OUT", SignalDataType.Bool)]),
            Desc(FbdBlockKind.Or, "OR", FbdBlockCategory.Logic, "Porta Lógica OU (OR)", "Logical OR", false,
                [In("IN1", SignalDataType.Bool, true), In("IN2", SignalDataType.Bool, true)], [Out("OUT", SignalDataType.Bool)]),
            Desc(FbdBlockKind.Not, "NOT", FbdBlockCategory.Logic, "Inversor Lógico (NOT)", "Logical NOT", false,
                [In("IN", SignalDataType.Bool, true)], [Out("OUT", SignalDataType.Bool)]),
            Desc(FbdBlockKind.Xor, "XOR", FbdBlockCategory.Logic, "OU Exclusivo (XOR)", "Logical XOR", false,
                [In("IN1", SignalDataType.Bool, true), In("IN2", SignalDataType.Bool, true)], [Out("OUT", SignalDataType.Bool)]),

            // 3. Comparisons
            Desc(FbdBlockKind.Gt, "GT", FbdBlockCategory.Comparison, "Maior Que (>)", "Greater Than (>)", false,
                [In("IN1", SignalDataType.Real, true, anyNum: true), In("IN2", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Bool)]),
            Desc(FbdBlockKind.Ge, "GE", FbdBlockCategory.Comparison, "Maior ou Igual (>=)", "Greater or Equal (>=)", false,
                [In("IN1", SignalDataType.Real, true, anyNum: true), In("IN2", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Bool)]),
            Desc(FbdBlockKind.Lt, "LT", FbdBlockCategory.Comparison, "Menor Que (<)", "Less Than (<)", false,
                [In("IN1", SignalDataType.Real, true, anyNum: true), In("IN2", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Bool)]),
            Desc(FbdBlockKind.Le, "LE", FbdBlockCategory.Comparison, "Menor ou Igual (<=)", "Less or Equal (<=)", false,
                [In("IN1", SignalDataType.Real, true, anyNum: true), In("IN2", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Bool)]),
            Desc(FbdBlockKind.Eq, "EQ", FbdBlockCategory.Comparison, "Igual (==)", "Equal (==)", false,
                [In("IN1", SignalDataType.Real, true, anyType: true), In("IN2", SignalDataType.Real, true, anyType: true)], [Out("OUT", SignalDataType.Bool)]),
            Desc(FbdBlockKind.Ne, "NE", FbdBlockCategory.Comparison, "Diferente (!=)", "Not Equal (!=)", false,
                [In("IN1", SignalDataType.Real, true, anyType: true), In("IN2", SignalDataType.Real, true, anyType: true)], [Out("OUT", SignalDataType.Bool)]),

            // 4. Math
            Desc(FbdBlockKind.Add, "ADD", FbdBlockCategory.Math, "Soma (+)", "Add (+)", false,
                [In("IN1", SignalDataType.Real, true, anyNum: true), In("IN2", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Real)]),
            Desc(FbdBlockKind.Sub, "SUB", FbdBlockCategory.Math, "Subtração (-)", "Subtract (-)", false,
                [In("IN1", SignalDataType.Real, true, anyNum: true), In("IN2", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Real)]),
            Desc(FbdBlockKind.Mul, "MUL", FbdBlockCategory.Math, "Multiplicação (*)", "Multiply (*)", false,
                [In("IN1", SignalDataType.Real, true, anyNum: true), In("IN2", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Real)]),
            Desc(FbdBlockKind.Div, "DIV", FbdBlockCategory.Math, "Divisão (/)", "Divide (/)", false,
                [In("IN1", SignalDataType.Real, true, anyNum: true), In("IN2", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Real), Out("ERR", SignalDataType.Bool)]),
            Desc(FbdBlockKind.Min, "MIN", FbdBlockCategory.Math, "Mínimo (MIN)", "Minimum (MIN)", false,
                [In("IN1", SignalDataType.Real, true, anyNum: true), In("IN2", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Real)]),
            Desc(FbdBlockKind.Max, "MAX", FbdBlockCategory.Math, "Máximo (MAX)", "Maximum (MAX)", false,
                [In("IN1", SignalDataType.Real, true, anyNum: true), In("IN2", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Real)]),
            Desc(FbdBlockKind.Abs, "ABS", FbdBlockCategory.Math, "Valor Absoluto (ABS)", "Absolute Value (ABS)", false,
                [In("IN", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Real)]),
            Desc(FbdBlockKind.Limit, "LIMIT", FbdBlockCategory.Math, "Limitador (MIN..MAX)", "Clamp Limit", false,
                [In("IN", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Real)]),

            // 5. Memory & Edges (stateful feedback breakers!)
            Desc(FbdBlockKind.Sr, "SR", FbdBlockCategory.MemoryAndEdge, "Flip-Flop SR (Set dom.)", "SR Latch (Set dom.)", true,
                [In("S1", SignalDataType.Bool, true), In("R", SignalDataType.Bool, true)], [Out("Q1", SignalDataType.Bool)]),
            Desc(FbdBlockKind.Rs, "RS", FbdBlockCategory.MemoryAndEdge, "Flip-Flop RS (Reset dom.)", "RS Latch (Reset dom.)", true,
                [In("S", SignalDataType.Bool, true), In("R1", SignalDataType.Bool, true)], [Out("Q1", SignalDataType.Bool)]),
            Desc(FbdBlockKind.RTrig, "R_TRIG", FbdBlockCategory.MemoryAndEdge, "Detector Borda Subida", "Rising Edge (R_TRIG)", true,
                [In("CLK", SignalDataType.Bool, true)], [Out("Q", SignalDataType.Bool)]),
            Desc(FbdBlockKind.FTrig, "F_TRIG", FbdBlockCategory.MemoryAndEdge, "Detector Borda Descida", "Falling Edge (F_TRIG)", true,
                [In("CLK", SignalDataType.Bool, true)], [Out("Q", SignalDataType.Bool)]),
            Desc(FbdBlockKind.DelayMemory, "Z_DELAY", FbdBlockCategory.MemoryAndEdge, "Memória 1 Ciclo (z⁻¹)", "1-Scan Delay (z⁻¹)", true,
                [In("IN", SignalDataType.Real, true, anyType: true)], [Out("OUT", SignalDataType.Real, anyType: true)]),

            // 6. Timers
            Desc(FbdBlockKind.Ton, "TON", FbdBlockCategory.Timers, "Temporizador Retardo Liga (TON)", "On-Delay Timer (TON)", true,
                [In("IN", SignalDataType.Bool, true)], [Out("Q", SignalDataType.Bool), Out("ET", SignalDataType.Real)]),
            Desc(FbdBlockKind.Tof, "TOF", FbdBlockCategory.Timers, "Temporizador Retardo Desliga (TOF)", "Off-Delay Timer (TOF)", true,
                [In("IN", SignalDataType.Bool, true)], [Out("Q", SignalDataType.Bool), Out("ET", SignalDataType.Real)]),
            Desc(FbdBlockKind.Tp, "TP", FbdBlockCategory.Timers, "Temporizador Pulso (TP)", "Pulse Timer (TP)", true,
                [In("IN", SignalDataType.Bool, true)], [Out("Q", SignalDataType.Bool), Out("ET", SignalDataType.Real)]),

            // 7. Counters
            Desc(FbdBlockKind.Ctu, "CTU", FbdBlockCategory.Counters, "Contador Crescente (CTU)", "Count Up (CTU)", true,
                [In("CU", SignalDataType.Bool, true), In("R", SignalDataType.Bool, false)], [Out("Q", SignalDataType.Bool), Out("CV", SignalDataType.Int)]),
            Desc(FbdBlockKind.Ctd, "CTD", FbdBlockCategory.Counters, "Contador Decrescente (CTD)", "Count Down (CTD)", true,
                [In("CD", SignalDataType.Bool, true), In("LD", SignalDataType.Bool, false)], [Out("Q", SignalDataType.Bool), Out("CV", SignalDataType.Int)]),

            // 8. Analog Conditioning
            Desc(FbdBlockKind.Scale, "SCALE", FbdBlockCategory.AnalogConditioning, "Escalonamento Analógico", "Analog Linear Scale", false,
                [In("IN", SignalDataType.Real, true, anyNum: true)], [Out("OUT", SignalDataType.Real)]),
            Desc(FbdBlockKind.SelectMux, "SEL", FbdBlockCategory.AnalogConditioning, "Seletor Multiplex (SEL)", "Selector Mux (SEL)", false,
                [In("G", SignalDataType.Bool, true), In("IN0", SignalDataType.Real, true, anyType: true), In("IN1", SignalDataType.Real, true, anyType: true)],
                [Out("OUT", SignalDataType.Real, anyType: true)]),
            Desc(FbdBlockKind.Hysteresis, "HYST", FbdBlockCategory.AnalogConditioning, "Histerese Analógica", "Analog Hysteresis", true,
                [In("IN", SignalDataType.Real, true, anyNum: true)], [Out("Q", SignalDataType.Bool)]),

            // 9. Actuation Drives
            Desc(FbdBlockKind.PumpDrive, "DRV_PUMP", FbdBlockCategory.Actuation, "Acionamento de Bomba", "Pump Drive Block", false,
                [In("RUN", SignalDataType.Bool, true), In("PERM", SignalDataType.Bool, false), In("SPD", SignalDataType.Real, false, anyNum: true)],
                [Out("CMD_RUN", SignalDataType.Bool), Out("CMD_SPD", SignalDataType.Real)]),
            Desc(FbdBlockKind.ValveDrive, "DRV_VALVE", FbdBlockCategory.Actuation, "Acionamento de Válvula", "Valve Drive Block", false,
                [In("OPEN", SignalDataType.Real, true, anyNum: true), In("PERM", SignalDataType.Bool, false)],
                [Out("CMD_OPEN", SignalDataType.Real)]),

            // 10. Process Control
            Desc(FbdBlockKind.OnOffControl, "CTRL_ONOFF", FbdBlockCategory.Control, "Controle Liga/Desliga c/ Histerese", "On/Off Hysteresis Control", true,
                [In("PV", SignalDataType.Real, true, anyNum: true), In("EN", SignalDataType.Bool, false)], [Out("OUT", SignalDataType.Bool)]),
            Desc(FbdBlockKind.PidDiscrete, "PID", FbdBlockCategory.Control, "Controlador PID Discreto", "Discrete PID Controller", true,
                [In("SP", SignalDataType.Real, true, anyNum: true), In("PV", SignalDataType.Real, true, anyNum: true),
                 In("MAN", SignalDataType.Bool, false), In("MAN_VAL", SignalDataType.Real, false, anyNum: true)],
                [Out("MV", SignalDataType.Real), Out("ERR", SignalDataType.Real), Out("SAT", SignalDataType.Bool)])
        ];

        Descriptors = list.ToDictionary(d => d.Kind);
    }

    public static IReadOnlyCollection<FbdBlockDescriptor> All => Descriptors.Values;
    public static FbdBlockDescriptor Get(FbdBlockKind kind) => Descriptors[kind];

    public static bool ArePortsTypeCompatible(FbdPortSpec fromOut, FbdPortSpec toIn)
    {
        if (fromOut.AcceptsAnyType || toIn.AcceptsAnyType) return true;
        if (fromOut.DataType == toIn.DataType) return true;
        if (toIn.AcceptsAnyNumeric && fromOut.DataType is SignalDataType.Int or SignalDataType.Real) return true;
        return false;
    }

    private static FbdBlockDescriptor Desc(FbdBlockKind kind, string code, FbdBlockCategory cat, string pt, string en, bool stateful, FbdPortSpec[] ins, FbdPortSpec[] outs) =>
        new(kind, code, cat, pt, en, stateful, ins, outs);

    private static FbdPortSpec In(string name, SignalDataType dt, bool req, bool anyNum = false, bool anyType = false) =>
        new(name, dt, IsInput: true, IsRequired: req, AcceptsAnyNumeric: anyNum, AcceptsAnyType: anyType);

    private static FbdPortSpec Out(string name, SignalDataType dt, bool anyType = false) =>
        new(name, dt, IsInput: false, IsRequired: false, AcceptsAnyNumeric: false, AcceptsAnyType: anyType);
}
