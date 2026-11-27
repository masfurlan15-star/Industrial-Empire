using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Application.Hydraulics;

public enum HydraulicScenarioId
{
    H01_TankMassBalance = 1,
    H02_TankToTankGravity = 2,
    H03_TwoReservoirsPipe = 3,
    H04_PumpSystemCurve = 4,
    H05_ParallelPumps = 5,
    H06_ValveThrottleShutoff = 6,
    H07_BranchedNetwork = 7,
    H08_RecirculationLoop = 8,
    H09_EmptyFullOverflow = 9,
    H10_DisconnectedDiagnostics = 10,
    H11_MultipleIndependentNetworks = 11,
    H12_MultiFacilitySharedHeader = 12,
    LiveComplex_S1_25Eq = 101,
    LiveComplex_S2_100Eq = 102,
    LiveComplex_S3_500Eq = 103
}

public enum HydraulicTopologyPattern
{
    IndependentNetworks = 0,
    CoupledPlantNetwork = 1
}

/// <summary>
/// Read-only binding mapping a 3D EquipmentEntity in the AIR scene to its authoritative ISC hydraulic entity.
/// </summary>
public sealed record EquipmentHydraulicBinding(
    string EquipmentId,
    string NetworkId,
    string? HydraulicNodeId,
    string? HydraulicLinkId,
    string? InstrumentId);

/// <summary>
/// Complete executable bundle combining the authoritative ISC HydraulicSimulationEngine,
/// the AIR 3D visual manifest (reusing M1/M1.1 modular kit), and equipment bindings.
/// </summary>
public sealed class HydraulicScenarioBundle
{
    public required HydraulicScenarioId ScenarioId { get; init; }
    public required string Code { get; init; }
    public required string TitlePt { get; init; }
    public required string TitleEn { get; init; }
    public required string DescriptionPt { get; init; }
    public required string DescriptionEn { get; init; }
    public required HydraulicSimulationEngine Engine { get; init; }
    public required ScalabilityScenarioManifest VisualManifest { get; init; }
    public required IReadOnlyDictionary<string, EquipmentHydraulicBinding> BindingsByEquipmentId { get; init; }
    public required int TotalHydraulicNodes { get; init; }
    public required int TotalHydraulicLinks { get; init; }
    public required int LargestCoupledComponentNodes { get; init; }
    public required int LargestCoupledComponentLinks { get; init; }
    public required int EquipmentCount { get; init; }
}

/// <summary>
/// Deterministic factory for all 12 M2 physical validation scenarios (H01-H12),
/// live-physics AIR graphical complexes (S1/S2/S3), invalid topology test fixtures,
/// and progressive headless scalability complexes (25 to 2,500 equipments, both independent and coupled).
/// </summary>
public static class HydraulicScenarioLibrary
{
    public const ulong DefaultSeed = 20261127UL;

    // Standard DN150 industrial water equipment catalog specs
    public static TankSpec StandardTank20m3(double initialVolM3 = 10.0, bool allowOverflow = true) =>
        new(CrossSectionAreaM2: 5.3092915845667505, MaxHeightM: 3.766980898261052, InitialVolumeM3: initialVolM3, AllowOverflow: allowOverflow);

    public static PumpCurveSpec StandardTransferPump(bool running = true, double speed = 1.0) =>
        new(ShutoffHeadM: 42.0,
            RatedFlowM3s: 0.025, // 90 m³/h
            RatedHeadM: 30.0,
            RatedSpeedRpm: 1780.0,
            BestEfficiencyFraction: 0.78,
            RatedElectricalPowerW: 12_500.0,
            ShutoffPowerFraction: 0.35,
            CurveExponent: 2.0,
            InitialRunning: running,
            InitialRelativeSpeed: speed);

    public static PipeSpec StandardPipeDn150(double lengthM, double minorLossK = 1.2) =>
        new(LengthM: lengthM, InnerDiameterM: 0.15, RoughnessM: 4.5e-5, MinorLossK: minorLossK);

    public static HydraulicScenarioBundle CreateScenario(
        HydraulicScenarioId id,
        ulong seed = DefaultSeed,
        double tickDtSeconds = 0.5)
    {
        return id switch
        {
            HydraulicScenarioId.H01_TankMassBalance => BuildH01(seed, tickDtSeconds),
            HydraulicScenarioId.H02_TankToTankGravity => BuildH02(seed, tickDtSeconds),
            HydraulicScenarioId.H03_TwoReservoirsPipe => BuildH03(seed, tickDtSeconds),
            HydraulicScenarioId.H04_PumpSystemCurve => BuildH04(seed, tickDtSeconds),
            HydraulicScenarioId.H05_ParallelPumps => BuildH05(seed, tickDtSeconds),
            HydraulicScenarioId.H06_ValveThrottleShutoff => BuildH06(seed, tickDtSeconds),
            HydraulicScenarioId.H07_BranchedNetwork => BuildH07(seed, tickDtSeconds),
            HydraulicScenarioId.H08_RecirculationLoop => BuildH08(seed, tickDtSeconds),
            HydraulicScenarioId.H09_EmptyFullOverflow => BuildH09(seed, tickDtSeconds),
            HydraulicScenarioId.H10_DisconnectedDiagnostics => BuildH10(seed, tickDtSeconds),
            HydraulicScenarioId.H11_MultipleIndependentNetworks => BuildH11(seed, tickDtSeconds),
            HydraulicScenarioId.H12_MultiFacilitySharedHeader => BuildH12(seed, tickDtSeconds),
            HydraulicScenarioId.LiveComplex_S1_25Eq => BuildLiveVisualComplex(ScalabilityScenarioId.S1, id, seed, tickDtSeconds),
            HydraulicScenarioId.LiveComplex_S2_100Eq => BuildLiveVisualComplex(ScalabilityScenarioId.S2, id, seed, tickDtSeconds),
            HydraulicScenarioId.LiveComplex_S3_500Eq => BuildLiveVisualComplex(ScalabilityScenarioId.S3, id, seed, tickDtSeconds),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
    }

    public static HydraulicNetworkDefinition CreateInvalidTopologyFixture()
    {
        // Deliberately invalid topology: negative pipe diameter + broken endpoint + self-loop
        return new HydraulicNetworkDefinition(
            "NET-INVALID",
            "Invalid Topology Validation Fixture",
            "FAC-INVALID",
            FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("N1", "Node 1", HydraulicNodeKind.Junction, 0.0),
                new HydraulicNodeDefinition("N2", "Tank Bad", HydraulicNodeKind.Tank, 0.0, Tank: new TankSpec(-1.0, 2.0, 5.0))
            ],
            [
                new HydraulicLinkDefinition("L-BAD-PIPE", "Bad Pipe", HydraulicLinkKind.Pipe, "N1", "N-MISSING", Pipe: new PipeSpec(10.0, -0.15, 4.5e-5)),
                new HydraulicLinkDefinition("L-SELF", "Self Loop", HydraulicLinkKind.Pipe, "N1", "N1", Pipe: StandardPipeDn150(5.0))
            ]);
    }

