using System;
using System.Collections.Generic;
using Godot;

namespace IndustrialEmpire.Game;

public sealed record EquipmentInfo(
    string StableId,
    string NameKey,
    string SpecKey,
    string Family,
    string Dimensions,
    string StatusKey,
    string CoreAssetId,
    Vector3 FocusPoint,
    float FocusDistance);

/// <summary>
/// Assembles the physically connected EST-VM-01 Water Transfer Station from modular Blender GLBs
/// for Proposal A (Technical Realism) and Proposal B (Stylized Diorama), sharing exact engineering layout.
/// </summary>
public sealed class PilotStationBuilder
{
    private readonly PilotMaterialLibrary _materials;
    private readonly Dictionary<string, PackedScene> _glbCache = new();

    public List<EquipmentInfo> EquipmentCatalog { get; } = new();
    public Dictionary<string, Node3D> EquipmentRoots { get; } = new();
    public List<Node3D> PumpRotors { get; } = new();
    public List<Node3D> ValveHandwheels { get; } = new();
    public List<Node3D> GaugeNeedles { get; } = new();
    public Node3D? ScaleFigureNode { get; private set; }
    public Node3D? SelectionRing { get; private set; }

    public int TotalMeshInstances { get; private set; }
    public int TotalTrianglesEstimate { get; private set; }

    public PilotStationBuilder(PilotMaterialLibrary materials)
    {
        _materials = materials;
    }

