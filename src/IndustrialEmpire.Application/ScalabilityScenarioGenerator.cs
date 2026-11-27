using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using IndustrialEmpire.Core;

namespace IndustrialEmpire.Application;

public enum ScalabilityScenarioId
{
    PilotM1 = 0, // Original M1 single station (10 identifiable equipments)
    S1 = 1,      // 25 identifiable equipments
    S2 = 2,      // 100 identifiable equipments
    S3 = 3,      // 500 identifiable equipments
    S4 = 4,      // 1,000 identifiable equipments
    S5 = 5       // 2,500 identifiable equipments (exploratory stress test)
}

public sealed record SectorDefinition(
    string SectorId,
    string DisplayNamePt,
    string DisplayNameEn,
    Vec3D Center,
    double WidthMeters,
    double DepthMeters,
    double RecommendedCameraDistance);

public sealed record InfrastructurePropPlacement(
    string PropId,
    string SectorId,
    string AssetKey,
    SpatialTransform Transform,
    string? SignTextureOverride = null);

public sealed record ScalabilityScenarioManifest(
    ScalabilityScenarioId ScenarioId,
    ulong Seed,
    string Label,
    IReadOnlyList<SectorDefinition> Sectors,
    IReadOnlyList<EquipmentEntity> Equipments,
    IReadOnlyList<InfrastructurePropPlacement> InfrastructureProps,
    IReadOnlyList<EquipmentConnection> Connections,
    double WorldSpanX,
    double WorldSpanZ,
    string CanonicalLayoutDigest);

public static class IndustrialEquipmentCatalog
{
    private static IReadOnlyDictionary<EquipmentVisualLod, string> BuildLodPaths(string assetKey) =>
        new Dictionary<EquipmentVisualLod, string>
        {
            [EquipmentVisualLod.Lod0Technical] = $"res://assets/models/pilot_station/technical/{assetKey}.glb",
            [EquipmentVisualLod.Lod1Diorama] = $"res://assets/models/pilot_station/diorama/{assetKey}.glb",
            [EquipmentVisualLod.Lod2Simplified] = $"res://assets/models/pilot_station/lod2/{assetKey}.glb",
            [EquipmentVisualLod.Lod3Aggregate] = $"res://assets/models/pilot_station/lod3/{assetKey}.glb",
        };

    public static EquipmentCatalogDefinition TankVertical20m3 { get; } = new(
        new StableId("cat.tank.vertical_20m3"),
        "tank_vertical_20m3",
        "Storage Tank",
        "Ø 2.60 × 4.20 m (20 m³)",
        2.35,
        new Vec3D(0.0, 2.1, 0.0),
        [
            new ConnectionPortDefinition("bottom_outlet", "water", "DN150", new Vec3D(1.55, 0.65, 0.0), new Vec3D(1, 0, 0)),
            new ConnectionPortDefinition("top_inlet", "water", "DN150", new Vec3D(-1.55, 3.15, 0.0), new Vec3D(-1, 0, 0)),
        ],
        BuildLodPaths("tank_vertical_20m3"));

    public static EquipmentCatalogDefinition PumpCentrifugalSkid { get; } = new(
        new StableId("cat.pump.centrifugal_dn150"),
        "pump_centrifugal_skid",
        "Rotating Equipment",
        "2.06 × 0.86 × 1.08 m",
        1.25,
        new Vec3D(0.05, 0.55, 0.0),
        [
            new ConnectionPortDefinition("suction", "water", "DN150", new Vec3D(-0.85, 0.65, 0.0), new Vec3D(-1, 0, 0)),
            new ConnectionPortDefinition("discharge", "water", "DN150", new Vec3D(-0.42, 1.08, 0.0), new Vec3D(0, 1, 0)),
        ],
        BuildLodPaths("pump_centrifugal_skid"));