    /// <summary>
    /// Builds progressive headless scalability complexes for benchmarks (25, 100, 500, 1,000, 2,500 equipments)
    /// explicitly supporting both independent networks AND one large physically coupled plant network.
    /// </summary>
    public static HydraulicScenarioBundle BuildHeadlessScalabilityComplex(
        int targetEquipments,
        HydraulicTopologyPattern pattern,
        ulong seed = DefaultSeed,
        double tickDtSeconds = 0.5)
    {
        // Each industrial transfer bay has 10 identifiable equipments (TK-01, TK-02, P-01, V-01, V-02, CV-01, PI-01, PI-02, MCC-01, Catwalk)
        // Mapped to 5 hydraulic nodes + 5 hydraulic links per bay!
        int fullBays = Math.Max(1, targetEquipments / 10);
        int extraEq = Math.Max(0, targetEquipments - fullBays * 10);
        int totalBays = fullBays + (extraEq > 0 ? 1 : 0);

        HydraulicSimulationEngine engine = new($"BENCH-{pattern}-{targetEquipments}eq", seed, tickDtSeconds);
        int totalNodes = 0;
        int totalLinks = 0;
        int largestCompNodes = 0;
        int largestCompLinks = 0;

        if (pattern == HydraulicTopologyPattern.IndependentNetworks)
        {
            for (int b = 0; b < totalBays; b++)
            {
                string netId = $"NET-{b + 1:000}";
                HydraulicNetworkDefinition net = BuildStandardStationNetwork(
                    netId,
                    $"Station Bay {b + 1:000}",
                    $"FAC-{(b / 8) + 1:00}",
                    initialTk1Vol: 12.0 + (b % 5) * 0.8,
                    initialTk2Vol: 6.0 + (b % 4) * 0.6,
                    pumpSpeed: 0.90 + (b % 5) * 0.04,
                    demandM3s: 0.012 + (b % 3) * 0.002);
                engine.RegisterNetwork(net);
                totalNodes += net.Nodes.Count;
                totalLinks += net.Links.Count;
                largestCompNodes = Math.Max(largestCompNodes, net.Nodes.Count);
                largestCompLinks = Math.Max(largestCompLinks, net.Links.Count);
            }
        }
        else
        {
            // ONE SINGLE PHYSICALLY COUPLED LOOPED PLANT NETWORK!
            // Shared regional intake reservoir feeds a ring/grid trunk header connecting ALL bays into one SPD graph!
            List<HydraulicNodeDefinition> nodes = [];
            List<HydraulicLinkDefinition> links = [];
            List<InstrumentSpec> instruments = [];

            nodes.Add(new HydraulicNodeDefinition("RES-MAIN", "Regional Supply Reservoir", HydraulicNodeKind.Reservoir, 0.0,
                Reservoir: new ReservoirSpec(18.0)));

            string prevHeaderNode = "RES-MAIN";
            string firstHeaderNode = "";

            for (int b = 0; b < totalBays; b++)
            {
                string tag = $"B{b + 1:000}";
                string hdr = $"HDR-{tag}";
                string tkSuc = $"TK1-{tag}";
                string jSuc = $"JS-{tag}";
                string jDis = $"JD-{tag}";
                string jOut = $"JO-{tag}";
                string cons = $"DEM-{tag}";

                nodes.Add(new HydraulicNodeDefinition(hdr, $"Trunk Header {tag}", HydraulicNodeKind.Junction, 0.0));
                nodes.Add(new HydraulicNodeDefinition(tkSuc, $"Buffer Tank {tag}", HydraulicNodeKind.Tank, 0.0,
                    Tank: StandardTank20m3(11.0 + (b % 6) * 0.7)));
                nodes.Add(new HydraulicNodeDefinition(jSuc, $"Suction Node {tag}", HydraulicNodeKind.Junction, 0.5));
                nodes.Add(new HydraulicNodeDefinition(jDis, $"Discharge Node {tag}", HydraulicNodeKind.Junction, 1.0));
                nodes.Add(new HydraulicNodeDefinition(jOut, $"Valve Outlet {tag}", HydraulicNodeKind.Junction, 1.2));
                nodes.Add(new HydraulicNodeDefinition(cons, $"Process Unit {tag}", HydraulicNodeKind.Consumer, 6.0 + (b % 4) * 1.5,
                    Consumer: new ConsumerSpec(0.010 + (b % 3) * 0.002, 0.0, 120_000.0)));

                if (b == 0) firstHeaderNode = hdr;

                // Connect trunk header (DN400 main) sequentially + periodic cross-ties forming real closed hydraulic loops!
                links.Add(new HydraulicLinkDefinition($"TRUNK-{tag}", $"Trunk Main {tag}", HydraulicLinkKind.Pipe, prevHeaderNode, hdr,
                    Pipe: new PipeSpec(25.0, 0.40, 4.5e-5, 0.4)));

                if (b >= 4 && b % 4 == 0)
                {
                    string crossTarget = $"HDR-B{b - 3:000}";
                    links.Add(new HydraulicLinkDefinition($"LOOP-{tag}", $"Ring Tie {tag}", HydraulicLinkKind.Pipe, hdr, crossTarget,
                        Pipe: new PipeSpec(45.0, 0.30, 4.5e-5, 0.8)));
                }

                // Feed buffer tank from trunk header, then pump from buffer tank through valve & check valve to process consumer
                links.Add(new HydraulicLinkDefinition($"FEED-{tag}", $"Tank Feed {tag}", HydraulicLinkKind.Pipe, hdr, tkSuc,
                    Pipe: StandardPipeDn150(14.0, 1.5)));
                links.Add(new HydraulicLinkDefinition($"SUC-{tag}", $"Suction Pipe {tag}", HydraulicLinkKind.Pipe, tkSuc, jSuc,
                    Pipe: StandardPipeDn150(4.0, 0.8)));
                links.Add(new HydraulicLinkDefinition($"P-{tag}", $"Centrifugal Pump {tag}", HydraulicLinkKind.Pump, jSuc, jDis,
                    Pump: StandardTransferPump(running: true, speed: 0.92 + (b % 4) * 0.03)));
                links.Add(new HydraulicLinkDefinition($"V-{tag}", $"Control Valve {tag}", HydraulicLinkKind.Valve, jDis, jOut,
                    Valve: new ValveSpec(0.15, ValveKind.ControlGlobe, 0.4, 25.0, 0.85)));
                links.Add(new HydraulicLinkDefinition($"DIS-{tag}", $"Discharge Pipe {tag}", HydraulicLinkKind.Pipe, jOut, cons,
                    Pipe: StandardPipeDn150(28.0, 1.4)));

                if (b < 20)
                {
                    instruments.Add(new InstrumentSpec($"FT-{tag}", $"Flow {tag}", InstrumentMeasurementKind.FlowRateM3s, $"DIS-{tag}", "m³/h"));
                    instruments.Add(new InstrumentSpec($"PT-{tag}", $"Pressure {tag}", InstrumentMeasurementKind.GaugePressurePa, jDis, "bar"));
                    instruments.Add(new InstrumentSpec($"LT-{tag}", $"Level {tag}", InstrumentMeasurementKind.TankLevelM, tkSuc, "m"));
                }

                prevHeaderNode = hdr;
            }

            if (totalBays >= 3)
            {
                // Close master ring back to first header node
                links.Add(new HydraulicLinkDefinition("TRUNK-RING-CLOSE", "Master Ring Return", HydraulicLinkKind.Pipe, prevHeaderNode, firstHeaderNode,
                    Pipe: new PipeSpec(60.0, 0.35, 4.5e-5, 1.0)));
            }

            HydraulicNetworkDefinition coupled = new("NET-COUPLED-MAIN", $"Coupled Plant ({targetEquipments} eq)", "FAC-COMPLEX", FluidProperties.IndustrialWater20C, nodes, links, instruments);
            engine.RegisterNetwork(coupled);
            totalNodes = coupled.Nodes.Count;
            totalLinks = coupled.Links.Count;
            largestCompNodes = coupled.Nodes.Count;
            largestCompLinks = coupled.Links.Count;
        }

        // Lightweight manifest placeholder for headless runs
        ScalabilityScenarioManifest visual = ScalabilityScenarioGenerator.Generate(ScalabilityScenarioId.PilotM1, seed);
        return new HydraulicScenarioBundle
        {
            ScenarioId = HydraulicScenarioId.LiveComplex_S1_25Eq,
            Code = $"BENCH-{pattern}-{targetEquipments}",
            TitlePt = $"Benchmark {pattern} ({targetEquipments} eq)",
            TitleEn = $"Benchmark {pattern} ({targetEquipments} eq)",
            DescriptionPt = "Cenário escalável headless para medição de solver hidráulico.",
            DescriptionEn = "Scalable headless scenario for hydraulic solver benchmarking.",
            Engine = engine,
            VisualManifest = visual,
            BindingsByEquipmentId = new Dictionary<string, EquipmentHydraulicBinding>(),
            TotalHydraulicNodes = totalNodes,
            TotalHydraulicLinks = totalLinks,
            LargestCoupledComponentNodes = largestCompNodes,
            LargestCoupledComponentLinks = largestCompLinks,
            EquipmentCount = targetEquipments
        };
    }

