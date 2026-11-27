using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Application.Automation;

public enum AutomationChallengeId
{
    A01_PermissivePumpStart = 1,
    A02_TankLevelControl = 2,
    A03_SequencingWithTimer = 3,
    A04_DualPumpAlternation = 4,
    A05_ManualAndAutoControl = 5,
    A06_FaultAndAlarmHandling = 6,
    A07_MultiUnitConcurrentPlcs = 7
}

public sealed record AutomationChallengeDefinition(
    AutomationChallengeId Id,
    string Code,
    string TitlePt,
    string TitleEn,
    string BriefPt,
    string BriefEn,
    string TipPt,
    string TipEn);

public sealed record AutomationChallengeCriterion(
    string LabelPt,
    string LabelEn,
    bool Passed,
    string MeasuredText);

public sealed record AutomationChallengeResult(
    AutomationChallengeId ChallengeId,
    bool AllPassed,
    IReadOnlyList<AutomationChallengeCriterion> Criteria,
    string SummaryPt,
    string SummaryEn);

/// <summary>
/// Seven open-ended M4 Automation Challenges (A01..A07, Section 21).
/// Every challenge runs real FBD compilation + deterministic AutomationExecutionEngine + M2 ISC Hydraulics.
/// Any player-designed FBD program satisfying the objective physical & logical criteria passes!
/// </summary>
public static class AutomationChallengeLibrary
{
    public static IReadOnlyList<AutomationChallengeDefinition> All { get; } =
    [
        new(AutomationChallengeId.A01_PermissivePumpStart, "A01",
            "A01 — Partida Automática com Permissivos", "A01 — Automatic Pump Start with Permissives",
            "Programe o CLP para ligar a bomba somente quando o tanque origem tiver nível ≥ 15%, energia 400V ativa e sem falha.",
            "Program the PLC to start the pump only when source tank level ≥ 15%, 400V power is healthy, and no pump fault exists.",
            "Use blocos TAG_IN (fill_pct, powered, fault), GE, NOT, AND e DRV_PUMP — ou aplique a estratégia STR-06 como ponto de partida.",
            "Use TAG_IN (fill_pct, powered, fault), GE, NOT, AND, and DRV_PUMP — or apply assisted strategy STR-06 to inspect and edit."),
        new(AutomationChallengeId.A02_TankLevelControl, "A02",
            "A02 — Controle de Nível entre Dois Tanques", "A02 — Tank-to-Tank Level Control",
            "Automatize a transferência entre dois tanques mantendo o tanque destino ≤ 85% sem transbordamento e transferindo ≥ 1,5 m³.",
            "Automate tank-to-tank transfer keeping receiver tank ≤ 85% with zero overflow while transferring ≥ 1.5 m³.",
            "Use CTRL_ONOFF (histerese reversa) ou comparadores + SR/RS monitorando o nível do tanque destino.",
            "Use CTRL_ONOFF (reverse hysteresis) or comparators + SR/RS monitoring destination tank level."),
        new(AutomationChallengeId.A03_SequencingWithTimer, "A03",
            "A03 — Temporização e Sequenciamento", "A03 — Equipment Timing & Sequencing",
            "Sequencie a partida abrindo a válvula de controle primeiro e aguardando um temporizador TON antes de ligar a bomba.",
            "Sequence startup by opening the control valve first and waiting a TON timer delay before starting the pump.",
            "Conecte a condição de partida à DRV_VALVE e a um bloco TON (PT ≥ 2 s), ligando a saída Q do TON na entrada RUN da DRV_PUMP.",
            "Wire startup enable to DRV_VALVE and a TON timer (PT ≥ 2 s), feeding TON.Q into DRV_PUMP.RUN."),
        new(AutomationChallengeId.A04_DualPumpAlternation, "A04",
            "A04 — Alternância de Duas Bombas", "A04 — Dual-Pump Alternation",
            "Programe o CLP para alternar automaticamente a operação entre duas bombas em paralelo durante o ciclo de bombeamento.",
            "Program the PLC to automatically alternate operation between two parallel pumps over time.",
            "Combine TON + Z_DELAY + XOR (ou estratégia STR-03) para alternar o comando entre P-A e P-B.",
            "Combine TON + Z_DELAY + XOR (or strategy STR-03) to toggle lead duty between P-A and P-B."),
        new(AutomationChallengeId.A05_ManualAndAutoControl, "A05",
            "A05 — Controle Manual e Automático", "A05 — Manual & Automatic Control",
            "Valide que a planta opera em modo Automático pelo CLP e responde deterministicamente quando um equipamento passa para Manual.",
            "Verify the plant runs automatically under PLC control and obeys deterministic operator override when switched to Manual.",
            "Configure uma lógica ativa para a bomba; o avaliador testará operação em Auto e sobreposição em Manual.",
            "Build an active pump logic; the evaluator verifies both Auto PLC control and Manual operator override arbitration."),
        new(AutomationChallengeId.A06_FaultAndAlarmHandling, "A06",
            "A06 — Detecção de Falhas e Alarmes", "A06 — Fault Detection & Alarm Handling",
            "Garanta que uma falha injetada na bomba ou sensor gere alarme determinístico reconhecível e desligue/proteja o acionamento.",
            "Ensure an injected pump or sensor fault raises a deterministic acknowledgeable alarm and drives a safe response.",
            "Inclua leitura de falha (pump.fault) nos permissivos do CLP e valide o alarme no Supervisório.",
            "Include pump.fault in your PLC interlock permissives and verify alarm activation in the HMI."),
        new(AutomationChallengeId.A07_MultiUnitConcurrentPlcs, "A07",
            "A07 — Unidades Independentes Simultâneas", "A07 — Concurrent Multi-Unit PLCs",
            "Opere simultaneamente ao menos 2 unidades industriais com 2 CLPs independentes (inclusive em frequências diferentes).",
            "Simultaneously run at least 2 industrial units controlled by 2 independent PLCs (including distinct scan frequencies).",
            "Adicione um CLP por unidade (ex.: VC-100 @ 2 Hz e VC-300 @ 5 Hz) e programe cada unidade independentemente.",
            "Install one PLC per unit (e.g., VC-100 @ 2 Hz and VC-300 @ 5 Hz) and program each unit independently.")
    ];

