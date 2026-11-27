using IndustrialEmpire.Application.Engineering;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Engineering;

namespace IndustrialEmpire.Application.Automation;

/// <summary>
/// Builds realistic automated plants for interactive M4 showcase, Visual QA, headless logic-only benchmarks
/// (1/100, 10/1000, 50/5000, 100/10000 blocks), and integrated M4 Godot+ISC+PLC scale benchmarks (25, 100, 500, 1000 eq).
/// </summary>
public static class AutomationBenchmarkFactory
{
    /// <summary>
    /// Creates an automated M4 Pilot Station: M3 Showcase Transfer Plant + VC-300 PLC running a real sequenced
    /// tank transfer & level control FBD program (valve open -> TON -> pump run with hysteresis & interlocks).
    /// </summary>
    public static IndustrialProject CreateAutomatedShowcaseProject(IndustrialCatalog catalog)
    {
        IndustrialProject proj = ProjectBenchmarkFactory.CreateShowcaseTransferProject(catalog);
        proj.Name = "Estação Automatizada M4 — CLP VC-300";
        proj.Description = "Instalação M3 automatizada com CLP VC-300 (5 Hz), sequenciamento TON, permissivos e controle de nível com histerese.";

        TransactionalProjectEditor ed = new(proj, catalog);
        string plcId = ed.Execute(new AddEquipmentCommand("cat.plc.modular_vc300", "FAC-01",
            new SpatialTransform(new Vec3D(2.2, 0.0, 3.8), new Vec3D(0, 180, 0)), "CLP-101 VC-300")).AffectedEntityId!;

        string tkFeed = proj.Equipments.First(e => e.DisplayName.Contains("TK-101")).Id.Value;
        string tkRecv = proj.Equipments.First(e => e.DisplayName.Contains("TK-102")).Id.Value;
        string pump = proj.Equipments.First(e => e.DisplayName.Contains("P-101")).Id.Value;
        string valve = proj.Equipments.First(e => e.DisplayName.Contains("FV-101")).Id.Value;
        string mcc = proj.Equipments.First(e => e.DisplayName.Contains("CCM-101")).Id.Value;
        string lt1 = proj.Equipments.First(e => e.DisplayName.Contains("LT-101")).Id.Value;

        ed.Execute(new CreateConnectionCommand(mcc, "power_out_2", plcId, "power_in"));
        ed.Execute(new CreateConnectionCommand(lt1, "signal_in", plcId, "signal_bus"));

        // Build a rich real FBD program combining permissives, hysteresis level control, TON start sequencing, and valve/pump drives!
        FbdProgramDefinition prog = new($"prog.{plcId}", "Controle Automático Transferência M4",
            "Sequenciamento de válvula + TON (2s) + histerese de nível (30%..80%) + permissivo de sucção.", plcId);
        TransactionalFbdEditor fbd = new(prog);

        string bSrc = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(20, 20), "TK101_LVL", new FbdBlockParameters(TagId: $"{tkFeed}.fill_pct"))).AffectedId!;
        string bDst = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(20, 110), "TK102_LVL", new FbdBlockParameters(TagId: $"{tkRecv}.fill_pct"))).AffectedId!;
        string bFlt = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(20, 200), "P101_FALHA", new FbdBlockParameters(TagId: $"{pump}.fault"))).AffectedId!;
        string bMin = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.ConstReal, new Vec2D(20, 290), "MIN_15%", new FbdBlockParameters(RealConst: 15.0))).AffectedId!;
        string bOpenC = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.ConstReal, new Vec2D(20, 370), "ABERT_85%", new FbdBlockParameters(RealConst: 0.85))).AffectedId!;

        string bSrcOk = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.Ge, new Vec2D(200, 35), "SUC_OK")).AffectedId!;
        string bHyst = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.OnOffControl, new Vec2D(200, 120), "CTRL_TK102", new FbdBlockParameters(LowThreshold: 30.0, HighThreshold: 80.0, ReverseActing: true))).AffectedId!;
        string bNoFlt = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.Not, new Vec2D(200, 210), "SEM_FALHA")).AffectedId!;

        string bAnd1 = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.And, new Vec2D(370, 75), "PERM_NIVEL")).AffectedId!;
        string bAndAll = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.And, new Vec2D(520, 120), "LIBERA_SEQ")).AffectedId!;

        string bTon = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.Ton, new Vec2D(680, 90), "TON_PARTIDA", new FbdBlockParameters(PresetTimeSec: 2.0))).AffectedId!;
        string bVDrv = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.ValveDrive, new Vec2D(680, 230), "DRV_FV101", new FbdBlockParameters(TagId: $"{valve}.cmd_open", SafeOutputReal: 0.0))).AffectedId!;
        string bPDrv = fbd.Execute(new AddFbdBlockCommand(FbdBlockKind.PumpDrive, new Vec2D(860, 90), "DRV_P101", new FbdBlockParameters(TagId: $"{pump}.cmd_run", SecondaryTagId: $"{pump}.cmd_speed"))).AffectedId!;

        fbd.Execute(new AddFbdWireCommand(bSrc, "VAL", bSrcOk, "IN1"));
        fbd.Execute(new AddFbdWireCommand(bMin, "OUT", bSrcOk, "IN2"));
        fbd.Execute(new AddFbdWireCommand(bDst, "VAL", bHyst, "PV"));
        fbd.Execute(new AddFbdWireCommand(bFlt, "VAL", bNoFlt, "IN"));
        fbd.Execute(new AddFbdWireCommand(bSrcOk, "OUT", bAnd1, "IN1"));
        fbd.Execute(new AddFbdWireCommand(bHyst, "OUT", bAnd1, "IN2"));
        fbd.Execute(new AddFbdWireCommand(bAnd1, "OUT", bAndAll, "IN1"));
        fbd.Execute(new AddFbdWireCommand(bNoFlt, "OUT", bAndAll, "IN2"));
        fbd.Execute(new AddFbdWireCommand(bAndAll, "OUT", bTon, "IN"));
        fbd.Execute(new AddFbdWireCommand(bOpenC, "OUT", bVDrv, "OPEN"));
        fbd.Execute(new AddFbdWireCommand(bAndAll, "OUT", bVDrv, "PERM"));
        fbd.Execute(new AddFbdWireCommand(bTon, "Q", bPDrv, "RUN"));
        fbd.Execute(new AddFbdWireCommand(bAndAll, "OUT", bPDrv, "PERM"));

        proj.SetControllerConfig(new ControllerProjectConfig(plcId, ScanHz: 5.0, PlcRunState.Run, ControlOperationMode.Auto, OutputStopPolicy.SafeFallback, prog.ProgramId));
        proj.AddOrReplaceProgram(prog);

        ed.ClearHistory();
        return proj;
    }

    /// <summary>
    /// Builds a headless automation-only benchmark with representative mixed blocks (timers, analog scaling,
    /// hysteresis, counters, latches, PID discrete, logic) — never trivial repeated no-ops!
    /// </summary>
    public static AutomationExecutionEngine CreateHeadlessAutomationStressBench(int controllerCount, int blocksPerController)
    {
        AutomationExecutionEngine eng = new();
        VirtualPlcHardwareSpec hw = new("VC-BENCH", 64, 64, 64, 64, 5.0, 20.0, Math.Max(256, blocksPerController + 32), 256, ["CPU"]);

        for (int c = 0; c < controllerCount; c++)
        {
            string cid = $"plc.{c + 1:000}";
            string aiTag = $"bench.{cid}.pv";
            string spTag = $"bench.{cid}.sp";
            string doTag = $"bench.{cid}.out_b";
            string aoTag = $"bench.{cid}.out_r";

            eng.Registry.RegisterTag(new SignalTagDefinition(aiTag, aiTag, SignalDataType.Real, SignalCategory.AnalogInput, "%", null, null, SignalValue.FromReal(42.0 + (c % 20)), SignalValue.FromReal(0.0)));
            eng.Registry.RegisterTag(new SignalTagDefinition(spTag, spTag, SignalDataType.Real, SignalCategory.Setpoint, "%", null, null, SignalValue.FromReal(60.0), SignalValue.FromReal(60.0)));
            eng.Registry.RegisterTag(new SignalTagDefinition(doTag, doTag, SignalDataType.Bool, SignalCategory.InternalVariable, "", null, null, SignalValue.FromBool(false), SignalValue.FromBool(false)));
            eng.Registry.RegisterTag(new SignalTagDefinition(aoTag, aoTag, SignalDataType.Real, SignalCategory.InternalVariable, "pu", null, null, SignalValue.FromReal(0.5), SignalValue.FromReal(0.0)));

            FbdProgramDefinition prog = new($"prog.{cid}", $"Stress {cid}", boundControllerId: cid);
            TransactionalFbdEditor ed = new(prog);

            // Repeat rich 10-block control chains (TagRead -> Scale -> Hysteresis -> TON -> CTU -> SR -> PID -> Limit -> TagWrite)
            int chains = Math.Max(1, blocksPerController / 10);
            string? lastBool = null;
            string? lastReal = null;

            for (int k = 0; k < chains; k++)
            {
                double y = k * 90.0;
                string rPv = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(20, y), $"PV_{k}", new FbdBlockParameters(TagId: aiTag))).AffectedId!;
                string rSp = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(20, y + 40), $"SP_{k}", new FbdBlockParameters(TagId: spTag))).AffectedId!;
                string sc = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Scale, new Vec2D(140, y), $"SC_{k}", new FbdBlockParameters(InMin: 0, InMax: 100, OutMin: 0, OutMax: 100))).AffectedId!;
                string hy = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Hysteresis, new Vec2D(260, y), $"HY_{k}", new FbdBlockParameters(LowThreshold: 30, HighThreshold: 70))).AffectedId!;
                string ton = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Ton, new Vec2D(380, y), $"TON_{k}", new FbdBlockParameters(PresetTimeSec: 1.5))).AffectedId!;
                string ctu = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Ctu, new Vec2D(500, y), $"CTU_{k}", new FbdBlockParameters(PresetCount: 5))).AffectedId!;
                string sr = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Sr, new Vec2D(620, y), $"SR_{k}")).AffectedId!;
                string pid = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.PidDiscrete, new Vec2D(260, y + 45), $"PID_{k}", new FbdBlockParameters(Kp: 0.02, Ki: 0.01, Kd: 0.002, OutMin: 0.0, OutMax: 1.0))).AffectedId!;
                string lim = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Limit, new Vec2D(400, y + 45), $"LIM_{k}", new FbdBlockParameters(OutMin: 0.0, OutMax: 1.0))).AffectedId!;
                string abs = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.Abs, new Vec2D(520, y + 45), $"ABS_{k}")).AffectedId!;

                ed.Execute(new AddFbdWireCommand(rPv, "VAL", sc, "IN"));
                ed.Execute(new AddFbdWireCommand(sc, "OUT", hy, "IN"));
                ed.Execute(new AddFbdWireCommand(hy, "Q", ton, "IN"));
                ed.Execute(new AddFbdWireCommand(ton, "Q", ctu, "CU"));
                ed.Execute(new AddFbdWireCommand(ton, "Q", sr, "S1"));
                ed.Execute(new AddFbdWireCommand(ctu, "Q", sr, "R"));
                ed.Execute(new AddFbdWireCommand(rSp, "VAL", pid, "SP"));
                ed.Execute(new AddFbdWireCommand(sc, "OUT", pid, "PV"));
                ed.Execute(new AddFbdWireCommand(pid, "MV", lim, "IN"));
                ed.Execute(new AddFbdWireCommand(lim, "OUT", abs, "IN"));

                lastBool = sr;
                lastReal = abs;
            }

            if (lastBool is not null)
            {
                string wB = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagWrite, new Vec2D(760, 20), "W_B", new FbdBlockParameters(TagId: doTag))).AffectedId!;
                ed.Execute(new AddFbdWireCommand(lastBool, "Q1", wB, "IN"));
            }
            if (lastReal is not null)
            {
                string wR = ed.Execute(new AddFbdBlockCommand(FbdBlockKind.TagWrite, new Vec2D(760, 80), "W_R", new FbdBlockParameters(TagId: aoTag))).AffectedId!;
                ed.Execute(new AddFbdWireCommand(lastReal, "OUT", wR, "IN"));
            }

            VirtualControllerRuntime ctrl = new(cid, $"PLC-{c + 1:000}", hw, prog) { ScanHz = (c % 2 == 0) ? 2.0 : 5.0 };
            FbdCompileResult cRes = ctrl.TryCompileAndPromote(prog, eng.Registry);
            if (!cRes.Succeeded)
                throw new InvalidOperationException($"Stress PLC compile failed: {string.Join("; ", cRes.Diagnostics.Select(d => d.MessageEn))}");
            eng.AddController(ctrl);
        }

        return eng;
    }

    /// <summary>
    /// Generates an integrated M4 editable IndustrialProject (25, 100, 500, or 1000 hydraulic equipments)
    /// PLUS real virtual PLCs running compiled FBD control programs over the plant cells!
    /// </summary>
    public static IndustrialProject CreateIntegratedAutomatedScaleProject(IndustrialCatalog catalog, int targetHydraulicEquipments)
    {
        IndustrialProject proj = ProjectBenchmarkFactory.CreateProgressiveScaleProject(catalog, targetHydraulicEquipments);
        proj.Name = $"M4 Automated Scale Plant ({targetHydraulicEquipments} eq)";

        // Attach 1 virtual PLC per facility controlling its first 2 transfer cells with real FBD logic (TON + Hysteresis + PID)!
        TransactionalProjectEditor ed = new(proj, catalog);
        int facIdx = 0;
        foreach (FacilityUnit fac in proj.Facilities.ToList())
        {
            facIdx++;
            List<ProjectEquipment> facEqs = proj.Equipments.Where(e => e.FacilityId == fac.FacilityId).ToList();
            ProjectEquipment? tk = facEqs.FirstOrDefault(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Tank);
            ProjectEquipment? pm = facEqs.FirstOrDefault(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Pump);
            ProjectEquipment? vl = facEqs.FirstOrDefault(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Valve);
            if (tk is null || pm is null || vl is null) continue;

            string plcId = ed.Execute(new AddEquipmentCommand("cat.plc.compact_vc100", fac.FacilityId,
                new SpatialTransform(new Vec3D(tk.Transform.Position.X + 2.0, 0.0, tk.Transform.Position.Z - 3.2)),
                $"CLP-{fac.FacilityId}")).AffectedEntityId!;

            var tpl = AutomationStrategyLibrary.CreateTemplate(AssistedStrategyId.StartStopSequencing, delaySec: 1.5);
            var inst = AutomationStrategyLibrary.InstantiateTemplateWithRemapping(tpl, proj, plcId,
                new Dictionary<string, string> { ["SRC_TANK"] = tk.Id.Value, ["VALVE"] = vl.Id.Value, ["PUMP"] = pm.Id.Value });
            if (inst.Succeeded && inst.Program is not null)
            {
                proj.SetControllerConfig(new ControllerProjectConfig(plcId, ScanHz: (facIdx % 2 == 0) ? 5.0 : 2.0, PlcRunState.Run, ControlOperationMode.Auto, OutputStopPolicy.SafeFallback, inst.Program.ProgramId));
                proj.AddOrReplaceProgram(inst.Program);
            }
        }

        ed.ClearHistory();
        return proj;
    }
}