    // ==================== H01 — Tank with known inflow & outflow ====================
    private static HydraulicScenarioBundle BuildH01(ulong seed, double dt)
    {
        HydraulicSimulationEngine engine = new("H01", seed, dt);
        HydraulicNetworkDefinition net = new(
            "NET-H01", "H01 — Tank Mass Balance", "FAC-H01", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("RES-IN", "Supply Main (25 m)", HydraulicNodeKind.Reservoir, 0.0, Reservoir: new ReservoirSpec(25.0)),
                new HydraulicNodeDefinition("TK-01", "Storage Tank TK-01", HydraulicNodeKind.Tank, 0.0, Tank: StandardTank20m3(10.0, allowOverflow: true)),
                new HydraulicNodeDefinition("J-OUT", "Discharge Tap", HydraulicNodeKind.Junction, 0.0),
                new HydraulicNodeDefinition("DEM-OUT", "Process Consumer", HydraulicNodeKind.Consumer, 0.0, Consumer: new ConsumerSpec(0.008, 0.0, 10_000.0))
            ],
            [
                new HydraulicLinkDefinition("PIPE-IN", "Inlet Line DN100", HydraulicLinkKind.Pipe, "RES-IN", "TK-01", Pipe: new PipeSpec(65.0, 0.10, 4.5e-5, 2.0)),
                new HydraulicLinkDefinition("V-OUT", "Outlet Valve V-01", HydraulicLinkKind.Valve, "TK-01", "J-OUT", Valve: new ValveSpec(0.15, ValveKind.Gate, 0.3, 25.0, 1.0)),
                new HydraulicLinkDefinition("PIPE-OUT", "Outlet Pipe", HydraulicLinkKind.Pipe, "J-OUT", "DEM-OUT", Pipe: StandardPipeDn150(15.0, 1.0))
            ],
            [
                new InstrumentSpec("FT-01", "Inlet Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-IN", "m³/h"),
                new InstrumentSpec("FT-02", "Outlet Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-OUT", "m³/h"),
                new InstrumentSpec("LT-01", "Tank TK-01 Level", InstrumentMeasurementKind.TankLevelM, "TK-01", "m"),
                new InstrumentSpec("PT-01", "Outlet Pressure", InstrumentMeasurementKind.GaugePressurePa, "J-OUT", "bar")
            ]);
        engine.RegisterNetwork(net);