    public Node3D BuildStation(VisualProposal proposal)
    {
        EquipmentCatalog.Clear();
        EquipmentRoots.Clear();
        PumpRotors.Clear();
        ValveHandwheels.Clear();
        GaugeNeedles.Clear();
        ScaleFigureNode = null;
        TotalMeshInstances = 0;
        TotalTrianglesEstimate = 0;

        string profile = proposal == VisualProposal.TechnicalRealism ? "technical" : "diorama";
        Node3D stationRoot = new() { Name = $"StationRoot_{profile}" };

        // 1. Industrial Yard Environment (asphalt pad, perimeter border curb, surrounding ground)
        BuildYardGround(stationRoot, proposal);

        // 2. Concrete Secondary Containment Bund Pad (12 x 8 m, top at Y = 0.0)
        Node3D bund = SpawnAsset(stationRoot, profile, "containment_bund_pad", "BundPad", Vector3.Zero, Vector3.Zero, Vector3.One, proposal);
        RegisterSelectable(bund, new EquipmentInfo(
            "est_vm01.civil.bund_01", "eq.bund.name", "eq.bund.spec", "Civil / Containment",
            "12.0 × 8.0 × 0.26 m", "status.passive", "—", new Vector3(0.0f, 0.2f, 0.0f), 11.5f));

        // 3. Storage Tank TK-01 (Supply) at (-3.80, 0.0, -0.60) -> Bottom nozzle (+1.55, 0.65) = (-2.25, 0.65, -0.60)
        Node3D tk01 = SpawnAsset(stationRoot, profile, "tank_vertical_20m3", "Tank_TK01", new Vector3(-3.80f, 0.0f, -0.60f), Vector3.Zero, Vector3.One, proposal);
        RegisterSelectable(tk01, new EquipmentInfo(
            "est_vm01.tank.tk01", "eq.tk01.name", "eq.tk01.spec", "Storage Tank",
            "Ø 2.60 × 4.20 m (20 m³)", "status.running", "m0.asset.pump_probe_01", new Vector3(-3.80f, 1.9f, -0.60f), 7.2f));

        // 4. Storage Tank TK-02 (Receiving) at (+3.80, 0.0, -0.60) -> Top inlet (-1.55, 3.15) = (+2.25, 3.15, -0.60)
        Node3D tk02 = SpawnAsset(stationRoot, profile, "tank_vertical_20m3", "Tank_TK02", new Vector3(3.80f, 0.0f, -0.60f), Vector3.Zero, Vector3.One, proposal);
        RegisterSelectable(tk02, new EquipmentInfo(
            "est_vm01.tank.tk02", "eq.tk02.name", "eq.tk02.spec", "Storage Tank",
            "Ø 2.60 × 4.20 m (20 m³)", "status.running", "m0.asset.pump_probe_01", new Vector3(3.80f, 1.9f, -0.60f), 7.2f));

        // 5. Suction Line: TK-01 (-2.25) -> Gate Valve V-01 (-2.07) -> Pipe Spool 1m (-1.39) -> Pump P-01 Suction (-0.89)
        Node3D v01 = SpawnAsset(stationRoot, profile, "valve_gate_dn150", "Valve_V01", new Vector3(-2.07f, 0.65f, -0.60f), Vector3.Zero, Vector3.One, proposal);
        RegisterSelectable(v01, new EquipmentInfo(
            "est_vm01.valve.v01", "eq.v01.name", "eq.v01.spec", "Isolation Valve",
            "DN150 • L = 0.36 m", "status.running", "m0.asset.valve_probe_01", new Vector3(-2.07f, 0.85f, -0.60f), 3.4f));
        CollectNamedChild(v01, "ValveHandwheel", ValveHandwheels);

        SpawnAsset(stationRoot, profile, "pipe_spool_1m", "Pipe_Suction_1m", new Vector3(-1.39f, 0.65f, -0.60f), Vector3.Zero, Vector3.One, proposal);
        SpawnAsset(stationRoot, profile, "pipe_support_saddle", "Support_Suction", new Vector3(-1.39f, 0.0f, -0.60f), Vector3.Zero, Vector3.One, proposal);

        Node3D pi01 = SpawnAsset(stationRoot, profile, "instrument_pressure_gauge", "Gauge_PI01", new Vector3(-1.18f, 0.73f, -0.60f), Vector3.Zero, Vector3.One, proposal, "mat_gauge_dial");
        RegisterSelectable(pi01, new EquipmentInfo(
            "est_vm01.inst.pi01", "eq.pi01.name", "eq.pi01.spec", "Instrumentation",
            "Ø 0.16 m • 0–10 bar", "status.running", "m0.asset.pump_probe_01", new Vector3(-1.18f, 0.96f, -0.60f), 2.4f));
        CollectNamedChild(pi01, "GaugeNeedle", GaugeNeedles);

        // 6. Centrifugal Pump + TEFC Electric Motor Skid P-01 at (-0.04, 0.0, -0.60)
        //    Suction aligns at -0.04 - 0.85 = -0.89; Discharge aligns at (-0.46, 1.08, -0.60)
        Node3D p01 = SpawnAsset(stationRoot, profile, "pump_centrifugal_skid", "Pump_P01", new Vector3(-0.04f, 0.0f, -0.60f), Vector3.Zero, Vector3.One, proposal);
        RegisterSelectable(p01, new EquipmentInfo(
            "est_vm01.pump.p01", "eq.p01.name", "eq.p01.spec", "Rotating Equipment",
            "2.06 × 0.86 × 1.08 m", "status.running", "m0.asset.pump_probe_01", new Vector3(-0.04f, 0.72f, -0.60f), 4.2f));
        CollectNamedChild(p01, "PumpShaftRotor", PumpRotors);

        // 7. Discharge Vertical Riser & Overhead Header to TK-02 Top Inlet (+2.25, 3.15, -0.60)
        Node3D cv01 = SpawnAsset(stationRoot, profile, "valve_check_dn150", "CheckValve_CV01", new Vector3(-0.46f, 1.26f, -0.60f), new Vector3(0.0f, 0.0f, 90.0f), Vector3.One, proposal);
        RegisterSelectable(cv01, new EquipmentInfo(
            "est_vm01.valve.cv01", "eq.cv01.name", "eq.cv01.spec", "Check Valve",
            "DN150 • L = 0.36 m", "status.running", "m0.asset.pump_probe_01", new Vector3(-0.46f, 1.32f, -0.60f), 3.2f));

        // Vertical riser pipe spool spanning Y = 1.44..2.80 (1.36 m)
        SpawnAsset(stationRoot, profile, "pipe_spool_1m", "Pipe_Riser_Vert", new Vector3(-0.46f, 2.12f, -0.60f), new Vector3(0.0f, 0.0f, 90.0f), new Vector3(1.36f, 1.0f, 1.0f), proposal);

        // Discharge Pressure Gauge PI-02 mounted off vertical riser facing +Z
        Node3D pi02 = SpawnAsset(stationRoot, profile, "instrument_pressure_gauge", "Gauge_PI02", new Vector3(-0.46f, 1.88f, -0.49f), Vector3.Zero, Vector3.One, proposal, "mat_gauge_dial");
        RegisterSelectable(pi02, new EquipmentInfo(
            "est_vm01.inst.pi02", "eq.pi02.name", "eq.pi02.spec", "Instrumentation",
            "Ø 0.16 m • 0–10 bar", "status.running", "m0.asset.pump_probe_01", new Vector3(-0.46f, 2.12f, -0.49f), 2.4f));
        CollectNamedChild(pi02, "GaugeNeedle", GaugeNeedles);

        // 90-degree Elbow turning +Y vertical riser at (-0.46, 2.80) into +X horizontal header at (-0.11, 3.15):
        // Local elbow goes (0,0,0) pointing +X to (0.35, 0.35, 0) pointing +Y.
        // Rotating -90 deg around Z sends +X -> -Y and +Y -> +X; placing at (-0.11, 3.15) with rotZ=180 or rotZ=90?
        // Verify exact transform: rotZ = -90 deg: (x', y') = (y, -x).
        // Local (0,0) -> (0,0) tangent (0,-1)=-Y; Local (0.35, 0.35) -> (0.35, -0.35) tangent (1,0)=+X!
        // Wait: we want local (0,0) at (-0.11, 3.15) going +X? No, simpler:
        // Rotate 180 deg around Z: (x', y') = (-x, -y). Local (0,0) -> (0,0) tangent -X; Local (0.35, 0.35) -> (-0.35, -0.35) tangent -Y!
        // Placed at (-0.11, 3.15, -0.60):
        //   Port A (0,0) -> (-0.11, 3.15, -0.60) facing +/-X (connects to V-02 at -0.11!)
        //   Port B (-0.35, -0.35) -> (-0.46, 2.80, -0.60) facing +/-Y (connects to Vertical Riser top at 2.80!)
        // EXACT MILLIMETER MATCH!
        SpawnAsset(stationRoot, profile, "pipe_elbow_90_dn150", "Pipe_Elbow_Top", new Vector3(-0.11f, 3.15f, -0.60f), new Vector3(0.0f, 0.0f, 180.0f), Vector3.One, proposal);

        // Overhead Discharge Gate Valve V-02 at (+0.07, 3.15, -0.60) (spans -0.11..+0.25)
        Node3D v02 = SpawnAsset(stationRoot, profile, "valve_gate_dn150", "Valve_V02", new Vector3(0.07f, 3.15f, -0.60f), Vector3.Zero, Vector3.One, proposal);
        RegisterSelectable(v02, new EquipmentInfo(
            "est_vm01.valve.v02", "eq.v02.name", "eq.v02.spec", "Discharge Valve",
            "DN150 • L = 0.36 m • Elevated", "status.running", "m0.asset.valve_probe_01", new Vector3(0.07f, 3.35f, -0.60f), 3.6f));
        CollectNamedChild(v02, "ValveHandwheel", ValveHandwheels);

        // Overhead 2.0m Pipe Spool spanning +0.25..+2.25 -> mates directly with TK-02 Top Inlet (+2.25, 3.15, -0.60)!
        SpawnAsset(stationRoot, profile, "pipe_spool_2m", "Pipe_Header_2m", new Vector3(1.25f, 3.15f, -0.60f), Vector3.Zero, Vector3.One, proposal);

        // Tall vertical pipe support stanchion beneath overhead header at X = +1.55
        BuildTallPipeStanchion(stationRoot, new Vector3(1.55f, 0.0f, -0.60f), 3.15f, proposal);

        // TK-02 Export Outlet stub & isolation valve at (+5.35, 0.65, -0.60)
        SpawnAsset(stationRoot, profile, "valve_gate_dn150", "Valve_Export_V03", new Vector3(5.53f, 0.65f, -0.60f), Vector3.Zero, Vector3.One, proposal);
        SpawnAsset(stationRoot, profile, "pipe_support_saddle", "Support_Export", new Vector3(5.53f, 0.0f, -0.60f), Vector3.Zero, Vector3.One, proposal);

        // 8. Galvanized Steel Access Catwalk Platform & Stairs beside Pump / Elevated Valve
        Node3D catwalk = SpawnAsset(stationRoot, profile, "catwalk_platform_module", "Catwalk_Access", new Vector3(-0.35f, 0.0f, -2.35f), Vector3.Zero, Vector3.One, proposal);
        RegisterSelectable(catwalk, new EquipmentInfo(
            "est_vm01.struct.catwalk_01", "eq.catwalk.name", "eq.catwalk.spec", "Access Structure",
            "3.20 × 1.35 × 1.55 m + Stairs", "status.passive", "—", new Vector3(0.20f, 1.4f, -2.35f), 6.2f));

        // 9. Electrical Control Panel MCC-01 at (+3.55, 0.0, +2.35) facing +Z front
        Node3D mcc = SpawnAsset(stationRoot, profile, "electrical_panel_mcc", "Panel_MCC01", new Vector3(3.55f, 0.0f, 2.35f), Vector3.Zero, Vector3.One, proposal);
        RegisterSelectable(mcc, new EquipmentInfo(
            "est_vm01.elec.mcc01", "eq.mcc01.name", "eq.mcc01.spec", "Electrical / MCC",
            "1.20 × 0.55 × 1.85 m • IP65", "status.online", "m0.asset.pump_probe_01", new Vector3(3.55f, 1.15f, 2.35f), 3.8f));

        // Steel cable tray / conduit trench from MCC-01 toward Pump P-01 motor terminal box
        BuildCableTrayRun(stationRoot, proposal);

        // 10. Industrial Identification Signboard EST-VM-01 at front-left of station
        SpawnAsset(stationRoot, profile, "industrial_signage_stand", "Sign_EST_VM_01", new Vector3(-3.85f, 0.0f, 4.55f), new Vector3(0.0f, 14.0f, 0.0f), Vector3.One, proposal, "mat_sign_face");

        // 11. Safety Crash Bollards around MCC-01 & service entrance
        foreach (Vector3 pos in new[]
        {
            new Vector3(2.55f, 0.0f, 3.05f),
            new Vector3(4.55f, 0.0f, 3.05f),
            new Vector3(-1.75f, 0.0f, 4.25f),
            new Vector3(1.75f, 0.0f, 4.25f),
        })
        {
            SpawnAsset(stationRoot, profile, "yard_bollard", "Bollard", pos, Vector3.Zero, Vector3.One, proposal);
        }

        // 12. Industrial Yard Floodlight Masts (back corners)
        SpawnAsset(stationRoot, profile, "yard_light_pole", "LightPole_West", new Vector3(-6.75f, 0.0f, -4.65f), new Vector3(0.0f, 30.0f, 0.0f), Vector3.One, proposal);
        SpawnAsset(stationRoot, profile, "yard_light_pole", "LightPole_East", new Vector3(6.75f, 0.0f, -4.65f), new Vector3(0.0f, -30.0f, 0.0f), Vector3.One, proposal);

        // 13. Discrete Perimeter Industrial Fence (back and sides; front open for clear isometric framing)
        for (int i = -2; i <= 2; i++)
        {
            SpawnAsset(stationRoot, profile, "perimeter_fence_3m", $"Fence_Back_{i + 3}", new Vector3(i * 3.0f, 0.0f, -6.20f), Vector3.Zero, Vector3.One, proposal);
        }
        for (int i = 0; i < 4; i++)
        {
            float fz = -4.70f + i * 3.0f;
            SpawnAsset(stationRoot, profile, "perimeter_fence_3m", $"Fence_West_{i}", new Vector3(-7.60f, 0.0f, fz), new Vector3(0.0f, 90.0f, 0.0f), Vector3.One, proposal);
            SpawnAsset(stationRoot, profile, "perimeter_fence_3m", $"Fence_East_{i}", new Vector3(7.60f, 0.0f, fz), new Vector3(0.0f, 90.0f, 0.0f), Vector3.One, proposal);
        }

        // 14. Toggleable Indicative 1.75 m Human Scale Reference (ART_BIBLE.md)
        ScaleFigureNode = SpawnAsset(stationRoot, profile, "scale_figure_175cm", "HumanScaleRef_175cm", new Vector3(-0.95f, 0.0f, 2.15f), new Vector3(0.0f, 22.0f, 0.0f), Vector3.One, proposal);

        // 15. Subtle ground selection indicator ring (non-neon industrial amber ring)
        SelectionRing = BuildSelectionRing();
        SelectionRing.Visible = false;
        stationRoot.AddChild(SelectionRing);

        CountGeometryStats(stationRoot);
        return stationRoot;
    }