    public static EquipmentCatalogDefinition ValveGateDn150 { get; } = new(
        new StableId("cat.valve.gate_dn150"),
        "valve_gate_dn150",
        "Isolation Valve",
        "DN150 • L = 0.36 m",
        0.55,
        new Vec3D(0.0, 0.25, 0.0),
        [
            new ConnectionPortDefinition("inlet", "water", "DN150", new Vec3D(-0.18, 0.0, 0.0), new Vec3D(-1, 0, 0)),
            new ConnectionPortDefinition("outlet", "water", "DN150", new Vec3D(0.18, 0.0, 0.0), new Vec3D(1, 0, 0)),
        ],
        BuildLodPaths("valve_gate_dn150"));

    public static EquipmentCatalogDefinition ValveCheckDn150 { get; } = new(
        new StableId("cat.valve.check_dn150"),
        "valve_check_dn150",
        "Check Valve",
        "DN150 • L = 0.36 m",
        0.45,
        new Vec3D(0.0, 0.08, 0.0),
        [
            new ConnectionPortDefinition("inlet", "water", "DN150", new Vec3D(-0.18, 0.0, 0.0), new Vec3D(-1, 0, 0)),
            new ConnectionPortDefinition("outlet", "water", "DN150", new Vec3D(0.18, 0.0, 0.0), new Vec3D(1, 0, 0)),
        ],
        BuildLodPaths("valve_check_dn150"));

    public static EquipmentCatalogDefinition PressureGauge { get; } = new(
        new StableId("cat.inst.pressure_gauge"),
        "instrument_pressure_gauge",
        "Instrumentation",
        "Ø 0.16 m • 0–10 bar",
        0.28,
        new Vec3D(0.0, 0.22, 0.0),
        [
            new ConnectionPortDefinition("tap", "water", "DN15", new Vec3D(0.0, 0.0, 0.0), new Vec3D(0, -1, 0)),
        ],
        BuildLodPaths("instrument_pressure_gauge"));

    public static EquipmentCatalogDefinition ElectricalPanelMcc { get; } = new(
        new StableId("cat.elec.panel_mcc"),
        "electrical_panel_mcc",
        "Electrical / MCC",
        "1.20 × 0.55 × 1.85 m • IP65",
        1.20,
        new Vec3D(0.0, 0.95, 0.0),
        [
            new ConnectionPortDefinition("power_out", "power_400v", "3PH", new Vec3D(-0.60, 0.35, 0.0), new Vec3D(-1, 0, 0)),
        ],
        BuildLodPaths("electrical_panel_mcc"));

    public static EquipmentCatalogDefinition CatwalkPlatform { get; } = new(
        new StableId("cat.struct.catwalk_platform"),
        "catwalk_platform_module",
        "Access Structure",
        "3.20 × 1.35 × 1.55 m + Stairs",
        2.45,
        new Vec3D(0.4, 1.15, 0.0),
        [],
        BuildLodPaths("catwalk_platform_module"));

    public static EquipmentCatalogDefinition ContainmentBund { get; } = new(
        new StableId("cat.civil.containment_bund"),
        "containment_bund_pad",
        "Civil / Containment",
        "12.0 × 8.0 × 0.26 m",
        7.20,
        new Vec3D(0.0, 0.05, 0.0),
        [],
        BuildLodPaths("containment_bund_pad"));
}

/// <summary>
/// Deterministic Scalability Laboratory scenario builder creating plausible multi-unit industrial
/// water-transfer complexes with exact identifiable equipment counts:
/// PilotM1 (10), S1 (25), S2 (100), S3 (500), S4 (1,000), S5 (2,500).
/// </summary>
public static class ScalabilityScenarioGenerator
{
    public const ulong DefaultScenarioSeed = 20261127UL;

    public static int GetTargetEquipmentCount(ScalabilityScenarioId id) => id switch
    {
        ScalabilityScenarioId.PilotM1 => 10,
        ScalabilityScenarioId.S1 => 25,
        ScalabilityScenarioId.S2 => 100,
        ScalabilityScenarioId.S3 => 500,
        ScalabilityScenarioId.S4 => 1000,
        ScalabilityScenarioId.S5 => 2500,
        _ => 10
    };