        return WrapSingleStationVisual(HydraulicScenarioId.H01_TankMassBalance, "H01",
            "H01 — Balanço de Massa em Tanque", "H01 — Tank Mass Balance",
            "Tanque TK-01 com entrada pressurizada conhecida e saída para consumidor, auditando conservação exata de massa.",
            "Tank TK-01 with known pressurized inflow and consumer outflow auditing exact mass conservation.",
            engine, seed, net,
            tank1Node: "TK-01", tank2Node: null, pumpLink: null, v1Link: "V-OUT", v2Link: null, cvLink: null, pi1Node: "J-OUT", pi2Node: "DEM-OUT");
    }

    // ==================== H02 — Gravity transfer between two tanks ====================
    private static HydraulicScenarioBundle BuildH02(ulong seed, double dt)
    {
        HydraulicSimulationEngine engine = new("H02", seed, dt);
        HydraulicNetworkDefinition net = new(
            "NET-H02", "H02 — Tank-to-Tank Gravity Transfer", "FAC-H02", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("TK-01", "Elevated Source Tank TK-01", HydraulicNodeKind.Tank, 2.5, Tank: StandardTank20m3(16.0, allowOverflow: true)),
                new HydraulicNodeDefinition("J-MID", "Transfer Valve Node", HydraulicNodeKind.Junction, 0.5),
                new HydraulicNodeDefinition("TK-02", "Receiving Tank TK-02", HydraulicNodeKind.Tank, 0.0, Tank: StandardTank20m3(4.0, allowOverflow: true))
            ],
            [
                new HydraulicLinkDefinition("V-01", "Transfer Valve V-01", HydraulicLinkKind.Valve, "TK-01", "J-MID", Valve: new ValveSpec(0.15, ValveKind.Gate, 0.35, 25.0, 1.0)),
                new HydraulicLinkDefinition("PIPE-TR", "Transfer Line DN150", HydraulicLinkKind.Pipe, "J-MID", "TK-02", Pipe: StandardPipeDn150(32.0, 1.8))
            ],
            [
                new InstrumentSpec("LT-01", "Source Level TK-01", InstrumentMeasurementKind.TankLevelM, "TK-01", "m"),
                new InstrumentSpec("LT-02", "Dest Level TK-02", InstrumentMeasurementKind.TankLevelM, "TK-02", "m"),
                new InstrumentSpec("FT-01", "Transfer Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-TR", "m³/h"),
                new InstrumentSpec("PT-01", "Midpoint Pressure", InstrumentMeasurementKind.GaugePressurePa, "J-MID", "bar")
            ]);
        engine.RegisterNetwork(net);

        return WrapSingleStationVisual(HydraulicScenarioId.H02_TankToTankGravity, "H02",
            "H02 — Transferência Gravitacional entre Tanques", "H02 — Tank-to-Tank Gravity Transfer",
            "Dois tanques em elevações distintas equalizando níveis por gravidade com conservação exata (V1 + V2 = 20 m³).",
            "Two tanks at distinct elevations equalizing heads by gravity with exact conservation (V1 + V2 = 20 m³).",
            engine, seed, net,
            tank1Node: "TK-01", tank2Node: "TK-02", pumpLink: null, v1Link: "V-01", v2Link: null, cvLink: null, pi1Node: "J-MID", pi2Node: "TK-02");
    }

    // ==================== H03 — Two fixed-head reservoirs connected by pipe ====================
    private static HydraulicScenarioBundle BuildH03(ulong seed, double dt)
    {
        HydraulicSimulationEngine engine = new("H03", seed, dt);
        HydraulicNetworkDefinition net = new(
            "NET-H03", "H03 — Two Reservoirs Pipe Flow", "FAC-H03", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("RES-HIGH", "Upper Reservoir (35 m)", HydraulicNodeKind.Reservoir, 0.0, Reservoir: new ReservoirSpec(35.0)),
                new HydraulicNodeDefinition("J-MID", "Midpoint Tap", HydraulicNodeKind.Junction, 5.0),
                new HydraulicNodeDefinition("RES-LOW", "Lower Reservoir (15 m)", HydraulicNodeKind.Reservoir, 0.0, Reservoir: new ReservoirSpec(15.0, IsExternalSupply: false))
            ],
            [
                new HydraulicLinkDefinition("PIPE-1", "Upper Pipe DN150 (60m)", HydraulicLinkKind.Pipe, "RES-HIGH", "J-MID", Pipe: new PipeSpec(60.0, 0.15, 4.5e-5, 1.25)),
                new HydraulicLinkDefinition("PIPE-2", "Lower Pipe DN150 (60m)", HydraulicLinkKind.Pipe, "J-MID", "RES-LOW", Pipe: new PipeSpec(60.0, 0.15, 4.5e-5, 1.25))
            ],
            [
                new InstrumentSpec("FT-01", "Pipe Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-1", "m³/h"),
                new InstrumentSpec("PT-01", "Midpoint Pressure", InstrumentMeasurementKind.GaugePressurePa, "J-MID", "bar")
            ]);
        engine.RegisterNetwork(net);

        return WrapSingleStationVisual(HydraulicScenarioId.H03_TwoReservoirsPipe, "H03",
            "H03 — Reservatórios Conectados por Tubulação", "H03 — Two Reservoirs Connected by Pipe",
            "Referência analítica Darcy-Weisbach/Churchill entre dois reservatórios de carga fixa (ΔH = 20 m, L = 120 m).",
            "Analytical Darcy-Weisbach/Churchill benchmark between two fixed-head reservoirs (ΔH = 20 m, L = 120 m).",
            engine, seed, net,
            tank1Node: "RES-HIGH", tank2Node: "RES-LOW", pumpLink: null, v1Link: null, v2Link: null, cvLink: null, pi1Node: "J-MID", pi2Node: "RES-LOW");
    }

    // ==================== H04 — Centrifugal pump & system curve ====================
    private static HydraulicScenarioBundle BuildH04(ulong seed, double dt)
    {
        HydraulicSimulationEngine engine = new("H04", seed, dt);
        HydraulicNetworkDefinition net = new(
            "NET-H04", "H04 — Pump & System Curve", "FAC-H04", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("TK-01", "Suction Tank TK-01", HydraulicNodeKind.Tank, 0.0, Tank: StandardTank20m3(15.0)),
                new HydraulicNodeDefinition("J-SUC", "Pump Suction", HydraulicNodeKind.Junction, 0.5),
                new HydraulicNodeDefinition("J-DIS", "Pump Discharge", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("J-CHK", "Post-Check Valve", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("J-VLV", "Post-Discharge Valve", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("TK-02", "Elevated Tank TK-02 (12m)", HydraulicNodeKind.Tank, 12.0, Tank: StandardTank20m3(4.0))
            ],
            [
                new HydraulicLinkDefinition("PIPE-SUC", "Suction Line", HydraulicLinkKind.Pipe, "TK-01", "J-SUC", Pipe: StandardPipeDn150(6.0, 1.0)),
                new HydraulicLinkDefinition("P-01", "Centrifugal Pump P-01", HydraulicLinkKind.Pump, "J-SUC", "J-DIS", Pump: StandardTransferPump(true, 1.0)),
                new HydraulicLinkDefinition("CV-01", "Check Valve CV-01", HydraulicLinkKind.Valve, "J-DIS", "J-CHK", Valve: new ValveSpec(0.15, ValveKind.Check, 1.5)),
                new HydraulicLinkDefinition("V-02", "Discharge Valve V-02", HydraulicLinkKind.Valve, "J-CHK", "J-VLV", Valve: new ValveSpec(0.15, ValveKind.Gate, 0.3, 25.0, 1.0)),
                new HydraulicLinkDefinition("PIPE-DIS", "Discharge Line (60m)", HydraulicLinkKind.Pipe, "J-VLV", "TK-02", Pipe: StandardPipeDn150(60.0, 2.2))
            ],
            [
                new InstrumentSpec("PT-SUC", "Suction Pressure", InstrumentMeasurementKind.GaugePressurePa, "J-SUC", "bar"),
                new InstrumentSpec("PT-DIS", "Discharge Pressure", InstrumentMeasurementKind.GaugePressurePa, "J-DIS", "bar"),
                new InstrumentSpec("FT-01", "Discharge Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-DIS", "m³/h"),
                new InstrumentSpec("LT-01", "Tank TK-01 Level", InstrumentMeasurementKind.TankLevelM, "TK-01", "m"),
                new InstrumentSpec("LT-02", "Tank TK-02 Level", InstrumentMeasurementKind.TankLevelM, "TK-02", "m")
            ]);
        engine.RegisterNetwork(net);

        return WrapSingleStationVisual(HydraulicScenarioId.H04_PumpSystemCurve, "H04",
            "H04 — Bomba Centrífuga e Curva do Sistema", "H04 — Centrifugal Pump & System Curve",
            "Estação EST-VM-01 operando com curva característica da bomba P-01, leis de afinidade, retenção CV-01 e elevação de 12 m.",
            "EST-VM-01 transfer station running centrifugal pump P-01 curve, affinity laws, check valve CV-01, and 12 m lift.",
            engine, seed, net,
            tank1Node: "TK-01", tank2Node: "TK-02", pumpLink: "P-01", v1Link: null, v2Link: "V-02", cvLink: "CV-01", pi1Node: "J-SUC", pi2Node: "J-DIS");
    }

    // ==================== H05 — Parallel centrifugal pumps ====================
    private static HydraulicScenarioBundle BuildH05(ulong seed, double dt)
    {
        HydraulicSimulationEngine engine = new("H05", seed, dt);
        HydraulicNetworkDefinition net = new(
            "NET-H05", "H05 — Parallel Centrifugal Pumps", "FAC-H05", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("RES-SUC", "Suction Header (2 m)", HydraulicNodeKind.Reservoir, 0.0, Reservoir: new ReservoirSpec(2.0)),
                new HydraulicNodeDefinition("J-S1", "Pump 1 Suction", HydraulicNodeKind.Junction, 0.5),
                new HydraulicNodeDefinition("J-S2", "Pump 2 Suction", HydraulicNodeKind.Junction, 0.5),
                new HydraulicNodeDefinition("J-D1", "Pump 1 Discharge", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("J-D2", "Pump 2 Discharge", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("J-MAN", "Common Discharge Manifold", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("RES-DIS", "Elevated Header (22 m)", HydraulicNodeKind.Reservoir, 0.0, Reservoir: new ReservoirSpec(22.0, IsExternalSupply: false))
            ],
            [
                new HydraulicLinkDefinition("PIPE-S1", "Suction 1", HydraulicLinkKind.Pipe, "RES-SUC", "J-S1", Pipe: StandardPipeDn150(5.0, 0.8)),
                new HydraulicLinkDefinition("PIPE-S2", "Suction 2", HydraulicLinkKind.Pipe, "RES-SUC", "J-S2", Pipe: StandardPipeDn150(5.0, 0.8)),
                new HydraulicLinkDefinition("P-01", "Pump P-01", HydraulicLinkKind.Pump, "J-S1", "J-D1", Pump: StandardTransferPump(true, 1.0)),
                new HydraulicLinkDefinition("P-02", "Pump P-02", HydraulicLinkKind.Pump, "J-S2", "J-D2", Pump: StandardTransferPump(true, 1.0)),
                new HydraulicLinkDefinition("CV-01", "Check Valve 1", HydraulicLinkKind.Valve, "J-D1", "J-MAN", Valve: new ValveSpec(0.15, ValveKind.Check, 1.5)),
                new HydraulicLinkDefinition("CV-02", "Check Valve 2", HydraulicLinkKind.Valve, "J-D2", "J-MAN", Valve: new ValveSpec(0.15, ValveKind.Check, 1.5)),
                new HydraulicLinkDefinition("PIPE-TRUNK", "Common Discharge Trunk", HydraulicLinkKind.Pipe, "J-MAN", "RES-DIS", Pipe: StandardPipeDn150(95.0, 2.5))
            ],
            [
                new InstrumentSpec("FT-P1", "Pump 1 Flow", InstrumentMeasurementKind.FlowRateM3s, "P-01", "m³/h"),
                new InstrumentSpec("FT-P2", "Pump 2 Flow", InstrumentMeasurementKind.FlowRateM3s, "P-02", "m³/h"),
                new InstrumentSpec("FT-TOT", "Total Trunk Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-TRUNK", "m³/h"),
                new InstrumentSpec("PT-MAN", "Manifold Pressure", InstrumentMeasurementKind.GaugePressurePa, "J-MAN", "bar")
            ]);
        engine.RegisterNetwork(net);

        return WrapSingleStationVisual(HydraulicScenarioId.H05_ParallelPumps, "H05",
            "H05 — Bombas Centrífugas em Paralelo", "H05 — Parallel Centrifugal Pumps",
            "Duas bombas idênticas P-01 e P-02 em paralelo com válvulas de retenção CV-01/CV-02 alimentando tronco comum.",
            "Two identical parallel pumps P-01 and P-02 with check valves CV-01/CV-02 feeding a common discharge trunk.",
            engine, seed, net,
            tank1Node: "RES-SUC", tank2Node: "RES-DIS", pumpLink: "P-01", v1Link: null, v2Link: null, cvLink: "CV-01", pi1Node: "J-D1", pi2Node: "J-MAN");
    }

    // ==================== H06 — Variable control valve & topological shutoff ====================
    private static HydraulicScenarioBundle BuildH06(ulong seed, double dt)
    {
        HydraulicSimulationEngine engine = new("H06", seed, dt);
        HydraulicNetworkDefinition net = new(
            "NET-H06", "H06 — Valve Throttle & Shutoff", "FAC-H06", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("TK-01", "Supply Tank TK-01", HydraulicNodeKind.Tank, 0.0, Tank: StandardTank20m3(16.0)),
                new HydraulicNodeDefinition("J-SUC", "Suction", HydraulicNodeKind.Junction, 0.5),
                new HydraulicNodeDefinition("J-DIS", "Pump Discharge", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("J-POST-V", "Downstream of FCV-01", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("DEM-01", "Process Consumer", HydraulicNodeKind.Consumer, 4.0, Consumer: new ConsumerSpec(0.020, 0.0, 120_000.0))
            ],
            [
                new HydraulicLinkDefinition("PIPE-SUC", "Suction Pipe", HydraulicLinkKind.Pipe, "TK-01", "J-SUC", Pipe: StandardPipeDn150(5.0, 0.8)),
                new HydraulicLinkDefinition("P-01", "Pump P-01", HydraulicLinkKind.Pump, "J-SUC", "J-DIS", Pump: StandardTransferPump(true, 1.0)),
                new HydraulicLinkDefinition("FCV-01", "Control Valve FCV-01", HydraulicLinkKind.Valve, "J-DIS", "J-POST-V", Valve: new ValveSpec(0.15, ValveKind.ControlGlobe, 0.6, 25.0, 0.70)),
                new HydraulicLinkDefinition("PIPE-DIS", "Delivery Pipe", HydraulicLinkKind.Pipe, "J-POST-V", "DEM-01", Pipe: StandardPipeDn150(35.0, 1.5))
            ],
            [
                new InstrumentSpec("FT-01", "Controlled Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-DIS", "m³/h"),
                new InstrumentSpec("PT-UP", "Valve Upstream Pressure", InstrumentMeasurementKind.GaugePressurePa, "J-DIS", "bar"),
                new InstrumentSpec("PT-DN", "Valve Downstream Pressure", InstrumentMeasurementKind.GaugePressurePa, "J-POST-V", "bar")
            ]);
        engine.RegisterNetwork(net);

        return WrapSingleStationVisual(HydraulicScenarioId.H06_ValveThrottleShutoff, "H06",
            "H06 — Válvula Variável e Bloqueio Topológico", "H06 — Variable Control Valve & Shutoff",
            "Controle contínuo de vazão na válvula FCV-01 e bloqueio topológico total (0%) com consumo elétrico em shutoff.",
            "Continuous flow throttling via FCV-01 and full topological shutoff (0%) with dead-head electrical power.",
            engine, seed, net,
            tank1Node: "TK-01", tank2Node: null, pumpLink: "P-01", v1Link: "FCV-01", v2Link: "FCV-01", cvLink: null, pi1Node: "J-DIS", pi2Node: "J-POST-V");
    }

    // ==================== H07 — Branched manifold network ====================
    private static HydraulicScenarioBundle BuildH07(ulong seed, double dt)
    {
        HydraulicSimulationEngine engine = new("H07", seed, dt);
        HydraulicNetworkDefinition net = new(
            "NET-H07", "H07 — Branched Manifold Network", "FAC-H07", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("RES-MAIN", "Elevated Main (38 m)", HydraulicNodeKind.Reservoir, 0.0, Reservoir: new ReservoirSpec(38.0)),
                new HydraulicNodeDefinition("J-MAN", "Distribution Manifold", HydraulicNodeKind.Junction, 2.0),
                new HydraulicNodeDefinition("DEM-A", "Consumer A (Low, z=2m)", HydraulicNodeKind.Consumer, 2.0, Consumer: new ConsumerSpec(0.016, 0.0, 140_000.0)),
                new HydraulicNodeDefinition("DEM-B", "Consumer B (High, z=15m)", HydraulicNodeKind.Consumer, 15.0, Consumer: new ConsumerSpec(0.012, 0.0, 140_000.0))
            ],
            [
                new HydraulicLinkDefinition("PIPE-TRUNK", "Trunk Line DN200", HydraulicLinkKind.Pipe, "RES-MAIN", "J-MAN", Pipe: new PipeSpec(80.0, 0.20, 4.5e-5, 1.5)),
                new HydraulicLinkDefinition("PIPE-A", "Branch A DN125", HydraulicLinkKind.Pipe, "J-MAN", "DEM-A", Pipe: new PipeSpec(55.0, 0.125, 4.5e-5, 2.0)),
                new HydraulicLinkDefinition("PIPE-B", "Branch B DN125", HydraulicLinkKind.Pipe, "J-MAN", "DEM-B", Pipe: new PipeSpec(70.0, 0.125, 4.5e-5, 2.0))
            ],
            [
                new InstrumentSpec("FT-TRK", "Trunk Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-TRUNK", "m³/h"),
                new InstrumentSpec("FT-A", "Branch A Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-A", "m³/h"),
                new InstrumentSpec("FT-B", "Branch B Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-B", "m³/h"),
                new InstrumentSpec("PT-MAN", "Manifold Pressure", InstrumentMeasurementKind.GaugePressurePa, "J-MAN", "bar")
            ]);
        engine.RegisterNetwork(net);

        return WrapSingleStationVisual(HydraulicScenarioId.H07_BranchedNetwork, "H07",
            "H07 — Rede Ramificada com Dois Consumidores", "H07 — Branched Network (Dual Consumers)",
            "Manifold distribuidor atendendo consumidores em cotas distintas sob PDA (Wagner) e continuidade exata no nó J-MAN.",
            "Distribution manifold supplying two consumers at different elevations under PDA (Wagner) with exact junction continuity.",
            engine, seed, net,
            tank1Node: "RES-MAIN", tank2Node: null, pumpLink: null, v1Link: null, v2Link: null, cvLink: null, pi1Node: "J-MAN", pi2Node: "DEM-B");
    }

    // ==================== H08 — Recirculation loop ====================
    private static HydraulicScenarioBundle BuildH08(ulong seed, double dt)
    {
        HydraulicSimulationEngine engine = new("H08", seed, dt);
        HydraulicNetworkDefinition net = new(
            "NET-H08", "H08 — Recirculation Loop & Takeoff", "FAC-H08", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("TK-01", "Process Tank TK-01", HydraulicNodeKind.Tank, 0.0, Tank: StandardTank20m3(14.0)),
                new HydraulicNodeDefinition("J-SUC", "Pump Suction", HydraulicNodeKind.Junction, 0.5),
                new HydraulicNodeDefinition("J-HDR", "Recirculation Header", HydraulicNodeKind.Junction, 1.5),
                new HydraulicNodeDefinition("J-RET", "Return Valve Outlet", HydraulicNodeKind.Junction, 1.5),
                new HydraulicNodeDefinition("J-TAKE", "Takeoff Valve Outlet", HydraulicNodeKind.Junction, 1.5),
                new HydraulicNodeDefinition("DEM-PROC", "Process Takeoff Consumer", HydraulicNodeKind.Consumer, 6.0, Consumer: new ConsumerSpec(0.008, 0.0, 120_000.0))
            ],
            [
                new HydraulicLinkDefinition("PIPE-SUC", "Suction Pipe", HydraulicLinkKind.Pipe, "TK-01", "J-SUC", Pipe: StandardPipeDn150(5.0, 0.8)),
                new HydraulicLinkDefinition("P-01", "Recirculation Pump P-01", HydraulicLinkKind.Pump, "J-SUC", "J-HDR", Pump: StandardTransferPump(true, 1.0)),
                new HydraulicLinkDefinition("V-RECIRC", "Recirculation Valve", HydraulicLinkKind.Valve, "J-HDR", "J-RET", Valve: new ValveSpec(0.10, ValveKind.ControlGlobe, 1.0, 25.0, 0.55)),
                new HydraulicLinkDefinition("PIPE-RET", "Return Line to TK-01", HydraulicLinkKind.Pipe, "J-RET", "TK-01", Pipe: new PipeSpec(40.0, 0.10, 4.5e-5, 3.0)),
                new HydraulicLinkDefinition("V-PROC", "Process Valve", HydraulicLinkKind.Valve, "J-HDR", "J-TAKE", Valve: new ValveSpec(0.15, ValveKind.Gate, 0.4, 25.0, 1.0)),
                new HydraulicLinkDefinition("PIPE-PROC", "Process Takeoff Pipe", HydraulicLinkKind.Pipe, "J-TAKE", "DEM-PROC", Pipe: StandardPipeDn150(35.0, 1.6))
            ],
            [
                new InstrumentSpec("FT-PUMP", "Pump Total Flow", InstrumentMeasurementKind.FlowRateM3s, "P-01", "m³/h"),
                new InstrumentSpec("FT-RET", "Recirculation Return Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-RET", "m³/h"),
                new InstrumentSpec("FT-PROC", "Process Takeoff Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-PROC", "m³/h"),
                new InstrumentSpec("PT-HDR", "Header Pressure", InstrumentMeasurementKind.GaugePressurePa, "J-HDR", "bar")
            ]);
        engine.RegisterNetwork(net);

        return WrapSingleStationVisual(HydraulicScenarioId.H08_RecirculationLoop, "H08",
            "H08 — Malha de Recirculação com Derivação", "H08 — Recirculation Loop & Process Takeoff",
            "Bomba P-01 recircula parte da vazão de volta ao tanque TK-01 enquanto supre derivação de processo.",
            "Pump P-01 recirculates bypass flow back into TK-01 while simultaneously supplying the process takeoff.",
            engine, seed, net,
            tank1Node: "TK-01", tank2Node: null, pumpLink: "P-01", v1Link: "V-RECIRC", v2Link: "V-PROC", cvLink: null, pi1Node: "J-SUC", pi2Node: "J-HDR");
    }

    // ==================== H09 — Empty source & full destination overflow ====================
    private static HydraulicScenarioBundle BuildH09(ulong seed, double dt)
    {
        HydraulicSimulationEngine engine = new("H09", seed, dt);
        HydraulicNetworkDefinition net = new(
            "NET-H09", "H09 — Empty Source & Full Overflow Boundaries", "FAC-H09", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("TK-SRC", "Small Source Tank (0.8 m³)", HydraulicNodeKind.Tank, 0.0,
                    Tank: new TankSpec(CrossSectionAreaM2: 1.5, MaxHeightM: 2.0, InitialVolumeM3: 0.80, AllowOverflow: true)),
                new HydraulicNodeDefinition("J-SUC", "Pump Suction", HydraulicNodeKind.Junction, 0.2),
                new HydraulicNodeDefinition("J-DIS", "Pump Discharge", HydraulicNodeKind.Junction, 0.5),
                new HydraulicNodeDefinition("TK-DST", "Nearly Full Dest Tank (2.6/3.0 m³)", HydraulicNodeKind.Tank, 2.0,
                    Tank: new TankSpec(CrossSectionAreaM2: 1.5, MaxHeightM: 2.0, InitialVolumeM3: 2.60, AllowOverflow: true))
            ],
            [
                new HydraulicLinkDefinition("PIPE-SUC", "Suction", HydraulicLinkKind.Pipe, "TK-SRC", "J-SUC", Pipe: StandardPipeDn150(4.0, 0.8)),
                new HydraulicLinkDefinition("P-01", "Transfer Pump P-01", HydraulicLinkKind.Pump, "J-SUC", "J-DIS", Pump: StandardTransferPump(true, 1.0)),
                new HydraulicLinkDefinition("PIPE-DIS", "Discharge", HydraulicLinkKind.Pipe, "J-DIS", "TK-DST", Pipe: StandardPipeDn150(20.0, 1.5))
            ],
            [
                new InstrumentSpec("LT-SRC", "Source Level", InstrumentMeasurementKind.TankLevelM, "TK-SRC", "m"),
                new InstrumentSpec("LT-DST", "Destination Level", InstrumentMeasurementKind.TankLevelM, "TK-DST", "m"),
                new InstrumentSpec("FT-01", "Transfer Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-DIS", "m³/h")
            ]);
        engine.RegisterNetwork(net);

        return WrapSingleStationVisual(HydraulicScenarioId.H09_EmptyFullOverflow, "H09",
            "H09 — Origem Vazia, Destino Cheio e Extravasamento", "H09 — Empty Source, Full Tank & Overflow",
            "Exercita subdivisão temporal exata por eventos ao encher TK-DST (extravasamento contabilizado) e esvaziar TK-SRC sem clamps.",
            "Exercises exact event-driven sub-stepping as TK-DST reaches full overflow and TK-SRC drains empty with zero mass clamps.",
            engine, seed, net,
            tank1Node: "TK-SRC", tank2Node: "TK-DST", pumpLink: "P-01", v1Link: null, v2Link: null, cvLink: null, pi1Node: "J-SUC", pi2Node: "J-DIS");
    }

    // ==================== H10 — Disconnected island & diagnostics ====================
    private static HydraulicScenarioBundle BuildH10(ulong seed, double dt)
    {
        HydraulicSimulationEngine engine = new("H10", seed, dt);
        HydraulicNetworkDefinition net = new(
            "NET-H10", "H10 — Disconnected Island Diagnostics", "FAC-H10", FluidProperties.IndustrialWater20C,
            [
                // Valid active component
                new HydraulicNodeDefinition("RES-OK", "Supply (20 m)", HydraulicNodeKind.Reservoir, 0.0, Reservoir: new ReservoirSpec(20.0)),
                new HydraulicNodeDefinition("DEM-OK", "Active Consumer", HydraulicNodeKind.Consumer, 0.0, Consumer: new ConsumerSpec(0.010, 0.0, 80_000.0)),
                // Floating isolated island with zero fixed-head reference!
                new HydraulicNodeDefinition("J-ISO-1", "Isolated Junction 1", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("DEM-ISO", "Isolated Consumer", HydraulicNodeKind.Consumer, 1.0, Consumer: new ConsumerSpec(0.008, 0.0, 80_000.0))
            ],
            [
                new HydraulicLinkDefinition("PIPE-OK", "Active Line", HydraulicLinkKind.Pipe, "RES-OK", "DEM-OK", Pipe: StandardPipeDn150(30.0, 1.2)),
                new HydraulicLinkDefinition("PIPE-ISO", "Floating Pipe", HydraulicLinkKind.Pipe, "J-ISO-1", "DEM-ISO", Pipe: StandardPipeDn150(20.0, 1.0))
            ],
            [
                new InstrumentSpec("FT-OK", "Active Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-OK", "m³/h"),
                new InstrumentSpec("FT-ISO", "Isolated Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-ISO", "m³/h")
            ]);
        engine.RegisterNetwork(net);

        return WrapSingleStationVisual(HydraulicScenarioId.H10_DisconnectedDiagnostics, "H10",
            "H10 — Ilha Desconectada e Diagnóstico Seguro", "H10 — Disconnected Island & Diagnostics",
            "Combina sub-rede ativa e ilha isolada sem referência de carga: diagnóstico explícito, vazão nula segura e zero NaN.",
            "Combines an active sub-network and a floating island without reference head: explicit diagnostics, safe zero flow, zero NaN.",
            engine, seed, net,
            tank1Node: "RES-OK", tank2Node: null, pumpLink: null, v1Link: null, v2Link: null, cvLink: null, pi1Node: "DEM-OK", pi2Node: "DEM-ISO");
    }

    // ==================== H11 — Multiple independent networks ====================
    private static HydraulicScenarioBundle BuildH11(ulong seed, double dt)
    {
        HydraulicSimulationEngine engine = new("H11", seed, dt);
        engine.RegisterNetwork(BuildStandardStationNetwork("NET-01", "North Transfer Unit", "FAC-01", 15.0, 4.0, 1.00, 0.010));
        engine.RegisterNetwork(BuildStandardStationNetwork("NET-02", "Central Booster Unit", "FAC-02", 12.0, 6.0, 0.85, 0.012));
        engine.RegisterNetwork(BuildStandardStationNetwork("NET-03", "South Reserve Unit", "FAC-03", 18.0, 3.0, 1.08, 0.014));

        ScalabilityScenarioManifest visual = ScalabilityScenarioGenerator.Generate(ScalabilityScenarioId.S1, seed);
        Dictionary<string, EquipmentHydraulicBinding> bindings = BindManifestToMultiNetworks(visual, engine.Networks.ToList());
        return SummarizeMultiNetworkBundle(
            HydraulicScenarioId.H11_MultipleIndependentNetworks, "H11",
            "H11 — Múltiplas Redes Hidráulicas Independentes", "H11 — Multiple Independent Networks",
            "Três redes industriais independentes operando em velocidades diferentes sob o mesmo relógio determinístico.",
            "Three independent industrial networks running at distinct pump speeds on one synchronized deterministic clock.",
            engine, visual, bindings);
    }

    // ==================== H12 — Multi-facility simultaneous + shared reservoir ====================
    private static HydraulicScenarioBundle BuildH12(ulong seed, double dt)
    {
        HydraulicSimulationEngine engine = new("H12", seed, dt);

        // Coupled network serving Facility A and Facility B from a shared elevated tank/header!
        HydraulicNetworkDefinition coupledAB = new(
            "NET-SHARED-AB", "Shared Supply Header (Facilities A + B)", "FAC-AB", FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("TK-SHARED", "Shared Supply Tank (40 m³)", HydraulicNodeKind.Tank, 6.0,
                    Tank: new TankSpec(CrossSectionAreaM2: 10.0, MaxHeightM: 4.0, InitialVolumeM3: 32.0)),
                new HydraulicNodeDefinition("J-MAIN", "Shared Trunk Manifold", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("J-SUC-A", "Fac A Suction", HydraulicNodeKind.Junction, 0.5),
                new HydraulicNodeDefinition("J-DIS-A", "Fac A Discharge", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("DEM-A", "Facility A Process", HydraulicNodeKind.Consumer, 10.0, Consumer: new ConsumerSpec(0.016, 0.0, 130_000.0)),
                new HydraulicNodeDefinition("J-SUC-B", "Fac B Suction", HydraulicNodeKind.Junction, 0.5),
                new HydraulicNodeDefinition("J-DIS-B", "Fac B Discharge", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("DEM-B", "Facility B Process", HydraulicNodeKind.Consumer, 14.0, Consumer: new ConsumerSpec(0.014, 0.0, 130_000.0))
            ],
            [
                new HydraulicLinkDefinition("PIPE-TRUNK", "Shared Supply Trunk", HydraulicLinkKind.Pipe, "TK-SHARED", "J-MAIN", Pipe: new PipeSpec(25.0, 0.25, 4.5e-5, 1.0)),
                new HydraulicLinkDefinition("PIPE-SA", "Fac A Feed", HydraulicLinkKind.Pipe, "J-MAIN", "J-SUC-A", Pipe: StandardPipeDn150(12.0, 0.8)),
                new HydraulicLinkDefinition("P-A", "Fac A Pump", HydraulicLinkKind.Pump, "J-SUC-A", "J-DIS-A", Pump: StandardTransferPump(true, 1.0)),
                new HydraulicLinkDefinition("PIPE-DA", "Fac A Delivery", HydraulicLinkKind.Pipe, "J-DIS-A", "DEM-A", Pipe: StandardPipeDn150(45.0, 1.5)),
                new HydraulicLinkDefinition("PIPE-SB", "Fac B Feed", HydraulicLinkKind.Pipe, "J-MAIN", "J-SUC-B", Pipe: StandardPipeDn150(15.0, 0.8)),
                new HydraulicLinkDefinition("P-B", "Fac B Pump", HydraulicLinkKind.Pump, "J-SUC-B", "J-DIS-B", Pump: StandardTransferPump(true, 0.95)),
                new HydraulicLinkDefinition("PIPE-DB", "Fac B Delivery", HydraulicLinkKind.Pipe, "J-DIS-B", "DEM-B", Pipe: StandardPipeDn150(50.0, 1.5))
            ],
            [
                new InstrumentSpec("LT-SHARED", "Shared Tank Level", InstrumentMeasurementKind.TankLevelM, "TK-SHARED", "m"),
                new InstrumentSpec("FT-A", "Fac A Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-DA", "m³/h"),
                new InstrumentSpec("FT-B", "Fac B Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-DB", "m³/h"),
                new InstrumentSpec("PT-MAIN", "Shared Trunk Pressure", InstrumentMeasurementKind.GaugePressurePa, "J-MAIN", "bar")
            ]);

        engine.RegisterNetwork(coupledAB);
        // Independent Facility C running concurrently on the exact same simulation clock
        engine.RegisterNetwork(BuildStandardStationNetwork("NET-FAC-C", "Independent Facility C", "FAC-C", 14.0, 5.0, 0.96, 0.011));

        ScalabilityScenarioManifest visual = ScalabilityScenarioGenerator.Generate(ScalabilityScenarioId.S1, seed);
        Dictionary<string, EquipmentHydraulicBinding> bindings = BindManifestToMultiNetworks(visual, engine.Networks.ToList());
        return SummarizeMultiNetworkBundle(
            HydraulicScenarioId.H12_MultiFacilitySharedHeader, "H12",
            "H12 — Múltiplas Instalações (Acopladas + Independente)", "H12 — Multi-Facility (Shared Header + Independent)",
            "Instalações A e B acopladas por reservatório/tronco compartilhado operando simultaneamente com a instalação independente C.",
            "Facilities A and B coupled via a shared supply tank/header operating simultaneously alongside independent Facility C.",
            engine, visual, bindings);
    }

    // ==================== Live Physics S1 / S2 / S3 Graphical Complexes ====================
    private static HydraulicScenarioBundle BuildLiveVisualComplex(
        ScalabilityScenarioId visScen,
        HydraulicScenarioId hydId,
        ulong seed,
        double dt)
    {
        ScalabilityScenarioManifest visual = ScalabilityScenarioGenerator.Generate(visScen, seed);
        HydraulicSimulationEngine engine = new($"LIVE-{visScen}", seed, dt);

        // Group equipments by ProcessUnitId (each bay = 1 realistic transfer station!)
        var unitGroups = visual.Equipments
            .GroupBy(e => e.ProcessUnitId)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToList();

        Dictionary<string, EquipmentHydraulicBinding> bindings = new(StringComparer.Ordinal);
        int idx = 0;
        foreach (var grp in unitGroups)
        {
            idx++;
            string netId = $"NET-{grp.Key}";
            HydraulicNetworkDefinition net = BuildStandardStationNetwork(
                netId,
                $"Unit {grp.Key}",
                grp.First().SectorId,
                initialTk1Vol: 13.0 + (idx % 5) * 0.9,
                initialTk2Vol: 5.0 + (idx % 4) * 0.7,
                pumpSpeed: 0.92 + (idx % 5) * 0.03,
                demandM3s: 0.010 + (idx % 3) * 0.002);
            engine.RegisterNetwork(net);

            BindBayEquipments(grp.ToList(), net, bindings);
        }

        string code = visScen.ToString();
        return SummarizeMultiNetworkBundle(
            hydId,
            $"LIVE-{code}",
            $"Complexo {code} com Simulação Física Ativa ({visual.Equipments.Count} eq)",
            $"Live-Physics Complex {code} ({visual.Equipments.Count} eq)",
            $"Cenário gráfico AIR {code} conectado em tempo real ao solver hidráulico ISC ({unitGroups.Count} unidades).",
            $"AIR 3D complex {code} driven live by the ISC hydraulic solver ({unitGroups.Count} active process units).",
            engine, visual, bindings);
    }

    public static HydraulicNetworkDefinition BuildStandardStationNetwork(
        string networkId,
        string displayName,
        string facilityId,
        double initialTk1Vol,
        double initialTk2Vol,
        double pumpSpeed,
        double demandM3s)
    {
        return new HydraulicNetworkDefinition(
            networkId, displayName, facilityId, FluidProperties.IndustrialWater20C,
            [
                new HydraulicNodeDefinition("TK-01", "Suction Tank TK-01", HydraulicNodeKind.Tank, 0.0, Tank: StandardTank20m3(initialTk1Vol)),
                new HydraulicNodeDefinition("J-SUC", "Pump Suction", HydraulicNodeKind.Junction, 0.5),
                new HydraulicNodeDefinition("J-DIS", "Pump Discharge", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("J-CHK", "Post-Check Valve", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("J-V2", "Post-Discharge Valve", HydraulicNodeKind.Junction, 1.0),
                new HydraulicNodeDefinition("TK-02", "Receiving Tank TK-02", HydraulicNodeKind.Tank, 4.0, Tank: StandardTank20m3(initialTk2Vol)),
                new HydraulicNodeDefinition("DEM-EXP", "Export Consumer", HydraulicNodeKind.Consumer, 0.0, Consumer: new ConsumerSpec(demandM3s, 0.0, 20_000.0))
            ],
            [
                new HydraulicLinkDefinition("V-01", "Suction Valve V-01", HydraulicLinkKind.Valve, "TK-01", "J-SUC", Valve: new ValveSpec(0.15, ValveKind.Gate, 0.3, 25.0, 1.0)),
                new HydraulicLinkDefinition("P-01", "Centrifugal Pump P-01", HydraulicLinkKind.Pump, "J-SUC", "J-DIS", Pump: StandardTransferPump(true, pumpSpeed)),
                new HydraulicLinkDefinition("CV-01", "Check Valve CV-01", HydraulicLinkKind.Valve, "J-DIS", "J-CHK", Valve: new ValveSpec(0.15, ValveKind.Check, 1.5)),
                new HydraulicLinkDefinition("V-02", "Discharge Valve V-02", HydraulicLinkKind.Valve, "J-CHK", "J-V2", Valve: new ValveSpec(0.15, ValveKind.ControlGlobe, 0.45, 25.0, 0.85)),
                new HydraulicLinkDefinition("PIPE-TR", "Transfer Line", HydraulicLinkKind.Pipe, "J-V2", "TK-02", Pipe: StandardPipeDn150(38.0, 1.6)),
                new HydraulicLinkDefinition("PIPE-EXP", "Export Line", HydraulicLinkKind.Pipe, "TK-02", "DEM-EXP", Pipe: StandardPipeDn150(22.0, 1.2))
            ],
            [
                new InstrumentSpec("PI-01", "Suction Gauge", InstrumentMeasurementKind.GaugePressurePa, "J-SUC", "bar"),
                new InstrumentSpec("PI-02", "Discharge Gauge", InstrumentMeasurementKind.GaugePressurePa, "J-DIS", "bar"),
                new InstrumentSpec("FT-01", "Transfer Flow", InstrumentMeasurementKind.FlowRateM3s, "PIPE-TR", "m³/h"),
                new InstrumentSpec("LT-01", "TK-01 Level", InstrumentMeasurementKind.TankLevelM, "TK-01", "m"),
                new InstrumentSpec("LT-02", "TK-02 Level", InstrumentMeasurementKind.TankLevelM, "TK-02", "m")
            ]);
    }

    private static HydraulicScenarioBundle WrapSingleStationVisual(
        HydraulicScenarioId id,
        string code,
        string titlePt,
        string titleEn,
        string descPt,
        string descEn,
        HydraulicSimulationEngine engine,
        ulong seed,
        HydraulicNetworkDefinition net,
        string? tank1Node,
        string? tank2Node,
        string? pumpLink,
        string? v1Link,
        string? v2Link,
        string? cvLink,
        string? pi1Node,
        string? pi2Node)
    {
        ScalabilityScenarioManifest visual = ScalabilityScenarioGenerator.Generate(ScalabilityScenarioId.PilotM1, seed);
        Dictionary<string, EquipmentHydraulicBinding> bindings = new(StringComparer.Ordinal);
        int tankIdx = 0;
        int valveIdx = 0;
        int gaugeIdx = 0;

        foreach (EquipmentEntity eq in visual.Equipments)
        {
            string key = eq.Catalog.AssetKey;
            if (key == "tank_vertical_20m3")
            {
                string? targetNode = tankIdx == 0 ? tank1Node : tank2Node;
                tankIdx++;
                if (targetNode is not null)
                    bindings[eq.Id.Value] = new EquipmentHydraulicBinding(eq.Id.Value, net.NetworkId, targetNode, null, null);
            }
            else if (key == "pump_centrifugal_skid" && pumpLink is not null)
            {
                bindings[eq.Id.Value] = new EquipmentHydraulicBinding(eq.Id.Value, net.NetworkId, null, pumpLink, null);
            }
            else if (key == "valve_gate_dn150")
            {
                string? targetLink = valveIdx == 0 ? v1Link : v2Link;
                valveIdx++;
                if (targetLink is not null)
                    bindings[eq.Id.Value] = new EquipmentHydraulicBinding(eq.Id.Value, net.NetworkId, null, targetLink, null);
            }
            else if (key == "valve_check_dn150" && cvLink is not null)
            {
                bindings[eq.Id.Value] = new EquipmentHydraulicBinding(eq.Id.Value, net.NetworkId, null, cvLink, null);
            }
            else if (key == "instrument_pressure_gauge")
            {
                string? targetNode = gaugeIdx == 0 ? pi1Node : pi2Node;
                gaugeIdx++;
                if (targetNode is not null)
                    bindings[eq.Id.Value] = new EquipmentHydraulicBinding(eq.Id.Value, net.NetworkId, targetNode, null, null);
            }
        }

        return new HydraulicScenarioBundle
        {
            ScenarioId = id,
            Code = code,
            TitlePt = titlePt,
            TitleEn = titleEn,
            DescriptionPt = descPt,
            DescriptionEn = descEn,
            Engine = engine,
            VisualManifest = visual,
            BindingsByEquipmentId = bindings,
            TotalHydraulicNodes = net.Nodes.Count,
            TotalHydraulicLinks = net.Links.Count,
            LargestCoupledComponentNodes = net.Nodes.Count,
            LargestCoupledComponentLinks = net.Links.Count,
            EquipmentCount = visual.Equipments.Count
        };
    }

    private static Dictionary<string, EquipmentHydraulicBinding> BindManifestToMultiNetworks(
        ScalabilityScenarioManifest visual,
        List<HydraulicNetworkRuntime> runtimes)
    {
        Dictionary<string, EquipmentHydraulicBinding> bindings = new(StringComparer.Ordinal);
        var groups = visual.Equipments.GroupBy(e => e.ProcessUnitId).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
        for (int g = 0; g < groups.Count; g++)
        {
            HydraulicNetworkDefinition net = runtimes[g % runtimes.Count].Definition;
            BindBayEquipments(groups[g].ToList(), net, bindings);
        }
        return bindings;
    }

    private static void BindBayEquipments(
        List<EquipmentEntity> bayEqs,
        HydraulicNetworkDefinition net,
        Dictionary<string, EquipmentHydraulicBinding> bindings)
    {
        var tanks = net.Nodes.Where(n => n.Kind == HydraulicNodeKind.Tank || n.Kind == HydraulicNodeKind.Reservoir).ToList();
        var pumps = net.Links.Where(l => l.Kind == HydraulicLinkKind.Pump).ToList();
        var valves = net.Links.Where(l => l.Kind == HydraulicLinkKind.Valve && l.Valve!.Kind != ValveKind.Check).ToList();
        var checks = net.Links.Where(l => l.Kind == HydraulicLinkKind.Valve && l.Valve!.Kind == ValveKind.Check).ToList();
        var junctions = net.Nodes.Where(n => n.Kind == HydraulicNodeKind.Junction || n.Kind == HydraulicNodeKind.Consumer).ToList();

        int ti = 0, pi = 0, vi = 0, ci = 0, gi = 0;
        foreach (EquipmentEntity eq in bayEqs)
        {
            switch (eq.Catalog.AssetKey)
            {
                case "tank_vertical_20m3" when tanks.Count > 0:
                    bindings[eq.Id.Value] = new EquipmentHydraulicBinding(eq.Id.Value, net.NetworkId, tanks[ti++ % tanks.Count].NodeId, null, null);
                    break;
                case "pump_centrifugal_skid" when pumps.Count > 0:
                    bindings[eq.Id.Value] = new EquipmentHydraulicBinding(eq.Id.Value, net.NetworkId, null, pumps[pi++ % pumps.Count].LinkId, null);
                    break;
                case "valve_gate_dn150" when valves.Count > 0:
                    bindings[eq.Id.Value] = new EquipmentHydraulicBinding(eq.Id.Value, net.NetworkId, null, valves[vi++ % valves.Count].LinkId, null);
                    break;
                case "valve_check_dn150" when checks.Count > 0:
                    bindings[eq.Id.Value] = new EquipmentHydraulicBinding(eq.Id.Value, net.NetworkId, null, checks[ci++ % checks.Count].LinkId, null);
                    break;
                case "instrument_pressure_gauge" when junctions.Count > 0:
                    bindings[eq.Id.Value] = new EquipmentHydraulicBinding(eq.Id.Value, net.NetworkId, junctions[gi++ % junctions.Count].NodeId, null, null);
                    break;
            }
        }
    }

    private static HydraulicScenarioBundle SummarizeMultiNetworkBundle(
        HydraulicScenarioId id,
        string code,
        string titlePt,
        string titleEn,
        string descPt,
        string descEn,
        HydraulicSimulationEngine engine,
        ScalabilityScenarioManifest visual,
        Dictionary<string, EquipmentHydraulicBinding> bindings)
    {
        int totalN = 0, totalL = 0, maxN = 0, maxL = 0;
        foreach (HydraulicNetworkRuntime rt in engine.Networks)
        {
            totalN += rt.Definition.Nodes.Count;
            totalL += rt.Definition.Links.Count;
            if (rt.Definition.Nodes.Count > maxN) maxN = rt.Definition.Nodes.Count;
            if (rt.Definition.Links.Count > maxL) maxL = rt.Definition.Links.Count;
        }

        return new HydraulicScenarioBundle
        {
            ScenarioId = id,
            Code = code,
            TitlePt = titlePt,
            TitleEn = titleEn,
            DescriptionPt = descPt,
            DescriptionEn = descEn,
            Engine = engine,
            VisualManifest = visual,
            BindingsByEquipmentId = bindings,
            TotalHydraulicNodes = totalN,
            TotalHydraulicLinks = totalL,
            LargestCoupledComponentNodes = maxN,
            LargestCoupledComponentLinks = maxL,
            EquipmentCount = visual.Equipments.Count
        };
    }
}