    public Node3D BuildSingleAssetShowcase(string assetName, VisualProposal proposal, string? signOverride = null)
    {
        string profile = proposal == VisualProposal.TechnicalRealism ? "technical" : "diorama";
        Node3D stage = new() { Name = $"Showcase_{assetName}" };

        // Clean calibrated matte studio plinth so asset silhouette and proportions read accurately
        MeshInstance3D floor = new()
        {
            Mesh = new CylinderMesh { TopRadius = 4.2f, BottomRadius = 4.35f, Height = 0.16f, RadialSegments = 48 },
            Position = new Vector3(0.0f, -0.08f, 0.0f),
            MaterialOverride = _materials.GetMaterial(proposal, "mat_concrete")
        };
        stage.AddChild(floor);

        Vector3 offset = assetName == "valve_gate_dn150" ? new Vector3(0.0f, 0.16f, 0.0f) : Vector3.Zero;
        SpawnAsset(stage, profile, assetName, assetName, offset, Vector3.Zero, Vector3.One, proposal, signOverride);
        return stage;
    }

    private void BuildYardGround(Node3D parent, VisualProposal proposal)
    {
        // Asphalt industrial yard apron (19 x 16 m)
        MeshInstance3D apron = new()
        {
            Name = "YardAsphaltApron",
            Mesh = new BoxMesh { Size = new Vector3(19.0f, 0.14f, 15.6f) },
            Position = new Vector3(0.0f, -0.25f, 0.4f),
            MaterialOverride = _materials.GetMaterial(proposal, "mat_yard_asphalt")
        };
        parent.AddChild(apron);

        // Concrete apron curb border
        MeshInstance3D curb = new()
        {
            Name = "YardConcreteBorder",
            Mesh = new BoxMesh { Size = new Vector3(19.5f, 0.10f, 16.1f) },
            Position = new Vector3(0.0f, -0.29f, 0.4f),
            MaterialOverride = _materials.GetMaterial(proposal, "mat_concrete")
        };
        parent.AddChild(curb);

        // Subtle surrounding terrain ground plane
        MeshInstance3D terrain = new()
        {
            Name = "SurroundingTerrain",
            Mesh = new PlaneMesh { Size = new Vector2(180.0f, 180.0f) },
            Position = new Vector3(0.0f, -0.34f, 0.0f),
            MaterialOverride = _materials.GetMaterial(proposal, "mat_yard_terrain")
        };
        parent.AddChild(terrain);
    }