    public static ScalabilityScenarioManifest Generate(ScalabilityScenarioId scenarioId, ulong seed = DefaultScenarioSeed)
    {
        DeterministicRng rng = DeterministicRng.CreateSubsystemStream(seed, $"m1.1.scenario.{scenarioId}");
        List<SectorDefinition> sectors = [];
        List<EquipmentEntity> equipments = [];
        List<InfrastructurePropPlacement> props = [];
        List<EquipmentConnection> connections = [];

        if (scenarioId == ScalabilityScenarioId.PilotM1)
        {
            SectorDefinition s0 = new("SEC-01", "Setor 01 — Estação Piloto EST-VM-01", "Sector 01 — Pilot Station EST-VM-01", Vec3D.Zero, 22.0, 18.0, 14.2);
            sectors.Add(s0);
            AppendProcessBay(
                equipments, props, connections, rng,
                sectorId: s0.SectorId,
                unitId: "EST-VM-01",
                origin: Vec3D.Zero,
                yawDeg: 0.0,
                includeExportValve: true,
                includePerimeterFencing: true,
                includeSignage: true,
                maxEquipmentLimit: 10);
            return FinalizeManifest(scenarioId, seed, "Pilot M1 — Single Station (10 eq)", sectors, equipments, props, connections);
        }

        int targetCount = GetTargetEquipmentCount(scenarioId);

        // Each standard industrial process bay contains 10 identifiable equipments
        // (TK-01, TK-02, P-01, V-01, V-02, CV-01, PI-01, PI-02, MCC-01, Catwalk) plus piping/bund/supports props.
        // For S1 (25 equipments): 2 full transfer bays (20 eq) + 1 booster manifold bay (5 eq) = EXACTLY 25!
        // For S2..S5 (100, 500, 1000, 2500): multiples of 10 organized in realistic multi-sector industrial complexes!
        int fullBays = targetCount / 10;
        int remainderEq = targetCount % 10;

        (int sectorCols, int sectorRows, int baysPerSectorX, int baysPerSectorZ) layout = scenarioId switch
        {
            ScalabilityScenarioId.S1 => (1, 1, 2, 2),  // 1 compact utility yard with 2 full bays + 1 booster sub-bay
            ScalabilityScenarioId.S2 => (2, 1, 2, 3),  // 2 sectors (Storage North & Booster South), 10 bays total
            ScalabilityScenarioId.S3 => (3, 2, 3, 3),  // 6 sectors (up to 54 bays -> 50 bays populated)
            ScalabilityScenarioId.S4 => (4, 3, 3, 3),  // 12 sectors (up to 108 bays -> 100 bays populated)
            ScalabilityScenarioId.S5 => (5, 5, 4, 3),  // 25 sectors (up to 300 bays -> 250 bays populated)
            _ => (1, 1, 1, 1)
        };

        const double baySpacingX = 16.5;
        const double baySpacingZ = 13.0;
        const double avenueGap = 10.0; // Service access roadway between sectors!

        double sectorW = layout.baysPerSectorX * baySpacingX;
        double sectorD = layout.baysPerSectorZ * baySpacingZ;
        double totalW = layout.sectorCols * sectorW + (layout.sectorCols - 1) * avenueGap;
        double totalD = layout.sectorRows * sectorD + (layout.sectorRows - 1) * avenueGap;

        int placedFullBays = 0;
        bool placedRemainder = remainderEq == 0;
        int sectorNum = 0;

        string[] sectorThemesPt =
        [
            "Captação e Recalque", "Parque de Tanques", "Estação Booster", "Manifold de Distribuição",
            "Utilidades e Energia", "Reserva Técnica", "Transferência Norte", "Transferência Sul"
        ];
        string[] sectorThemesEn =
        [
            "Intake & Pumping", "Tank Storage Farm", "Booster Station", "Distribution Manifold",
            "Utilities & Switchgear", "Technical Reserve", "North Transfer", "South Transfer"
        ];

        for (int sr = 0; sr < layout.sectorRows; sr++)
        {
            for (int sc = 0; sc < layout.sectorCols; sc++)
            {
                if (placedFullBays >= fullBays && placedRemainder)
                {
                    break;
                }

                sectorNum++;
                string sectorId = $"SEC-{sectorNum:00}";
                double sx = -totalW * 0.5 + sectorW * 0.5 + sc * (sectorW + avenueGap);
                double sz = -totalD * 0.5 + sectorD * 0.5 + sr * (sectorD + avenueGap);

                int themeIdx = (sectorNum - 1) % sectorThemesPt.Length;
                sectors.Add(new SectorDefinition(
                    sectorId,
                    $"Setor {sectorNum:00} — {sectorThemesPt[themeIdx]}",
                    $"Sector {sectorNum:00} — {sectorThemesEn[themeIdx]}",
                    new Vec3D(sx, 0.0, sz),
                    sectorW + 4.0,
                    sectorD + 4.0,
                    Math.Clamp(Math.Max(sectorW, sectorD) * 0.95, 22.0, 58.0)));

                // Place process bays inside sector with realistic alternating orientation (pipe-rack corridor feel!)
                for (int bz = 0; bz < layout.baysPerSectorZ; bz++)
                {
                    for (int bx = 0; bx < layout.baysPerSectorX; bx++)
                    {
                        if (placedFullBays >= fullBays && placedRemainder)
                        {
                            break;
                        }

                        double px = sx - sectorW * 0.5 + baySpacingX * 0.5 + bx * baySpacingX;
                        double pz = sz - sectorD * 0.5 + baySpacingZ * 0.5 + bz * baySpacingZ;

                        // Slight realistic elevation tiering per sector row (0.0m, +0.35m, +0.70m) for varied skyline!
                        double padElevation = (sr % 3) * 0.25;
                        // Alternate odd rows 180 deg so central pipe corridors face each other naturally
                        double yaw = (bz % 2 == 1) ? 180.0 : 0.0;

                        if (placedFullBays < fullBays)
                        {
                            placedFullBays++;
                            bool includeSign = placedFullBays == 1 || (bx == 0 && bz == 0);
                            AppendProcessBay(
                                equipments, props, connections, rng,
                                sectorId: sectorId,
                                unitId: $"U-{placedFullBays:000}",
                                origin: new Vec3D(px, padElevation, pz),
                                yawDeg: yaw,
                                includeExportValve: scenarioId <= ScalabilityScenarioId.S2,
                                includePerimeterFencing: scenarioId == ScalabilityScenarioId.S1 && placedFullBays == 1,
                                includeSignage: includeSign,
                                maxEquipmentLimit: 10);
                        }
                        else if (!placedRemainder)
                        {
                            placedRemainder = true;
                            AppendBoosterSubBay(
                                equipments, props, connections, rng,
                                sectorId: sectorId,
                                unitId: $"BST-{sectorNum:00}",
                                origin: new Vec3D(px, padElevation, pz),
                                yawDeg: yaw,
                                exactCount: remainderEq);
                        }
                    }
                }

                // Add interconnecting inter-bay yard light poles on sector corners (infrastructure props)
                props.Add(new InfrastructurePropPlacement($"{sectorId}.light.nw", sectorId, "yard_light_pole",
                    SpatialTransform.FromPosition(sx - sectorW * 0.48, 0.0, sz - sectorD * 0.48, 45.0)));
                props.Add(new InfrastructurePropPlacement($"{sectorId}.light.se", sectorId, "yard_light_pole",
                    SpatialTransform.FromPosition(sx + sectorW * 0.48, 0.0, sz + sectorD * 0.48, -135.0)));
            }
        }

        string label = $"{scenarioId} — {equipments.Count} Equipments ({sectors.Count} Sector(s))";
        return FinalizeManifest(scenarioId, seed, label, sectors, equipments, props, connections);
    }

