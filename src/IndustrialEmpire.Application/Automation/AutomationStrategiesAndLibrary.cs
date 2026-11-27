using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Engineering;

namespace IndustrialEmpire.Application.Automation;

public enum AssistedStrategyId
{
    AutoTankTransfer = 1,
    LevelHysteresisControl = 2,
    DualPumpAlternation = 3,
    StartStopSequencing = 4,
    PressureOrFlowPidControl = 5,
    PermissiveInterlockPump = 6
}

public sealed record AssistedStrategyDescriptor(
    AssistedStrategyId Id,
    string Code,
    string NamePt,
    string NameEn,
    string DescriptionPt,
    string DescriptionEn,
    IReadOnlyList<string> RequiredPlaceholderRoles);

public sealed record FbdProgramTemplate(
    string TemplateId,
    string Version,
    string NamePt,
    string NameEn,
    string Description,
    IReadOnlyList<string> RequiredPlaceholders,
    FbdProgramDefinition PrototypeProgram);

/// <summary>
/// Assisted Automation Strategies & Reusable Program Template Library (Sections 13 & 14).
/// Every strategy generates a genuine, inspectable, editable FbdProgramDefinition executed by the exact same
/// AutomationExecutionEngine (zero separate black-box execution path!).
/// Supports explicit tag remapping rejecting nonexistent equipment IDs.
/// </summary>
public static class AutomationStrategyLibrary
{
    public static IReadOnlyList<AssistedStrategyDescriptor> AllStrategies { get; } =
    [
        new(AssistedStrategyId.AutoTankTransfer, "STR-01",
            "Transferência Automática entre Tanques",
            "Automatic Tank-to-Tank Transfer",
            "Liga a bomba quando o tanque origem tem nível ≥ 15% e o tanque destino está abaixo de 80%, desligando com histerese.",
            "Starts pump when source tank ≥ 15% and destination tank < 80%, stopping cleanly via hysteresis.",
            ["SRC_TANK", "DST_TANK", "PUMP"]),
        new(AssistedStrategyId.LevelHysteresisControl, "STR-02",
            "Controle de Nível com Histerese",
            "Level Control with Hysteresis",
            "Mantém nível do tanque receptor dentro de faixa configurável (ex.: liga ≤ 35%, desliga ≥ 80%).",
            "Maintains receiver tank level within configurable band (e.g., ON ≤ 35%, OFF ≥ 80%).",
            ["DST_TANK", "PUMP"]),
        new(AssistedStrategyId.DualPumpAlternation, "STR-03",
            "Alternância de Duas Bombas",
            "Dual-Pump Lead/Lag Alternation",
            "Alterna automaticamente Bomba A e Bomba B por ciclo de temporização (TP/TON + memória) evitando sobrecarga contínua.",
            "Automatically alternates Pump A and Pump B via timed memory cycle to balance equipment runtime.",
            ["SRC_TANK", "PUMP_A", "PUMP_B"]),
        new(AssistedStrategyId.StartStopSequencing, "STR-04",
            "Sequenciamento de Partida (Válvula → TON → Bomba)",
            "Start/Stop Sequencing (Valve → TON → Pump)",
            "Abre a válvula de controle imediatamente e aguarda retardo TON (2,0 s) antes de partir a bomba.",
            "Opens discharge valve first and waits TON delay (2.0 s) before energizing pump.",
            ["SRC_TANK", "VALVE", "PUMP"]),
        new(AssistedStrategyId.PressureOrFlowPidControl, "STR-05",
            "Controle PID Discreto de Vazão/Pressão",
            "Discrete PID Flow/Pressure Control",
            "Usa bloco PID discreto com anti-windup (clamping) e derivada em PV modulando válvula de controle para atingir setpoint.",
            "Uses discrete PID block with clamping anti-windup and derivative-on-PV modulating a control valve to track setpoint.",
            ["SENSOR_TAG", "VALVE"]),
        new(AssistedStrategyId.PermissiveInterlockPump, "STR-06",
            "Partida com Permissivos e Intertravamento",
            "Permissive Interlock Pump Start",
            "Verifica energia 400V, ausência de falha e nível mínimo de sucção antes de liberar o acionamento da bomba.",
            "Checks 400V power, no fault, and minimum suction level before permitting pump start.",
            ["SRC_TANK", "PUMP"])
    ];