    public static AutomationChallengeDefinition GetDefinition(AutomationChallengeId id) => All.First(c => c.Id == id);

    public static IndustrialProject CreateStarterProject(AutomationChallengeId id, IndustrialCatalog catalog, bool includeReferenceStrategy = false)
    {
        IndustrialProject proj = IndustrialProject.CreateEmpty($"Desafio {GetDefinition(id).Code} — {GetDefinition(id).TitlePt}");
        TransactionalProjectEditor ed = new(proj, catalog);

        switch (id)
        {
            case AutomationChallengeId.A01_PermissivePumpStart:
            case AutomationChallengeId.A05_ManualAndAutoControl:
            case AutomationChallengeId.A06_FaultAndAlarmHandling:
            {
                string tk1 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(-8, 0, 0)), "TK-Origem",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 15.0))).AffectedEntityId!;
                string pm = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(-1, 0, 0)), "P-101",
                    new EquipmentParameterOverrides(PumpInitialRunning: false, PumpPowered: true))).AffectedEntityId!;
                string tk2 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(8, 0, 0)), "TK-Destino",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 3.0))).AffectedEntityId!;
                string plc = ed.Execute(new AddEquipmentCommand("cat.plc.compact_vc100", "FAC-01", new SpatialTransform(new Vec3D(-1, 0, 4)), "CLP-01 VC-100")).AffectedEntityId!;
                ed.Execute(new CreateConnectionCommand(tk1, "outlet", pm, "suction", "cat.pipe.steel_dn150"));
                ed.Execute(new CreateConnectionCommand(pm, "discharge", tk2, "inlet", "cat.pipe.steel_dn150"));

                if (includeReferenceStrategy)
                {
                    var tpl = AutomationStrategyLibrary.CreateTemplate(AssistedStrategyId.PermissiveInterlockPump);
                    var inst = AutomationStrategyLibrary.InstantiateTemplateWithRemapping(tpl, proj, plc, new Dictionary<string, string> { ["SRC_TANK"] = tk1, ["PUMP"] = pm });
                    proj.AddOrReplaceProgram(inst.Program!);
                }
                break;
            }
            case AutomationChallengeId.A02_TankLevelControl:
            {
                string tk1 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_40m3", "FAC-01", new SpatialTransform(new Vec3D(-9, 0, 0)), "TK-Suprimento",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 35.0))).AffectedEntityId!;
                string pm = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(-1, 0, 0)), "P-Transf",
                    new EquipmentParameterOverrides(PumpInitialRunning: false))).AffectedEntityId!;
                string tk2 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(8, 0, 0)), "TK-Receptor",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 11.0))).AffectedEntityId!;
                string plc = ed.Execute(new AddEquipmentCommand("cat.plc.compact_vc100", "FAC-01", new SpatialTransform(new Vec3D(-1, 0, 4)), "CLP-Nivel")).AffectedEntityId!;
                ed.Execute(new CreateConnectionCommand(tk1, "outlet", pm, "suction", "cat.pipe.steel_dn150"));
                ed.Execute(new CreateConnectionCommand(pm, "discharge", tk2, "inlet", "cat.pipe.steel_dn150"));

                if (includeReferenceStrategy)
                {
                    var tpl = AutomationStrategyLibrary.CreateTemplate(AssistedStrategyId.AutoTankTransfer, lowPct: 60.0, highPct: 78.0);
                    var inst = AutomationStrategyLibrary.InstantiateTemplateWithRemapping(tpl, proj, plc, new Dictionary<string, string> { ["SRC_TANK"] = tk1, ["DST_TANK"] = tk2, ["PUMP"] = pm });
                    proj.AddOrReplaceProgram(inst.Program!);
                }
                break;
            }
            case AutomationChallengeId.A03_SequencingWithTimer:
            {
                string tk1 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(-9, 0, 0)), "TK-Origem",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 16.0))).AffectedEntityId!;
                string pm = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(-2, 0, 0)), "P-Seq",
                    new EquipmentParameterOverrides(PumpInitialRunning: false))).AffectedEntityId!;
                string vl = ed.Execute(new AddEquipmentCommand("cat.valve.control_globe_dn150", "FAC-01", new SpatialTransform(new Vec3D(3, 0, 0)), "FV-Seq",
                    new EquipmentParameterOverrides(ValveOpening: 0.0))).AffectedEntityId!;
                string tk2 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(10, 0, 0)), "TK-Destino",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 3.0))).AffectedEntityId!;
                string plc = ed.Execute(new AddEquipmentCommand("cat.plc.modular_vc300", "FAC-01", new SpatialTransform(new Vec3D(0, 0, 4)), "CLP-Seq VC-300")).AffectedEntityId!;
                ed.Execute(new CreateConnectionCommand(tk1, "outlet", pm, "suction", "cat.pipe.steel_dn150"));
                ed.Execute(new CreateConnectionCommand(pm, "discharge", vl, "inlet", "cat.pipe.steel_dn150"));
                ed.Execute(new CreateConnectionCommand(vl, "outlet", tk2, "inlet", "cat.pipe.steel_dn150"));

                if (includeReferenceStrategy)
                {
                    var tpl = AutomationStrategyLibrary.CreateTemplate(AssistedStrategyId.StartStopSequencing, delaySec: 2.0);
                    var inst = AutomationStrategyLibrary.InstantiateTemplateWithRemapping(tpl, proj, plc, new Dictionary<string, string> { ["SRC_TANK"] = tk1, ["VALVE"] = vl, ["PUMP"] = pm });
                    proj.AddOrReplaceProgram(inst.Program!);
                }
                break;
            }
            case AutomationChallengeId.A04_DualPumpAlternation:
            {
                string tk = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_40m3", "FAC-01", new SpatialTransform(new Vec3D(-12, 0, 0)), "TK-Sucção",
                    new EquipmentParameterOverrides(TankInitialVolumeM3: 36.0))).AffectedEntityId!;
                string t1 = ed.Execute(new AddEquipmentCommand("cat.fitting.tee_manifold_dn150", "FAC-01", new SpatialTransform(new Vec3D(-7, 0, 0)), "TEE-Suc")).AffectedEntityId!;
                string pA = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(-2, 0, -3)), "P-A",
                    new EquipmentParameterOverrides(PumpInitialRunning: false))).AffectedEntityId!;
                string pB = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(-2, 0, 3)), "P-B",
                    new EquipmentParameterOverrides(PumpInitialRunning: false))).AffectedEntityId!;
                string ckA = ed.Execute(new AddEquipmentCommand("cat.valve.check_dn150", "FAC-01", new SpatialTransform(new Vec3D(3, 0, -3)), "CK-A")).AffectedEntityId!;
                string ckB = ed.Execute(new AddEquipmentCommand("cat.valve.check_dn150", "FAC-01", new SpatialTransform(new Vec3D(3, 0, 3)), "CK-B")).AffectedEntityId!;
                string t2 = ed.Execute(new AddEquipmentCommand("cat.fitting.tee_manifold_dn150", "FAC-01", new SpatialTransform(new Vec3D(7, 0, 0)), "TEE-Dis")).AffectedEntityId!;
                string dst = ed.Execute(new AddEquipmentCommand("cat.boundary.process_consumer", "FAC-01", new SpatialTransform(new Vec3D(13, 0, 0)), "Consumidor",
                    new EquipmentParameterOverrides(ConsumerDemandM3s: 0.015))).AffectedEntityId!;
                string plc = ed.Execute(new AddEquipmentCommand("cat.plc.modular_vc300", "FAC-01", new SpatialTransform(new Vec3D(-2, 0, 7)), "CLP-Alt VC-300")).AffectedEntityId!;

                ed.Execute(new CreateConnectionCommand(tk, "outlet", t1, "port_a", "cat.pipe.steel_dn200"));
                ed.Execute(new CreateConnectionCommand(t1, "port_b", pA, "suction", "cat.pipe.steel_dn150"));
                ed.Execute(new CreateConnectionCommand(t1, "port_branch", pB, "suction", "cat.pipe.steel_dn150"));
                ed.Execute(new CreateConnectionCommand(pA, "discharge", ckA, "inlet", "cat.pipe.steel_dn150"));
                ed.Execute(new CreateConnectionCommand(pB, "discharge", ckB, "inlet", "cat.pipe.steel_dn150"));
                ed.Execute(new CreateConnectionCommand(ckA, "outlet", t2, "port_a", "cat.pipe.steel_dn150"));
                ed.Execute(new CreateConnectionCommand(ckB, "outlet", t2, "port_branch", "cat.pipe.steel_dn150"));
                ed.Execute(new CreateConnectionCommand(t2, "port_b", dst, "inlet", "cat.pipe.steel_dn200"));

                if (includeReferenceStrategy)
                {
                    var tpl = AutomationStrategyLibrary.CreateTemplate(AssistedStrategyId.DualPumpAlternation, delaySec: 3.0);
                    var inst = AutomationStrategyLibrary.InstantiateTemplateWithRemapping(tpl, proj, plc, new Dictionary<string, string> { ["SRC_TANK"] = tk, ["PUMP_A"] = pA, ["PUMP_B"] = pB });
                    proj.AddOrReplaceProgram(inst.Program!);
                }
                break;
            }
            case AutomationChallengeId.A07_MultiUnitConcurrentPlcs:
            {
                ed.Execute(new AddFacilityCommand("Unidade 02", new Vec3D(0, 0, 14)));
                string tk1 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(-8, 0, -4)), "TK-U1-A", new EquipmentParameterOverrides(TankInitialVolumeM3: 15.0))).AffectedEntityId!;
                string p1 = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(0, 0, -4)), "P-U1", new EquipmentParameterOverrides(PumpInitialRunning: false))).AffectedEntityId!;
                string d1 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(8, 0, -4)), "TK-U1-B", new EquipmentParameterOverrides(TankInitialVolumeM3: 3.0))).AffectedEntityId!;
                string plc1 = ed.Execute(new AddEquipmentCommand("cat.plc.compact_vc100", "FAC-01", new SpatialTransform(new Vec3D(0, 0, -8)), "CLP-U1 (2Hz)")).AffectedEntityId!;
                ed.Execute(new CreateConnectionCommand(tk1, "outlet", p1, "suction", "cat.pipe.steel_dn150"));
                ed.Execute(new CreateConnectionCommand(p1, "discharge", d1, "inlet", "cat.pipe.steel_dn150"));

                string tk2 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-02", new SpatialTransform(new Vec3D(-8, 0, 8)), "TK-U2-A", new EquipmentParameterOverrides(TankInitialVolumeM3: 15.0))).AffectedEntityId!;
                string p2 = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-02", new SpatialTransform(new Vec3D(0, 0, 8)), "P-U2", new EquipmentParameterOverrides(PumpInitialRunning: false))).AffectedEntityId!;
                string d2 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-02", new SpatialTransform(new Vec3D(8, 0, 8)), "TK-U2-B", new EquipmentParameterOverrides(TankInitialVolumeM3: 3.0))).AffectedEntityId!;
                string plc2 = ed.Execute(new AddEquipmentCommand("cat.plc.modular_vc300", "FAC-02", new SpatialTransform(new Vec3D(0, 0, 12)), "CLP-U2 (5Hz)")).AffectedEntityId!;
                ed.Execute(new CreateConnectionCommand(tk2, "outlet", p2, "suction", "cat.pipe.steel_dn150"));
                ed.Execute(new CreateConnectionCommand(p2, "discharge", d2, "inlet", "cat.pipe.steel_dn150"));

                proj.SetControllerConfig(new ControllerProjectConfig(plc1, ScanHz: 2.0));
                proj.SetControllerConfig(new ControllerProjectConfig(plc2, ScanHz: 5.0));

                if (includeReferenceStrategy)
                {
                    var tA = AutomationStrategyLibrary.CreateTemplate(AssistedStrategyId.AutoTankTransfer, 20.0, 80.0);
                    var i1 = AutomationStrategyLibrary.InstantiateTemplateWithRemapping(tA, proj, plc1, new Dictionary<string, string> { ["SRC_TANK"] = tk1, ["DST_TANK"] = d1, ["PUMP"] = p1 });
                    var i2 = AutomationStrategyLibrary.InstantiateTemplateWithRemapping(tA, proj, plc2, new Dictionary<string, string> { ["SRC_TANK"] = tk2, ["DST_TANK"] = d2, ["PUMP"] = p2 });
                    proj.AddOrReplaceProgram(i1.Program!);
                    proj.AddOrReplaceProgram(i2.Program!);
                }
                break;
            }
        }

        ed.ClearHistory();
        return proj;
    }

    public static AutomationChallengeResult Evaluate(AutomationChallengeId id, IndustrialProject project, IndustrialCatalog catalog)
    {
        ProjectAutomationCompilationResult comp = ProjectToAutomationCompiler.CompileAll(project, catalog, seed: 20260501UL, tickDtSeconds: 0.5);
        List<AutomationChallengeCriterion> criteria = [];

        if (!comp.HydraulicSucceeded || comp.AutomationEngine is null || comp.AutomationEngine.Controllers.Count == 0)
        {
            criteria.Add(new("Projeto + CLP compilam sem erros", "Project + PLC compile cleanly", false,
                comp.AutomationEngine?.Controllers.Count == 0 ? "Nenhum CLP instalado" : "Erro de compilação"));
            return new(id, false, criteria, "Adicione um CLP virtual e compile um programa FBD válido.", "Add a virtual PLC and compile a valid FBD program.");
        }

        AutomationExecutionEngine eng = comp.AutomationEngine;
        criteria.Add(new("Programa(s) FBD compilados", "FBD program(s) compiled", comp.AllControllersCompiled,
            $"{eng.Controllers.Count} CLP(s), {eng.Controllers.Sum(c => c.CompiledPlan?.Steps.Length ?? 0)} blocos"));

        if (!comp.AllControllersCompiled)
        {
            return new(id, false, criteria, "Corrija os erros de compilação no Editor FBD.", "Fix FBD compilation errors first.");
        }

        bool allMassOk = true;
        switch (id)
        {
            case AutomationChallengeId.A01_PermissivePumpStart:
            {
                for (int t = 0; t < 16; t++) { eng.StepCoSimulationTick(); allMassOk &= AllMassConserved(eng); }
                var pump = project.Equipments.FirstOrDefault(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Pump);
                bool ranHealthy = pump is not null && eng.Registry.Read($"{pump.Id.Value}.running").BoolValue;
                // Now test permissive: force source tank low (5%) in commissioning or inject pump fault!
                eng.SetCommissioningMode(true);
                var srcTank = project.Equipments.FirstOrDefault(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Tank);
                if (srcTank is not null) eng.ForceCommissioningSignal($"{srcTank.Id.Value}.fill_pct", SignalValue.FromReal(5.0));
                for (int t = 0; t < 4; t++) eng.StepCoSimulationTick();
                bool stoppedOnLow = pump is not null && !eng.Registry.Read($"{pump.Id.Value}.running").BoolValue;
                eng.SetCommissioningMode(false);

                criteria.Add(new("Bomba parte automaticamente com permissivos OK", "Pump starts automatically when healthy", ranHealthy, ranHealthy ? "ON" : "OFF"));
                criteria.Add(new("Bomba desliga se permissivo de nível falhar", "Pump stops on low-level permissive loss", stoppedOnLow, stoppedOnLow ? "INTERLOCK OK" : "FAILED"));
                criteria.Add(new("Conservação de massa ISC", "ISC mass balance", allMassOk, allMassOk ? "PASS" : "FAIL"));
                break;
            }
            case AutomationChallengeId.A02_TankLevelControl:
            {
                var tanks = project.Equipments.Where(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Tank).ToList();
                double initDst = tanks.Count >= 2 ? eng.Registry.Read($"{tanks[1].Id.Value}.volume_m3").RealValue : 0.0;
                double maxDstPct = 0.0;
                bool anyOverflow = false;
                for (int t = 0; t < 120; t++)
                {
                    eng.StepCoSimulationTick();
                    allMassOk &= AllMassConserved(eng);
                    if (tanks.Count >= 2)
                    {
                        double pct = eng.Registry.Read($"{tanks[1].Id.Value}.fill_pct").RealValue;
                        if (pct > maxDstPct) maxDstPct = pct;
                    }
                    foreach (var r in eng.LatestHydraulicResults.Values)
                        if (r.Tanks.Any(tk => tk.StepOverflowVolumeM3 > 1e-6)) anyOverflow = true;
                }
                double finalDst = tanks.Count >= 2 ? eng.Registry.Read($"{tanks[1].Id.Value}.volume_m3").RealValue : 0.0;
                double gained = finalDst - initDst;
                criteria.Add(new("Transferência automática ≥ 1,5 m³", "Automated transfer ≥ 1.5 m³", gained >= 1.5, $"+{gained:F2} m³"));
                criteria.Add(new("Nível destino controlado ≤ 85% sem transbordar", "Receiver level ≤ 85% with zero overflow", maxDstPct <= 86.0 && !anyOverflow, $"máx {maxDstPct:F1}%"));
                criteria.Add(new("Conservação de massa ISC", "ISC mass balance", allMassOk, allMassOk ? "PASS" : "FAIL"));
                break;
            }
            case AutomationChallengeId.A03_SequencingWithTimer:
            {
                bool hasTon = eng.Controllers.Any(c => c.ActiveProgram.Blocks.Any(b => b.Kind == FbdBlockKind.Ton));
                var pump = project.Equipments.FirstOrDefault(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Pump);
                var valve = project.Equipments.FirstOrDefault(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Valve);
                double? valveOpenTime = null;
                double? pumpStartTime = null;
                for (int t = 0; t < 20; t++)
                {
                    eng.StepCoSimulationTick();
                    allMassOk &= AllMassConserved(eng);
                    if (valve is not null && valveOpenTime is null && eng.Registry.Read($"{valve.Id.Value}.opening").RealValue > 0.5)
                        valveOpenTime = eng.CurrentSimTimeSec;
                    if (pump is not null && pumpStartTime is null && eng.Registry.Read($"{pump.Id.Value}.running").BoolValue)
                        pumpStartTime = eng.CurrentSimTimeSec;
                }
                bool seqOk = valveOpenTime.HasValue && pumpStartTime.HasValue && pumpStartTime.Value > valveOpenTime.Value + 0.4;
                criteria.Add(new("Temporizador TON presente no programa", "TON timer present in program", hasTon, hasTon ? "OK" : "Ausente"));
                criteria.Add(new("Válvula abre antes da partida da bomba", "Valve opens prior to pump start", seqOk, $"Valv@{valveOpenTime:F1}s → Pump@{pumpStartTime:F1}s"));
                criteria.Add(new("Conservação de massa ISC", "ISC mass balance", allMassOk, allMassOk ? "PASS" : "FAIL"));
                break;
            }
            case AutomationChallengeId.A04_DualPumpAlternation:
            {
                var pumps = project.Equipments.Where(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Pump).ToList();
                int pARuns = 0, pBRuns = 0, bothOff = 0;
                for (int t = 0; t < 36; t++)
                {
                    eng.StepCoSimulationTick();
                    allMassOk &= AllMassConserved(eng);
                    bool aOn = pumps.Count >= 1 && eng.Registry.Read($"{pumps[0].Id.Value}.running").BoolValue;
                    bool bOn = pumps.Count >= 2 && eng.Registry.Read($"{pumps[1].Id.Value}.running").BoolValue;
                    if (aOn && !bOn) pARuns++;
                    else if (bOn && !aOn) pBRuns++;
                    else if (!aOn && !bOn) bothOff++;
                }
                bool altOk = pARuns >= 3 && pBRuns >= 3;
                criteria.Add(new("Ambas as bombas alternaram ciclos ativos", "Both pumps alternated active duty", altOk, $"P-A:{pARuns} ticks | P-B:{pBRuns} ticks"));
                criteria.Add(new("Conservação de massa ISC", "ISC mass balance", allMassOk, allMassOk ? "PASS" : "FAIL"));
                break;
            }
            case AutomationChallengeId.A05_ManualAndAutoControl:
            {
                var pump = project.Equipments.FirstOrDefault(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Pump);
                for (int t = 0; t < 6; t++) { eng.StepCoSimulationTick(); allMassOk &= AllMassConserved(eng); }
                bool autoOn = pump is not null && eng.Registry.Read($"{pump.Id.Value}.running").BoolValue;
                // Switch equipment to Manual OFF and confirm arbitration overrides PLC deterministically!
                if (pump is not null)
                {
                    eng.SetEquipmentMode(pump.Id.Value, ControlOperationMode.Manual);
                    eng.SetManualCommand($"{pump.Id.Value}.cmd_run", SignalValue.FromBool(false));
                }
                for (int t = 0; t < 4; t++) { eng.StepCoSimulationTick(); allMassOk &= AllMassConserved(eng); }
                bool manOff = pump is not null && !eng.Registry.Read($"{pump.Id.Value}.running").BoolValue;
                criteria.Add(new("Operação automática ativa pelo CLP", "Automatic operation active via PLC", autoOn, autoOn ? "AUTO ON" : "OFF"));
                criteria.Add(new("Sobreposição determinística em Modo Manual", "Deterministic override in Manual Mode", manOff, manOff ? "MANUAL OFF OK" : "FAILED"));
                break;
            }
            case AutomationChallengeId.A06_FaultAndAlarmHandling:
            {
                var pump = project.Equipments.FirstOrDefault(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Pump);
                for (int t = 0; t < 6; t++) eng.StepCoSimulationTick();
                // Inject simulated pump fault directly into ISC!
                if (pump is not null && comp.HydraulicCompilation.BindingsByEquipmentId.TryGetValue(pump.Id.Value, out var bind) && bind.HydraulicLinkId is not null)
                {
                    eng.Hydraulics!.EnqueueCommand(bind.NetworkId, bind.HydraulicLinkId, HydraulicCommandKind.InjectEquipmentFault);
                }
                for (int t = 0; t < 6; t++) { eng.StepCoSimulationTick(); allMassOk &= AllMassConserved(eng); }
                bool alarmRaised = eng.AlarmManager.Alarms.Values.Any(a => a.Code == "EQUIP_FAULT" && a.State == AlarmLifecycleState.ActiveUnacked);
                bool pumpSafeOff = pump is not null && !eng.Registry.Read($"{pump.Id.Value}.running").BoolValue;
                int acked = eng.AlarmManager.AcknowledgeAll(eng.CurrentSimTimeSec);
                criteria.Add(new("Alarme determinístico de falha gerado e reconhecido", "Deterministic fault alarm raised & acked", alarmRaised && acked > 0, $"Alarmes:{eng.AlarmManager.ActiveCount}, Ack:{acked}"));
                criteria.Add(new("Bomba em estado seguro após falha", "Pump in safe stopped state after fault", pumpSafeOff, pumpSafeOff ? "SAFE OFF" : "RUNNING"));
                break;
            }
            case AutomationChallengeId.A07_MultiUnitConcurrentPlcs:
            {
                for (int t = 0; t < 20; t++) { eng.StepCoSimulationTick(); allMassOk &= AllMassConserved(eng); }
                int activePlcs = eng.Controllers.Count(c => c.ExecutedScans > 0 && c.RunState == PlcRunState.Run);
                bool distinctRates = eng.Controllers.Select(c => c.ScanHz).Distinct().Count() >= 2;
                int runningPumps = project.Equipments
                    .Where(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Pump)
                    .Count(p => eng.Registry.Read($"{p.Id.Value}.running").BoolValue);
                criteria.Add(new("≥ 2 CLPs executando em frequências distintas", "≥ 2 PLCs running at distinct scan rates", activePlcs >= 2 && distinctRates, $"{activePlcs} CLPs ({string.Join("/", eng.Controllers.Select(c => $"{c.ScanHz:F0}Hz"))})"));
                criteria.Add(new("≥ 2 unidades operando simultaneamente", "≥ 2 units operating simultaneously", runningPumps >= 2, $"{runningPumps} bombas ativas"));
                criteria.Add(new("Conservação de massa global ISC", "Global ISC mass balance", allMassOk, allMassOk ? "PASS" : "FAIL"));
                break;
            }
        }

        bool passed = criteria.All(c => c.Passed);
        return new(id, passed, criteria,
            passed ? $"Desafio {GetDefinition(id).Code} CONCLUÍDO com validação física e lógica real!" : $"Desafio {GetDefinition(id).Code} em andamento — ajuste a lógica FBD e reavalie.",
            passed ? $"Challenge {GetDefinition(id).Code} PASSED with real PLC + ISC validation!" : $"Challenge {GetDefinition(id).Code} in progress — refine your FBD logic and re-evaluate.");
    }

    private static bool AllMassConserved(AutomationExecutionEngine eng) =>
        eng.LatestHydraulicResults.Values.All(r => r.Converged && r.Audit.MassConservedWithinTolerance);
}