    private static void AppendProcessBay(
        List<EquipmentEntity> equipments,
        List<InfrastructurePropPlacement> props,
        List<EquipmentConnection> connections,
        DeterministicRng rng,
        string sectorId,
        string unitId,
        Vec3D origin,
        double yawDeg,
        bool includeExportValve,
        bool includePerimeterFencing,
        bool includeSignage,
        int maxEquipmentLimit)
    {
        SpatialTransform bayXf = SpatialTransform.FromPosition(origin.X, origin.Y, origin.Z, yawDeg);
        SpatialTransform Place(double lx, double ly, double lz, double localYaw = 0.0, double localRotZ = 0.0, double scaleX = 1.0)
        {
            Vec3D worldPos = bayXf.TransformLocalPoint(new Vec3D(lx, ly, lz));
            return new SpatialTransform(worldPos, new Vec3D(0.0, yawDeg + localYaw, localRotZ), new Vec3D(scaleX, 1.0, 1.0));
        }

        EquipmentOperationalState PickState(bool critical = false)
        {
            double r = rng.NextDouble();
            if (r < 0.72) return EquipmentOperationalState.Running;
            if (r < 0.88) return EquipmentOperationalState.Standby;
            if (r < 0.95 || !critical) return EquipmentOperationalState.Maintenance;
            return EquipmentOperationalState.Faulted;
        }

        // Bund pad is civil infrastructure prop (keeps identifiable equipment count exact at 10 per bay!)
        props.Add(new InfrastructurePropPlacement($"{unitId}.prop.bund", sectorId, "containment_bund_pad", Place(0, 0, 0)));

        EquipmentEntity tk01 = new(new StableId($"{unitId}.tank.tk01"), IndustrialEquipmentCatalog.TankVertical20m3, sectorId, unitId, $"{unitId} Tank TK-01", Place(-3.80, 0.0, -0.60), PickState(), 0.65 + rng.NextDouble() * 0.30);
        EquipmentEntity tk02 = new(new StableId($"{unitId}.tank.tk02"), IndustrialEquipmentCatalog.TankVertical20m3, sectorId, unitId, $"{unitId} Tank TK-02", Place(3.80, 0.0, -0.60), PickState(), 0.45 + rng.NextDouble() * 0.40);
        EquipmentEntity p01 = new(new StableId($"{unitId}.pump.p01"), IndustrialEquipmentCatalog.PumpCentrifugalSkid, sectorId, unitId, $"{unitId} Pump Skid P-01", Place(-0.04, 0.0, -0.60), PickState(true), 0.70 + rng.NextDouble() * 0.25);
        EquipmentEntity v01 = new(new StableId($"{unitId}.valve.v01"), IndustrialEquipmentCatalog.ValveGateDn150, sectorId, unitId, $"{unitId} Suction Valve V-01", Place(-2.07, 0.65, -0.60), EquipmentOperationalState.Running, 1.0);
        EquipmentEntity v02 = new(new StableId($"{unitId}.valve.v02"), IndustrialEquipmentCatalog.ValveGateDn150, sectorId, unitId, $"{unitId} Discharge Valve V-02", Place(0.07, 3.15, -0.60), EquipmentOperationalState.Running, 1.0);
        EquipmentEntity cv01 = new(new StableId($"{unitId}.valve.cv01"), IndustrialEquipmentCatalog.ValveCheckDn150, sectorId, unitId, $"{unitId} Check Valve CV-01", Place(-0.46, 1.26, -0.60, 0.0, 90.0), EquipmentOperationalState.Running, 1.0);
        EquipmentEntity pi01 = new(new StableId($"{unitId}.inst.pi01"), IndustrialEquipmentCatalog.PressureGauge, sectorId, unitId, $"{unitId} Suction Gauge PI-01", Place(-1.18, 0.73, -0.60), EquipmentOperationalState.Running, 0.32);
        EquipmentEntity pi02 = new(new StableId($"{unitId}.inst.pi02"), IndustrialEquipmentCatalog.PressureGauge, sectorId, unitId, $"{unitId} Discharge Gauge PI-02", Place(-0.46, 1.88, -0.49), EquipmentOperationalState.Running, 0.68);
        EquipmentEntity mcc = new(new StableId($"{unitId}.elec.mcc01"), IndustrialEquipmentCatalog.ElectricalPanelMcc, sectorId, unitId, $"{unitId} MCC Panel 01", Place(3.55, 0.0, 2.35), EquipmentOperationalState.Running, 0.85);
        EquipmentEntity catwalk = new(new StableId($"{unitId}.struct.catwalk"), IndustrialEquipmentCatalog.CatwalkPlatform, sectorId, unitId, $"{unitId} Access Catwalk", Place(-0.35, 0.0, -2.35), EquipmentOperationalState.Standby, 0.0);

        EquipmentEntity[] batch = [tk01, tk02, p01, v01, v02, cv01, pi01, pi02, mcc, catwalk];
        for (int i = 0; i < Math.Min(maxEquipmentLimit, batch.Length); i++)
        {
            equipments.Add(batch[i]);
        }

        // Process connections (logical topology preserved across all LOD transitions!)
        connections.Add(new EquipmentConnection($"{unitId}.conn.suction_in", tk01.Id, "bottom_outlet", v01.Id, "inlet", "water"));
        connections.Add(new EquipmentConnection($"{unitId}.conn.suction_pump", v01.Id, "outlet", p01.Id, "suction", "water"));
        connections.Add(new EquipmentConnection($"{unitId}.conn.discharge_check", p01.Id, "discharge", cv01.Id, "inlet", "water"));
        connections.Add(new EquipmentConnection($"{unitId}.conn.header_tk02", v02.Id, "outlet", tk02.Id, "top_inlet", "water"));
        connections.Add(new EquipmentConnection($"{unitId}.conn.power_p01", mcc.Id, "power_out", p01.Id, "suction", "power_400v"));

        // Piping & structural props (counted separately from identifiable equipments!)
        props.Add(new InfrastructurePropPlacement($"{unitId}.pipe.suction_1m", sectorId, "pipe_spool_1m", Place(-1.39, 0.65, -0.60)));
        props.Add(new InfrastructurePropPlacement($"{unitId}.supp.suction", sectorId, "pipe_support_saddle", Place(-1.39, 0.0, -0.60)));
        props.Add(new InfrastructurePropPlacement($"{unitId}.pipe.riser", sectorId, "pipe_spool_1m", Place(-0.46, 2.12, -0.60, 0.0, 90.0, 1.36)));
        props.Add(new InfrastructurePropPlacement($"{unitId}.pipe.elbow_top", sectorId, "pipe_elbow_90_dn150", Place(-0.11, 3.15, -0.60, 0.0, 180.0)));
        props.Add(new InfrastructurePropPlacement($"{unitId}.pipe.header_2m", sectorId, "pipe_spool_2m", Place(1.25, 3.15, -0.60)));

        if (includeExportValve)
        {
            props.Add(new InfrastructurePropPlacement($"{unitId}.prop.v03", sectorId, "valve_gate_dn150", Place(5.53, 0.65, -0.60)));
            props.Add(new InfrastructurePropPlacement($"{unitId}.supp.export", sectorId, "pipe_support_saddle", Place(5.53, 0.0, -0.60)));
        }

        if (includeSignage)
        {
            props.Add(new InfrastructurePropPlacement($"{unitId}.prop.sign", sectorId, "industrial_signage_stand", Place(-3.85, 0.0, 4.55, 14.0), "mat_sign_face"));
        }

        props.Add(new InfrastructurePropPlacement($"{unitId}.prop.bollard_1", sectorId, "yard_bollard", Place(2.55, 0.0, 3.05)));
        props.Add(new InfrastructurePropPlacement($"{unitId}.prop.bollard_2", sectorId, "yard_bollard", Place(4.55, 0.0, 3.05)));

        if (includePerimeterFencing)
        {
            props.Add(new InfrastructurePropPlacement($"{unitId}.prop.bollard_3", sectorId, "yard_bollard", Place(-1.75, 0.0, 4.25)));
            props.Add(new InfrastructurePropPlacement($"{unitId}.prop.bollard_4", sectorId, "yard_bollard", Place(1.75, 0.0, 4.25)));
            props.Add(new InfrastructurePropPlacement($"{unitId}.prop.light_w", sectorId, "yard_light_pole", Place(-6.75, 0.0, -4.65, 30.0)));
            props.Add(new InfrastructurePropPlacement($"{unitId}.prop.light_e", sectorId, "yard_light_pole", Place(6.75, 0.0, -4.65, -30.0)));
            for (int i = -2; i <= 2; i++)
            {
                props.Add(new InfrastructurePropPlacement($"{unitId}.fence.b{i + 3}", sectorId, "perimeter_fence_3m", Place(i * 3.0, 0.0, -6.20)));
            }
            for (int i = 0; i < 4; i++)
            {
                double fz = -4.70 + i * 3.0;
                props.Add(new InfrastructurePropPlacement($"{unitId}.fence.w{i}", sectorId, "perimeter_fence_3m", Place(-7.60, 0.0, fz, 90.0)));
                props.Add(new InfrastructurePropPlacement($"{unitId}.fence.e{i}", sectorId, "perimeter_fence_3m", Place(7.60, 0.0, fz, 90.0)));
            }
        }
    }

