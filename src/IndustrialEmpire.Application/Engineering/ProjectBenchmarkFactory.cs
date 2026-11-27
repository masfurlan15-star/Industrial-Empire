using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Engineering;

namespace IndustrialEmpire.Application.Engineering;

/// <summary>
/// Builds realistic editable IndustrialProject plants for interactive showcase, tests, Visual QA,
/// and progressive M3 scalability benchmarks (25, 100, 500, 1,000, 2,500 equipments).
/// </summary>
public static class ProjectBenchmarkFactory
{
    /// <summary>
    /// Creates a clean, realistic 12-equipment industrial water transfer station built entirely via transactional M3 commands.
    /// </summary>
    public static IndustrialProject CreateShowcaseTransferProject(IndustrialCatalog catalog)
    {
        IndustrialProject proj = IndustrialProject.CreateEmpty(
            "Estação Piloto M3 — Transferência Hidráulica",
            "Instalação construída via editor M3 com tanques, bomba centrífuga, válvulas, instrumentação, painel CCM e passarela AIR.");
        TransactionalProjectEditor ed = new(proj, catalog);

        // Civil & Structural context (non-simulated, counted in BOM)
        ed.Execute(new AddEquipmentCommand("cat.civil.containment_bund", "FAC-01", new SpatialTransform(new Vec3D(-6.0, 0.0, 0.0)), "Bacia-Tanque-01"));
        ed.Execute(new AddEquipmentCommand("cat.struct.catwalk_platform", "FAC-01", new SpatialTransform(new Vec3D(-3.2, 0.0, -3.2)), "Passarela-Acesso-01"));

        // Hydraulic & Electrical process train
        string tkFeed = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(-8.0, 0.0, 0.0)), "TK-101 Alimentação",
            new EquipmentParameterOverrides(TankInitialVolumeM3: 15.5))).AffectedEntityId!;
        string lt1 = ed.Execute(new AddEquipmentCommand("cat.inst.level_transmitter", "FAC-01", new SpatialTransform(new Vec3D(-8.0, 4.15, 0.8)), "LT-101 Nível")).AffectedEntityId!;
        string vGate = ed.Execute(new AddEquipmentCommand("cat.valve.gate_dn150", "FAC-01", new SpatialTransform(new Vec3D(-4.5, 0.0, 0.0)), "XV-101 Bloqueio")).AffectedEntityId!;
        string pump = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(-1.0, 0.0, 0.0)), "P-101 Transferência",
            new EquipmentParameterOverrides(PumpInitialRunning: true, PumpRelativeSpeed: 1.0, PumpPowered: true))).AffectedEntityId!;
        string mcc = ed.Execute(new AddEquipmentCommand("cat.elec.panel_mcc", "FAC-01", new SpatialTransform(new Vec3D(-1.0, 0.0, 3.8), new Vec3D(0, 180, 0)), "CCM-101 400V")).AffectedEntityId!;
        string vCheck = ed.Execute(new AddEquipmentCommand("cat.valve.check_dn150", "FAC-01", new SpatialTransform(new Vec3D(2.0, 0.0, 0.0)), "CK-101 Retenção")).AffectedEntityId!;
        string pg1 = ed.Execute(new AddEquipmentCommand("cat.inst.pressure_gauge", "FAC-01", new SpatialTransform(new Vec3D(4.2, 0.0, 0.0)), "PT-101 Descarga")).AffectedEntityId!;
        string vCtrl = ed.Execute(new AddEquipmentCommand("cat.valve.control_globe_dn150", "FAC-01", new SpatialTransform(new Vec3D(6.5, 0.0, 0.0)), "FV-101 Controle",
            new EquipmentParameterOverrides(ValveOpening: 0.85))).AffectedEntityId!;
        string fm1 = ed.Execute(new AddEquipmentCommand("cat.inst.flow_meter", "FAC-01", new SpatialTransform(new Vec3D(9.0, 0.0, 0.0)), "FT-101 Vazão")).AffectedEntityId!;
        string tkRecv = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(13.0, 1.5, 0.0)), "TK-102 Recepção",
            new EquipmentParameterOverrides(TankInitialVolumeM3: 3.5))).AffectedEntityId!;

        // Orthogonal routed hydraulic pipes (DN150) + power cable + level signal
        ed.Execute(new CreateConnectionCommand(tkFeed, "outlet", vGate, "inlet", "cat.pipe.steel_dn150"));
        ed.Execute(new CreateConnectionCommand(vGate, "outlet", pump, "suction", "cat.pipe.steel_dn150"));
        ed.Execute(new CreateConnectionCommand(pump, "discharge", vCheck, "inlet", "cat.pipe.steel_dn150"));
        ed.Execute(new CreateConnectionCommand(vCheck, "outlet", pg1, "inlet", "cat.pipe.steel_dn150"));
        ed.Execute(new CreateConnectionCommand(pg1, "outlet", vCtrl, "inlet", "cat.pipe.steel_dn150"));
        ed.Execute(new CreateConnectionCommand(vCtrl, "outlet", fm1, "inlet", "cat.pipe.steel_dn150"));
        ed.Execute(new CreateConnectionCommand(fm1, "outlet", tkRecv, "inlet", "cat.pipe.steel_dn150"));
        ed.Execute(new CreateConnectionCommand(mcc, "power_out_1", pump, "power_in"));
        ed.Execute(new CreateConnectionCommand(tkFeed, "level_tap", lt1, "signal_in"));

        ed.ClearHistory();
        return proj;
    }

    /// <summary>
    /// Creates an editable IndustrialProject of targetEquipments (25, 100, 500, 1000, 2500) built from
    /// 5-equipment functional transfer cells (Tank -> Pump -> Control Valve -> Flow Meter -> Consumer/Tank)
    /// organized across industrial facility blocks with real orthogonal routed piping.
    /// </summary>
    public static IndustrialProject CreateProgressiveScaleProject(IndustrialCatalog catalog, int targetEquipments)
    {
        int cells = Math.Max(1, targetEquipments / 5);
        int cols = (int)Math.Ceiling(Math.Sqrt(cells));
        int rows = (int)Math.Ceiling(cells / (double)cols);

        IndustrialProject proj = new(
            new StableId($"proj.m3bench.{targetEquipments}"),
            $"M3 Scale Project ({targetEquipments} eq)",
            $"Generated {cells} operational transfer cells ({cells * 5} placed equipments) for M3 editing & physics benchmarks.",
            siteWidthMeters: Math.Max(60.0, cols * 24.0 + 20.0),
            siteDepthMeters: Math.Max(48.0, rows * 12.0 + 20.0));

        TransactionalProjectEditor ed = new(proj, catalog);

        int facCount = Math.Max(1, (int)Math.Ceiling(cells / 10.0));
        for (int f = 1; f <= facCount; f++)
        {
            ed.Execute(new AddFacilityCommand($"Unidade {f:00}", new Vec3D(((f - 1) % 5) * 48.0, 0.0, ((f - 1) / 5) * 36.0)));
        }

        double halfW = cols * 22.0 * 0.5;
        double halfD = rows * 10.0 * 0.5;

        for (int c = 0; c < cells; c++)
        {
            int col = c % cols;
            int row = c / cols;
            string facId = $"FAC-{(c / 10) + 1:00}";
            double baseX = col * 22.0 - halfW;
            double baseZ = row * 10.0 - halfD;

            string tk = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", facId,
                new SpatialTransform(new Vec3D(baseX, 0.0, baseZ)), $"TK-{c + 1:000}",
                new EquipmentParameterOverrides(TankInitialVolumeM3: 15.0))).AffectedEntityId!;

            string pm = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", facId,
                new SpatialTransform(new Vec3D(baseX + 4.5, 0.0, baseZ)), $"P-{c + 1:000}",
                new EquipmentParameterOverrides(PumpInitialRunning: true, PumpRelativeSpeed: 1.0))).AffectedEntityId!;

            string vl = ed.Execute(new AddEquipmentCommand("cat.valve.control_globe_dn150", facId,
                new SpatialTransform(new Vec3D(baseX + 8.0, 0.0, baseZ)), $"FV-{c + 1:000}",
                new EquipmentParameterOverrides(ValveOpening: 0.85))).AffectedEntityId!;

            string fm = ed.Execute(new AddEquipmentCommand("cat.inst.flow_meter", facId,
                new SpatialTransform(new Vec3D(baseX + 11.0, 0.0, baseZ)), $"FT-{c + 1:000}")).AffectedEntityId!;

            string dst = ed.Execute(new AddEquipmentCommand("cat.boundary.process_consumer", facId,
                new SpatialTransform(new Vec3D(baseX + 15.0, 0.0, baseZ)), $"CN-{c + 1:000}",
                new EquipmentParameterOverrides(ConsumerDemandM3s: 0.014, ConsumerRequiredPressurePa: 110_000.0))).AffectedEntityId!;

            ed.Execute(new CreateConnectionCommand(tk, "outlet", pm, "suction", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(pm, "discharge", vl, "inlet", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(vl, "outlet", fm, "inlet", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(fm, "outlet", dst, "inlet", "cat.pipe.steel_dn150"));
        }

        ed.ClearHistory();
        return proj;
    }
}