    private void BuildTallPipeStanchion(Node3D parent, Vector3 basePos, float pipeCenterY, VisualProposal proposal)
    {
        Node3D stanchion = new() { Name = "PipeStanchion_Overhead", Position = basePos };
        float colH = pipeCenterY - 0.10f;

        MeshInstance3D foot = new()
        {
            Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.14f, 0.42f) },
            Position = new Vector3(0.0f, 0.07f, 0.0f),
            MaterialOverride = _materials.GetMaterial(proposal, "mat_concrete")
        };
        MeshInstance3D col = new()
        {
            Mesh = new BoxMesh { Size = new Vector3(0.12f, colH, 0.12f) },
            Position = new Vector3(0.0f, colH * 0.5f, 0.0f),
            MaterialOverride = _materials.GetMaterial(proposal, "mat_steel_galvanized")
        };
        MeshInstance3D saddle = new()
        {
            Mesh = new BoxMesh { Size = new Vector3(0.20f, 0.06f, 0.34f) },
            Position = new Vector3(0.0f, pipeCenterY - 0.10f, 0.0f),
            MaterialOverride = _materials.GetMaterial(proposal, "mat_steel_structural")
        };

        stanchion.AddChild(foot);
        stanchion.AddChild(col);
        stanchion.AddChild(saddle);
        parent.AddChild(stanchion);
    }

    private void BuildCableTrayRun(Node3D parent, VisualProposal proposal)
    {
        // Galvanized cable tray connecting MCC-01 (3.55, 2.35) to Pump P-01 motor (0.46, -0.60)
        Node3D tray = new() { Name = "CableTray_MCC_to_P01" };
        StandardMaterial3D galv = _materials.GetMaterial(proposal, "mat_steel_galvanized");
        StandardMaterial3D dark = _materials.GetMaterial(proposal, "mat_steel_structural");

        MeshInstance3D runZ = new()
        {
            Mesh = new BoxMesh { Size = new Vector3(0.18f, 0.06f, 2.95f) },
            Position = new Vector3(3.05f, 0.06f, 0.88f),
            MaterialOverride = galv
        };
        MeshInstance3D runX = new()
        {
            Mesh = new BoxMesh { Size = new Vector3(2.60f, 0.06f, 0.18f) },
            Position = new Vector3(1.80f, 0.06f, -0.58f),
            MaterialOverride = galv
        };
        MeshInstance3D riser = new()
        {
            Mesh = new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.025f, Height = 0.90f, RadialSegments = 10 },
            Position = new Vector3(0.55f, 0.48f, -0.58f),
            MaterialOverride = dark
        };

        tray.AddChild(runZ);
        tray.AddChild(runX);
        tray.AddChild(riser);
        parent.AddChild(tray);
    }

    private Node3D BuildSelectionRing()
    {
        TorusMesh torus = new()
        {
            InnerRadius = 0.92f,
            OuterRadius = 1.00f,
            Rings = 32,
            RingSegments = 12
        };
        StandardMaterial3D mat = new()
        {
            AlbedoColor = new Color("#D4A64A"),
            EmissionEnabled = true,
            Emission = new Color("#B88A36"),
            EmissionEnergyMultiplier = 0.45f,
            Roughness = 0.45f
        };
        return new MeshInstance3D
        {
            Name = "SelectionIndicatorRing",
            Mesh = torus,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }

    private Node3D SpawnAsset(
        Node3D parent,
        string profile,
        string assetName,
        string nodeName,
        Vector3 position,
        Vector3 rotDeg,
        Vector3 scale,
        VisualProposal proposal,
        string? signOverride = null)
    {
        string resPath = $"res://assets/models/pilot_station/{profile}/{assetName}.glb";
        if (!_glbCache.TryGetValue(resPath, out PackedScene? scene))
        {
            scene = ResourceLoader.Load<PackedScene>(resPath);
            if (scene is null)
            {
                GD.PrintErr($"PilotStationBuilder: Failed to load GLB '{resPath}'.");
                Node3D fallback = new() { Name = nodeName, Position = position };
                parent.AddChild(fallback);
                return fallback;
            }
            _glbCache[resPath] = scene;
        }

        Node3D instance = scene.Instantiate<Node3D>();
        instance.Name = nodeName;
        instance.Position = position;
        instance.RotationDegrees = rotDeg;
        instance.Scale = scale;
        _materials.ApplyToSubtree(instance, proposal, signOverride);
        parent.AddChild(instance);
        return instance;
    }

    private void RegisterSelectable(Node3D root, EquipmentInfo info)
    {
        EquipmentCatalog.Add(info);
        EquipmentRoots[info.StableId] = root;

        Aabb bounds = ComputeLocalAabb(root);
        if (bounds.Size.LengthSquared() < 0.001f)
        {
            bounds = new Aabb(new Vector3(-0.4f, 0.0f, -0.4f), new Vector3(0.8f, 0.8f, 0.8f));
        }

        StaticBody3D body = new() { Name = $"Hitbox_{info.StableId}" };
        body.SetMeta("equipment_id", info.StableId);

        CollisionShape3D shape = new()
        {
            Shape = new BoxShape3D { Size = bounds.Size * 1.04f },
            Position = bounds.GetCenter()
        };
        body.AddChild(shape);
        root.AddChild(body);
    }

    private static Aabb ComputeLocalAabb(Node3D root)
    {
        bool initialized = false;
        Aabb total = new();

        void Visit(Node n, Transform3D xform)
        {
            if (n is MeshInstance3D mi && mi.Mesh is not null)
            {
                Aabb local = mi.Mesh.GetAabb();
                Vector3[] corners =
                {
                    local.Position,
                    local.Position + new Vector3(local.Size.X, 0, 0),
                    local.Position + new Vector3(0, local.Size.Y, 0),
                    local.Position + new Vector3(0, 0, local.Size.Z),
                    local.Position + new Vector3(local.Size.X, local.Size.Y, 0),
                    local.Position + new Vector3(local.Size.X, 0, local.Size.Z),
                    local.Position + new Vector3(0, local.Size.Y, local.Size.Z),
                    local.End
                };
                foreach (Vector3 c in corners)
                {
                    Vector3 p = xform * c;
                    if (!initialized)
                    {
                        total = new Aabb(p, Vector3.Zero);
                        initialized = true;
                    }
                    else
                    {
                        total = total.Expand(p);
                    }
                }
            }

            foreach (Node child in n.GetChildren())
            {
                Transform3D childXform = child is Node3D n3 ? xform * n3.Transform : xform;
                Visit(child, childXform);
            }
        }

        Visit(root, Transform3D.Identity);
        return total;
    }

    private static void CollectNamedChild(Node root, string targetName, List<Node3D> list)
    {
        if (root is Node3D n3 && n3.Name.ToString().Contains(targetName, StringComparison.OrdinalIgnoreCase))
        {
            list.Add(n3);
        }

        foreach (Node child in root.GetChildren())
        {
            CollectNamedChild(child, targetName, list);
        }
    }

    private void CountGeometryStats(Node root)
    {
        if (root is MeshInstance3D mi && mi.Mesh is not null)
        {
            TotalMeshInstances++;
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
            {
                Godot.Collections.Array arrays = mi.Mesh.SurfaceGetArrays(i);
                if (arrays.Count > (int)Mesh.ArrayType.Index && arrays[(int)Mesh.ArrayType.Index].VariantType != Variant.Type.Nil)
                {
                    int[] indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                    TotalTrianglesEstimate += indices.Length / 3;
                }
                else if (arrays.Count > (int)Mesh.ArrayType.Vertex)
                {
                    Vector3[] verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    TotalTrianglesEstimate += verts.Length / 3;
                }
            }
        }

        foreach (Node child in root.GetChildren())
        {
            CountGeometryStats(child);
        }
    }
}