    private static void AppendBoosterSubBay(
        List<EquipmentEntity> equipments,
        List<InfrastructurePropPlacement> props,
        List<EquipmentConnection> connections,
        DeterministicRng rng,
        string sectorId,
        string unitId,
        Vec3D origin,
        double yawDeg,
        int exactCount)
    {
        SpatialTransform bayXf = SpatialTransform.FromPosition(origin.X, origin.Y, origin.Z, yawDeg);
        SpatialTransform Place(double lx, double ly, double lz, double localYaw = 0.0)
        {
            Vec3D wp = bayXf.TransformLocalPoint(new Vec3D(lx, ly, lz));
            return new SpatialTransform(wp, new Vec3D(0.0, yawDeg + localYaw, 0.0), Vec3D.One);
        }

        props.Add(new InfrastructurePropPlacement($"{unitId}.prop.bund", sectorId, "containment_bund_pad", Place(0, 0, 0)));

        EquipmentEntity pA = new(new StableId($"{unitId}.pump.p01"), IndustrialEquipmentCatalog.PumpCentrifugalSkid, sectorId, unitId, $"{unitId} Booster Pump A", Place(-1.80, 0.0, -0.60), EquipmentOperationalState.Running, 0.80);
        EquipmentEntity pB = new(new StableId($"{unitId}.pump.p02"), IndustrialEquipmentCatalog.PumpCentrifugalSkid, sectorId, unitId, $"{unitId} Booster Pump B (Standby)", Place(1.80, 0.0, -0.60), EquipmentOperationalState.Standby, 0.0);
        EquipmentEntity vIn = new(new StableId($"{unitId}.valve.v01"), IndustrialEquipmentCatalog.ValveGateDn150, sectorId, unitId, $"{unitId} Header Valve", Place(-2.83, 0.65, -0.60), EquipmentOperationalState.Running, 1.0);
        EquipmentEntity pi = new(new StableId($"{unitId}.inst.pi01"), IndustrialEquipmentCatalog.PressureGauge, sectorId, unitId, $"{unitId} Manifold Gauge", Place(-0.10, 0.73, -0.60), EquipmentOperationalState.Running, 0.55);
        EquipmentEntity mcc = new(new StableId($"{unitId}.elec.mcc01"), IndustrialEquipmentCatalog.ElectricalPanelMcc, sectorId, unitId, $"{unitId} Booster MCC", Place(3.55, 0.0, 2.35), EquipmentOperationalState.Running, 0.75);

        EquipmentEntity[] pool = [pA, pB, vIn, pi, mcc];
        for (int i = 0; i < Math.Min(exactCount, pool.Length); i++)
        {
            equipments.Add(pool[i]);
        }

        connections.Add(new EquipmentConnection($"{unitId}.conn.hdr_pA", vIn.Id, "outlet", pA.Id, "suction", "water"));
        props.Add(new InfrastructurePropPlacement($"{unitId}.pipe.hdr", sectorId, "pipe_spool_2m", Place(0.0, 0.65, -0.60)));
        props.Add(new InfrastructurePropPlacement($"{unitId}.supp.hdr", sectorId, "pipe_support_saddle", Place(0.0, 0.0, -0.60)));
    }