    /// <summary>
    /// Creates a reusable FBD template using explicit tag placeholders (never hardcoding project equipment IDs!).
    /// </summary>
    public static FbdProgramTemplate CreateTemplate(AssistedStrategyId strategy, double lowPct = 20.0, double highPct = 80.0, double delaySec = 2.0, double setpoint = 60.0)
    {
        FbdProgramDefinition p = new($"tpl.{strategy.ToString().ToLowerInvariant()}", strategy.ToString(), $"Template {strategy}", templateOriginId: strategy.ToString());
        TransactionalFbdEditor ed = new(p);

        switch (strategy)
        {
            case AssistedStrategyId.AutoTankTransfer:
            {
                string srcIn = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(40, 40), "LVL_ORIGEM", new FbdBlockParameters(TagId: "{{SRC_TANK}}.fill_pct"))).AffectedId!;
                string dstIn = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(40, 140), "LVL_DESTINO", new FbdBlockParameters(TagId: "{{DST_TANK}}.fill_pct"))).AffectedId!;
                string minConst = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.ConstReal, new Vec2D(40, 240), "MIN_15%", new FbdBlockParameters(RealConst: 15.0))).AffectedId!;
                string srcOk = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Ge, new Vec2D(220, 60), "ORIGEM_OK")).AffectedId!;
                string dstNeed = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.OnOffControl, new Vec2D(220, 150), "HIST_DEST", new FbdBlockParameters(LowThreshold: lowPct, HighThreshold: highPct, ReverseActing: true))).AffectedId!;
                string andPerm = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.And, new Vec2D(400, 100), "PERM_TRANSF")).AffectedId!;
                string drv = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.PumpDrive, new Vec2D(570, 100), "CMD_BOMBA", new FbdBlockParameters(TagId: "{{PUMP}}.cmd_run", SecondaryTagId: "{{PUMP}}.cmd_speed"))).AffectedId!;

                ed.Execute(new AddFbdWireCommand(srcIn, "VAL", srcOk, "IN1"));
                ed.Execute(new AddFbdWireCommand(minConst, "OUT", srcOk, "IN2"));
                ed.Execute(new AddFbdWireCommand(dstIn, "VAL", dstNeed, "PV"));
                ed.Execute(new AddFbdWireCommand(srcOk, "OUT", andPerm, "IN1"));
                ed.Execute(new AddFbdWireCommand(dstNeed, "OUT", andPerm, "IN2"));
                ed.Execute(new AddFbdWireCommand(andPerm, "OUT", drv, "RUN"));
                return new(p.ProgramId, "1.0.0", "Transferência Automática", "Auto Tank Transfer", p.Description, ["SRC_TANK", "DST_TANK", "PUMP"], p);
            }
            case AssistedStrategyId.LevelHysteresisControl:
            {
                string dstIn = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(40, 80), "LVL_TANQUE", new FbdBlockParameters(TagId: "{{DST_TANK}}.fill_pct"))).AffectedId!;
                string ctrl = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.OnOffControl, new Vec2D(240, 80), "CTRL_NIVEL", new FbdBlockParameters(LowThreshold: lowPct, HighThreshold: highPct, ReverseActing: true))).AffectedId!;
                string drv = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.PumpDrive, new Vec2D(460, 80), "CMD_BOMBA", new FbdBlockParameters(TagId: "{{PUMP}}.cmd_run"))).AffectedId!;

                ed.Execute(new AddFbdWireCommand(dstIn, "VAL", ctrl, "PV"));
                ed.Execute(new AddFbdWireCommand(ctrl, "OUT", drv, "RUN"));
                return new(p.ProgramId, "1.0.0", "Controle Histerese", "Level Hysteresis", p.Description, ["DST_TANK", "PUMP"], p);
            }
            case AssistedStrategyId.DualPumpAlternation:
            {
                // Self-resetting TON oscillator -> R_TRIG -> Toggle feedback via DelayMemory + XOR -> Pump A / NOT -> Pump B!
                string srcIn = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(30, 30), "LVL_SUC", new FbdBlockParameters(TagId: "{{SRC_TANK}}.fill_pct"))).AffectedId!;
                string minC = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.ConstReal, new Vec2D(30, 110), "MIN_12%", new FbdBlockParameters(RealConst: 12.0))).AffectedId!;
                string srcOk = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Ge, new Vec2D(190, 50), "SUC_OK")).AffectedId!;

                string delayLoop = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.DelayMemory, new Vec2D(190, 170), "Z_PULSE", new FbdBlockParameters(SafeOutputBool: false))).AffectedId!;
                string notDone = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Not, new Vec2D(340, 170), "REARM")).AffectedId!;
                string tonAlt = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Ton, new Vec2D(480, 170), "TON_ALT", new FbdBlockParameters(PresetTimeSec: delaySec))).AffectedId!;
                string toggleMem = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.DelayMemory, new Vec2D(480, 290), "MEM_LEAD", new FbdBlockParameters(SafeOutputBool: false))).AffectedId!;
                string xorToggle = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Xor, new Vec2D(640, 220), "ALT_XOR")).AffectedId!;

                string notB = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Not, new Vec2D(790, 270), "SEL_B")).AffectedId!;
                string drvA = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.PumpDrive, new Vec2D(940, 110), "CMD_P_A", new FbdBlockParameters(TagId: "{{PUMP_A}}.cmd_run"))).AffectedId!;
                string drvB = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.PumpDrive, new Vec2D(940, 250), "CMD_P_B", new FbdBlockParameters(TagId: "{{PUMP_B}}.cmd_run"))).AffectedId!;

                ed.Execute(new AddFbdWireCommand(srcIn, "VAL", srcOk, "IN1"));
                ed.Execute(new AddFbdWireCommand(minC, "OUT", srcOk, "IN2"));
                ed.Execute(new AddFbdWireCommand(tonAlt, "Q", delayLoop, "IN"));
                ed.Execute(new AddFbdWireCommand(delayLoop, "OUT", notDone, "IN"));
                ed.Execute(new AddFbdWireCommand(notDone, "OUT", tonAlt, "IN"));
                ed.Execute(new AddFbdWireCommand(tonAlt, "Q", xorToggle, "IN1"));
                ed.Execute(new AddFbdWireCommand(toggleMem, "OUT", xorToggle, "IN2"));
                ed.Execute(new AddFbdWireCommand(xorToggle, "OUT", toggleMem, "IN"));
                ed.Execute(new AddFbdWireCommand(xorToggle, "OUT", notB, "IN"));

                ed.Execute(new AddFbdWireCommand(xorToggle, "OUT", drvA, "RUN"));
                ed.Execute(new AddFbdWireCommand(srcOk, "OUT", drvA, "PERM"));
                ed.Execute(new AddFbdWireCommand(notB, "OUT", drvB, "RUN"));
                ed.Execute(new AddFbdWireCommand(srcOk, "OUT", drvB, "PERM"));
                return new(p.ProgramId, "1.0.0", "Alternância de Bombas", "Dual Pump Alternation", p.Description, ["SRC_TANK", "PUMP_A", "PUMP_B"], p);
            }
            case AssistedStrategyId.StartStopSequencing:
            {
                string srcIn = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(40, 60), "LVL_SUC", new FbdBlockParameters(TagId: "{{SRC_TANK}}.fill_pct"))).AffectedId!;
                string minC = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.ConstReal, new Vec2D(40, 150), "MIN_15%", new FbdBlockParameters(RealConst: 15.0))).AffectedId!;
                string req = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Ge, new Vec2D(210, 80), "START_REQ")).AffectedId!;
                string openConst = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.ConstReal, new Vec2D(210, 190), "ABERT_100%", new FbdBlockParameters(RealConst: 1.0))).AffectedId!;
                string vDrv = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.ValveDrive, new Vec2D(400, 180), "SEQ_VALV", new FbdBlockParameters(TagId: "{{VALVE}}.cmd_open", SafeOutputReal: 0.0))).AffectedId!;
                string tonStart = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Ton, new Vec2D(400, 60), "TON_PARTIDA", new FbdBlockParameters(PresetTimeSec: delaySec))).AffectedId!;
                string pDrv = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.PumpDrive, new Vec2D(590, 60), "SEQ_BOMBA", new FbdBlockParameters(TagId: "{{PUMP}}.cmd_run"))).AffectedId!;

                ed.Execute(new AddFbdWireCommand(srcIn, "VAL", req, "IN1"));
                ed.Execute(new AddFbdWireCommand(minC, "OUT", req, "IN2"));
                ed.Execute(new AddFbdWireCommand(openConst, "OUT", vDrv, "OPEN"));
                ed.Execute(new AddFbdWireCommand(req, "OUT", vDrv, "PERM"));
                ed.Execute(new AddFbdWireCommand(req, "OUT", tonStart, "IN"));
                ed.Execute(new AddFbdWireCommand(tonStart, "Q", pDrv, "RUN"));
                ed.Execute(new AddFbdWireCommand(req, "OUT", pDrv, "PERM"));
                return new(p.ProgramId, "1.0.0", "Sequenciamento Partida", "Start/Stop Sequencing", p.Description, ["SRC_TANK", "VALVE", "PUMP"], p);
            }
            case AssistedStrategyId.PressureOrFlowPidControl:
            {
                string sp = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.ConstReal, new Vec2D(40, 40), "SP_PROCESSO", new FbdBlockParameters(RealConst: setpoint))).AffectedId!;
                string pv = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(40, 140), "PV_SENSOR", new FbdBlockParameters(TagId: "{{SENSOR_TAG}}"))).AffectedId!;
                string pid = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.PidDiscrete, new Vec2D(260, 80), "PID_MALHA",
                    new FbdBlockParameters(Kp: 0.015, Ki: 0.008, Kd: 0.001, OutMin: 0.15, OutMax: 1.0, SafeOutputReal: 0.5))).AffectedId!;
                string vDrv = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.ValveDrive, new Vec2D(500, 80), "MOD_VALV", new FbdBlockParameters(TagId: "{{VALVE}}.cmd_open", SafeOutputReal: 0.5))).AffectedId!;

                ed.Execute(new AddFbdWireCommand(sp, "OUT", pid, "SP"));
                ed.Execute(new AddFbdWireCommand(pv, "VAL", pid, "PV"));
                ed.Execute(new AddFbdWireCommand(pid, "MV", vDrv, "OPEN"));
                return new(p.ProgramId, "1.0.0", "Controle PID Discreto", "Discrete PID Control", p.Description, ["SENSOR_TAG", "VALVE"], p);
            }
            default: // PermissiveInterlockPump
            {
                string srcIn = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(40, 40), "LVL_SUC", new FbdBlockParameters(TagId: "{{SRC_TANK}}.fill_pct"))).AffectedId!;
                string pwrIn = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(40, 130), "ENERGIA_OK", new FbdBlockParameters(TagId: "{{PUMP}}.powered"))).AffectedId!;
                string fltIn = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(40, 220), "FALHA_BOMBA", new FbdBlockParameters(TagId: "{{PUMP}}.fault"))).AffectedId!;
                string minC = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.ConstReal, new Vec2D(40, 310), "MIN_15%", new FbdBlockParameters(RealConst: 15.0))).AffectedId!;

                string lvlOk = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Ge, new Vec2D(220, 60), "NIVEL_OK")).AffectedId!;
                string noFault = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Not, new Vec2D(220, 220), "SEM_FALHA")).AffectedId!;
                string and1 = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.And, new Vec2D(390, 90), "PERM_1")).AffectedId!;
                string and2 = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.And, new Vec2D(540, 140), "PERM_TOTAL")).AffectedId!;
                string drv = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.PumpDrive, new Vec2D(710, 140), "CMD_BOMBA", new FbdBlockParameters(TagId: "{{PUMP}}.cmd_run"))).AffectedId!;

                ed.Execute(new AddFbdWireCommand(srcIn, "VAL", lvlOk, "IN1"));
                ed.Execute(new AddFbdWireCommand(minC, "OUT", lvlOk, "IN2"));
                ed.Execute(new AddFbdWireCommand(fltIn, "VAL", noFault, "IN"));
                ed.Execute(new AddFbdWireCommand(lvlOk, "OUT", and1, "IN1"));
                ed.Execute(new AddFbdWireCommand(pwrIn, "VAL", and1, "IN2"));
                ed.Execute(new AddFbdWireCommand(and1, "OUT", and2, "IN1"));
                ed.Execute(new AddFbdWireCommand(noFault, "OUT", and2, "IN2"));
                ed.Execute(new AddFbdWireCommand(and2, "OUT", drv, "RUN"));
                ed.Execute(new AddFbdWireCommand(and2, "OUT", drv, "PERM"));
                return new(p.ProgramId, "1.0.0", "Partida com Permissivos", "Permissive Interlock Start", p.Description, ["SRC_TANK", "PUMP"], p);
            }
        }
    }

    /// <summary>
    /// Instantiates a reusable FBD template onto a specific IndustrialProject & controller with explicit tag remapping.
    /// Rejects missing placeholders or references to nonexistent equipments!
    /// </summary>
    public static (bool Succeeded, FbdProgramDefinition? Program, string ErrorMessage) InstantiateTemplateWithRemapping(
        FbdProgramTemplate template,
        IndustrialProject targetProject,
        string targetControllerId,
        IReadOnlyDictionary<string, string> placeholderToEntityOrTag)
    {
        if (!targetProject.TryGetEquipment(targetControllerId, out _))
            return (false, null, $"Target controller '{targetControllerId}' does not exist in project.");

        foreach (string req in template.RequiredPlaceholders)
        {
            if (!placeholderToEntityOrTag.TryGetValue(req, out string? mapped) || string.IsNullOrWhiteSpace(mapped))
                return (false, null, $"Missing tag mapping for placeholder '{req}'.");

            // Validate referenced equipment exists in targetProject!
            string equipId = mapped.Contains('.') && !targetProject.TryGetEquipment(mapped, out _)
                ? mapped[..mapped.LastIndexOf('.')]
                : mapped;
            if (!targetProject.TryGetEquipment(equipId, out _))
                return (false, null, $"Mapped equipment '{equipId}' for placeholder '{req}' does not exist in project.");
        }

        FbdProgramDefinition clone = template.PrototypeProgram.DeepClone(
            newProgramId: $"prog.{targetControllerId}.{template.TemplateId}",
            newName: $"{template.NamePt} ({targetControllerId})");
        clone.BoundControllerId = targetControllerId;
        clone.TemplateOriginId = $"{template.TemplateId}@{template.Version}";

        foreach (FbdBlockNode b in clone.Blocks)
        {
            string? t1 = ReplacePlaceholders(b.Parameters.TagId, placeholderToEntityOrTag);
            string? t2 = ReplacePlaceholders(b.Parameters.SecondaryTagId, placeholderToEntityOrTag);
            b.Parameters = b.Parameters with { TagId = t1, SecondaryTagId = t2 };
        }

        return (true, clone, "");
    }

    private static string? ReplacePlaceholders(string? raw, IReadOnlyDictionary<string, string> map)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw;
        string s = raw;
        foreach (var kv in map)
        {
            s = s.Replace("{{" + kv.Key + "}}", kv.Value, StringComparison.Ordinal);
        }
        return s;
    }
}