    private static ScalabilityScenarioManifest FinalizeManifest(
        ScalabilityScenarioId id,
        ulong seed,
        string label,
        List<SectorDefinition> sectors,
        List<EquipmentEntity> equipments,
        List<InfrastructurePropPlacement> props,
        List<EquipmentConnection> connections)
    {
        double minX = equipments.Min(e => e.Transform.Position.X) - 10.0;
        double maxX = equipments.Max(e => e.Transform.Position.X) + 10.0;
        double minZ = equipments.Min(e => e.Transform.Position.Z) - 10.0;
        double maxZ = equipments.Max(e => e.Transform.Position.Z) + 10.0;

        StringBuilder sb = new();
        sb.Append(id).Append('|').Append(seed).Append('|').Append(equipments.Count).Append('|').Append(props.Count).Append('\n');
        foreach (EquipmentEntity eq in equipments)
        {
            sb.Append(eq.Id.Value).Append('|')
                .Append(eq.Catalog.CatalogId.Value).Append('|')
                .Append(eq.SectorId).Append('|')
                .Append((int)eq.OperationalState).Append('|')
                .Append(eq.Transform.Position.X.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(eq.Transform.Position.Y.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(eq.Transform.Position.Z.ToString("F2", CultureInfo.InvariantCulture)).Append('\n');
        }

        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
        return new ScalabilityScenarioManifest(id, seed, label, sectors, equipments, props, connections, maxX - minX, maxZ - minZ, digest);
    }
}

/// <summary>
/// Deterministic demonstrative state updater exercising simultaneous state mutations across
/// hundreds/thousands of EquipmentEntity instances (strictly non-physical visual integration test).
/// </summary>
public sealed class SimultaneousEquipmentStateDriver
{
    private readonly IReadOnlyList<EquipmentEntity> _equipments;
    private readonly DeterministicRng _rng;
    public long UpdateCycle { get; private set; }

    public SimultaneousEquipmentStateDriver(IReadOnlyList<EquipmentEntity> equipments, ulong seed)
    {
        _equipments = equipments ?? throw new ArgumentNullException(nameof(equipments));
        _rng = DeterministicRng.CreateSubsystemStream(seed, "m1.1.state_driver");
    }

    public int StepBatch(double activeFraction, List<int>? changedIndicesOut = null)
    {
        UpdateCycle++;
        changedIndicesOut?.Clear();
        int count = _equipments.Count;
        if (count == 0) return 0;

        int targetUpdates = Math.Max(1, (int)Math.Round(count * Math.Clamp(activeFraction, 0.01, 1.0)));
        int stride = Math.Max(1, count / targetUpdates);
        int offset = (int)(UpdateCycle % stride);
        int updated = 0;

        for (int i = offset; i < count && updated < targetUpdates; i += stride)
        {
            EquipmentEntity eq = _equipments[i];
            double roll = _rng.NextDouble();
            EquipmentOperationalState nextState = roll switch
            {
                < 0.68 => EquipmentOperationalState.Running,
                < 0.84 => EquipmentOperationalState.Standby,
                < 0.94 => EquipmentOperationalState.Maintenance,
                _ => EquipmentOperationalState.Faulted
            };
            double nextLoad = nextState == EquipmentOperationalState.Running ? 0.55 + _rng.NextDouble() * 0.40 : 0.0;
            long prevRev = eq.StateRevision;
            eq.SetOperationalState(nextState, nextLoad);
            if (eq.StateRevision != prevRev)
            {
                changedIndicesOut?.Add(i);
            }
            updated++;
        }

        return updated;
    }
}
