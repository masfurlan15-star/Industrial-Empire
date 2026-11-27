using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using IndustrialEmpire.Application;
using IndustrialEmpire.Application.Hydraulics;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Game;

public enum HydraulicVisualOverlayMode
{
    None = 0,
    Flow = 1,
    Pressure = 2,
    Level = 3,
    Energy = 4
}

public enum ScalabilityRenderMode
{
    AirHybridInstanced = 0, // Primary M1.1 AIR: Unified PBR + Hybrid LOD 0..3 + Sector MultiMesh + Frustum Culling
    AirLodNodes = 1,        // Hybrid AIR LOD 0..3 with individual Node3Ds (no MultiMesh — isolates pure LOD gain)
    TechnicalIsolated = 2,  // M1 Proposal A isolated (all LOD0 technical Node3Ds)
    DioramaIsolated = 3     // M1 Proposal B isolated (all LOD1 diorama Node3Ds)
}

public sealed record HybridRenderStats(
    int EquipmentCount,
    int InfrastructurePropCount,
    int Lod0Count,
    int Lod1Count,
    int Lod2Count,
    int Lod3Count,
    int ActiveLod0Nodes,
    int ActiveMultiMeshBatches,
    int LodTransitionsLastPass,
    double LodEvalMs,
    double StateDriverMs,
    double VisualSyncMs);

/// <summary>
/// Scalable Godot presentation layer strictly decoupled from pure .NET EquipmentEntity instances.
/// Implements Adaptive Industrial Realism (AIR):
/// - LOD 0: detailed technical/ Node3D instances for near inspection & selected equipment (with live animations)
/// - LOD 1..3 + Infrastructure Props: sector-batched MultiMeshInstance3D with operational state color tinting
/// - Hysteresis + selection LOD boost + optional LOD diagnostic overlay + analytical raycast selection
/// </summary>
public sealed class HybridWorldRenderer
{
    private const int MaxSimultaneousLod0Nodes = 40;

    private readonly PilotMaterialLibrary _materials;
    private readonly Dictionary<string, PackedScene> _sceneCache = new();
    private readonly Dictionary<(string AssetKey, EquipmentVisualLod Lod, VisualProposal Palette, bool LodDebug), ArrayMesh?> _bakedMeshCache = new();

    private Node3D? _worldContainer;
    private Node3D? _lod0Container;
    private Node3D? _multiMeshContainer;
    private Node3D? _propsContainer;
    private Node3D? _pipesContainer;
    private Node3D? _gridContainer;
    private Node3D? _portMarkersContainer;
    private Node3D? _ghostContainer;
    private string? _ghostCatalogId;
    private Node3D? _selectionRing;
    private Node3D? _scaleFigureNode;
    private readonly Dictionary<string, List<MeshInstance3D>> _pipeSegmentMeshesByConnId = new(StringComparer.Ordinal);

    private ScalabilityScenarioManifest? _manifest;
    private ScalabilityRenderMode _renderMode = ScalabilityRenderMode.AirHybridInstanced;
    private VisualProposal _activePalette = VisualProposal.AdaptiveHybrid;
    private bool _lodDebugOverlay;
    private double _qualityLodBias = 1.0;

    private EquipmentVisualLod[] _currentLods = Array.Empty<EquipmentVisualLod>();
    private readonly Dictionary<int, Node3D> _activeNodes = new();
    private readonly Dictionary<int, List<Node3D>> _nodeRotors = new();
    private readonly Dictionary<int, List<Node3D>> _nodeNeedles = new();
    private readonly Dictionary<int, List<Node3D>> _nodeHandwheels = new();
    private readonly Dictionary<int, MeshInstance3D> _tankLevelColumns = new();
    private readonly Dictionary<int, MeshInstance3D> _flowMarkers = new();
    private readonly Dictionary<int, double> _livePumpSpeedFactor = new();
    private readonly Dictionary<int, double> _liveGaugeBar = new();
    private readonly Dictionary<int, double> _liveValveOpening = new();
    private readonly Dictionary<int, double> _liveTankFill = new();
    private readonly Dictionary<int, double> _liveFlowM3s = new();
    private HydraulicVisualOverlayMode _dataOverlayMode = HydraulicVisualOverlayMode.None;
    private bool _physicsVisualMode;
    private readonly Dictionary<(string SectorId, string AssetKey, EquipmentVisualLod Lod), MultiMeshSlot> _multiMeshes = new();
    private readonly Dictionary<int, (MultiMeshSlot Slot, int InstanceIndex)> _equipmentMultiMeshLookup = new();

    private readonly LodEvaluationConfig _lodConfig = new();
    private int _selectedIndex = -1;
    private double _lastLodEvalMs;
    private int _lastTransitions;
    private float _animTime;

    // Pre-allocated frame-stability caches (eliminates per-tick GC spikes & 44ms LOD multi-sector hitches)
    private readonly Dictionary<(string Net, string Node), HydraulicNodeResult> _syncNodeMap = new();
    private readonly Dictionary<(string Net, string Node), HydraulicTankResult> _syncTankMap = new();
    private readonly Dictionary<(string Net, string Link), HydraulicLinkResult> _syncLinkMap = new();
    private ProjectCompilationResult? _cachedCompiledRef;
    private ScalabilityScenarioManifest? _cachedManifestRef;
    private HydraulicScenarioBundle? _cachedProjectAdapter;
    private readonly Queue<string> _pendingDirtySectors = new();
    private readonly HashSet<string> _pendingDirtySectorSet = new(StringComparer.Ordinal);
    private const int MaxDirtySectorsRebuiltPerLodPass = 2;

    private sealed class MultiMeshSlot
    {
        public required MultiMeshInstance3D Node { get; init; }
        public required List<int> EquipmentIndices { get; init; }
    }

    public HybridWorldRenderer(PilotMaterialLibrary materials)
    {
        _materials = materials;
    }

    public ScalabilityScenarioManifest? CurrentManifest => _manifest;
    public ScalabilityRenderMode RenderMode => _renderMode;
    public VisualProposal ActivePalette => _activePalette;
    public bool LodDebugOverlay => _lodDebugOverlay;
    public int SelectedIndex => _selectedIndex;
    public EquipmentEntity? SelectedEquipment =>
        _manifest is not null && _selectedIndex >= 0 && _selectedIndex < _manifest.Equipments.Count
            ? _manifest.Equipments[_selectedIndex]
            : null;

    public void SetScaleFigureVisible(bool visible)
    {
        if (_scaleFigureNode is not null)
        {
            _scaleFigureNode.Visible = visible;
        }
    }

    public void SetQualityLodBias(GraphicsQualityPreset preset)
    {
        _qualityLodBias = preset switch
        {
            GraphicsQualityPreset.Low => 0.72,
            GraphicsQualityPreset.High => 1.35,
            _ => 1.00
        };
    }

    public Node3D BuildWorld(
        ScalabilityScenarioManifest manifest,
        ScalabilityRenderMode mode,
        bool lodDebugOverlay,
        Camera3D? initialCamera)
    {
        _manifest = manifest;
        _renderMode = mode;
        _lodDebugOverlay = lodDebugOverlay;
        _activePalette = mode switch
        {
            ScalabilityRenderMode.TechnicalIsolated => VisualProposal.TechnicalRealism,
            ScalabilityRenderMode.DioramaIsolated => VisualProposal.StylizedDiorama,
            _ => VisualProposal.AdaptiveHybrid
        };

        _activeNodes.Clear();
        _nodeRotors.Clear();
        _nodeNeedles.Clear();
        _nodeHandwheels.Clear();
        _tankLevelColumns.Clear();
        _flowMarkers.Clear();
        _livePumpSpeedFactor.Clear();
        _liveGaugeBar.Clear();
        _liveValveOpening.Clear();
        _liveTankFill.Clear();
        _liveFlowM3s.Clear();
        _multiMeshes.Clear();
        _equipmentMultiMeshLookup.Clear();
        _pendingDirtySectors.Clear();
        _pendingDirtySectorSet.Clear();
        _cachedCompiledRef = null;
        _cachedManifestRef = null;
        _cachedProjectAdapter = null;
        _selectedIndex = -1;

        _worldContainer = new Node3D { Name = $"HybridWorld_{manifest.ScenarioId}_{mode}" };
        _lod0Container = new Node3D { Name = "EquipmentLodNodes" };
        _multiMeshContainer = new Node3D { Name = "EquipmentMultiMeshes" };
        _propsContainer = new Node3D { Name = "InfrastructureProps" };

        BuildIndustrialGroundAndRoads(_worldContainer, manifest);
        _worldContainer.AddChild(_propsContainer);
        _worldContainer.AddChild(_multiMeshContainer);
        _worldContainer.AddChild(_lod0Container);

        BuildInfrastructureProps(manifest);

        // Toggleable indicative human scale reference in Sector 01 (ART_BIBLE.md)
        if (manifest.Sectors.Count > 0)
        {
            Vec3D c = manifest.Sectors[0].Center;
            _scaleFigureNode = InstantiateGlb("scale_figure_175cm", EquipmentVisualLod.Lod0Technical, _activePalette, false, null);
            if (_scaleFigureNode is not null)
            {
                _scaleFigureNode.Name = "HumanScaleRef_175cm";
                _scaleFigureNode.Position = new Vector3((float)c.X - 0.95f, 0.0f, (float)c.Z + 2.15f);
                _scaleFigureNode.RotationDegrees = new Vector3(0.0f, 22.0f, 0.0f);
                _worldContainer.AddChild(_scaleFigureNode);
            }
        }

        _selectionRing = BuildSelectionRing();
        _selectionRing.Visible = false;
        _worldContainer.AddChild(_selectionRing);

        // Initialize LOD assignment
        int eqCount = manifest.Equipments.Count;
        _currentLods = new EquipmentVisualLod[eqCount];
        EquipmentVisualLod defaultLod = mode switch
        {
            ScalabilityRenderMode.TechnicalIsolated => EquipmentVisualLod.Lod0Technical,
            ScalabilityRenderMode.DioramaIsolated => EquipmentVisualLod.Lod1Diorama,
            _ => eqCount <= 25 ? EquipmentVisualLod.Lod0Technical : EquipmentVisualLod.Lod2Simplified
        };
        Array.Fill(_currentLods, defaultLod);

        if (mode == ScalabilityRenderMode.TechnicalIsolated || mode == ScalabilityRenderMode.DioramaIsolated)
        {
            for (int i = 0; i < eqCount; i++)
            {
                MountEquipmentNode(i, defaultLod);
            }
        }
        else if (initialCamera is not null)
        {
            EvaluateAndApplyLods(initialCamera, forceFullRebuild: true);
        }
        else
        {
            RebuildMultiMeshBatchesForAllSectors();
        }

        return _worldContainer;
    }

    /// <summary>
    /// Builds the 3D AIR world directly from an editable M3 IndustrialProject (single source of truth).
    /// Reuses approved AIR LOD 0..3, MultiMesh batching, shared PBR materials, and adds orthogonal 3D routed pipes,
    /// engineering snap grid, port markers, and placement ghost support.
    /// </summary>
    public Node3D BuildProjectWorld(
        IndustrialProject project,
        IndustrialCatalog catalog,
        Camera3D? initialCamera,
        bool showGrid = true,
        double buildElevationM = 0.0,
        bool showPortMarkers = false,
        string? connectSourceEqId = null,
        string? connectSourcePortId = null)
    {
        ScalabilityScenarioManifest manifest = BuildManifestFromProject(project, catalog);
        Node3D root = BuildWorld(manifest, ScalabilityRenderMode.AirHybridInstanced, lodDebugOverlay: false, initialCamera);

        _pipesContainer = new Node3D { Name = "M3RoutedPipes" };
        _gridContainer = new Node3D { Name = "M3EngineeringGrid" };
        _portMarkersContainer = new Node3D { Name = "M3PortMarkers" };
        _ghostContainer = new Node3D { Name = "M3PlacementGhost", Visible = false };
        _ghostCatalogId = null;

        root.AddChild(_gridContainer);
        root.AddChild(_pipesContainer);
        root.AddChild(_portMarkersContainer);
        root.AddChild(_ghostContainer);

        RebuildEngineeringGrid(project.SiteWidthMeters, project.SiteDepthMeters, showGrid, buildElevationM);
        RebuildProjectPipes(project, catalog);
        RebuildPortMarkers(project, catalog, showPortMarkers, connectSourceEqId, connectSourcePortId);

        return root;
    }

    public static ScalabilityScenarioManifest BuildManifestFromProject(IndustrialProject project, IndustrialCatalog catalog)
    {
        List<SectorDefinition> sectors = project.Facilities.Count > 0
            ? project.Facilities.Select(f => new SectorDefinition(
                f.FacilityId, f.Name, f.Name, f.Origin, f.WidthMeters, f.DepthMeters,
                Math.Max(18.0, Math.Max(f.WidthMeters, f.DepthMeters) * 0.72))).ToList()
            : [new SectorDefinition("FAC-01", "Unidade 01", "Unit 01", Vec3D.Zero, 48.0, 36.0, 26.0)];

        List<EquipmentEntity> entities = new(project.Equipments.Count);
        foreach (ProjectEquipment pe in project.Equipments)
        {
            if (!catalog.TryGetItem(pe.CatalogId, out CatalogItemDefinition cat)) continue;
            EquipmentEntity ent = new(pe.Id, cat.ToEquipmentCatalogDefinition(), pe.FacilityId, pe.FacilityId, pe.DisplayName, pe.Transform);
            entities.Add(ent);
        }

        ScalabilityScenarioId scaleBucket = project.Equipments.Count switch
        {
            <= 25 => ScalabilityScenarioId.S1,
            <= 100 => ScalabilityScenarioId.S2,
            <= 500 => ScalabilityScenarioId.S3,
            <= 1000 => ScalabilityScenarioId.S4,
            _ => ScalabilityScenarioId.S5
        };

        return new ScalabilityScenarioManifest(
            scaleBucket,
            20261127UL,
            project.Name,
            sectors,
            entities,
            Array.Empty<InfrastructurePropPlacement>(),
            Array.Empty<EquipmentConnection>(),
            project.SiteWidthMeters,
            project.SiteDepthMeters,
            project.ComputeCanonicalDigest());
    }

    public void RebuildEngineeringGrid(double siteWidthM, double siteDepthM, bool visible, double buildElevationM)
    {
        if (_gridContainer is null) return;
        foreach (Node ch in _gridContainer.GetChildren()) ch.QueueFree();
        _gridContainer.Visible = visible;
        if (!visible) return;

        float halfW = Math.Clamp((float)(siteWidthM * 0.5), 14.0f, 80.0f);
        float halfD = Math.Clamp((float)(siteDepthM * 0.5), 12.0f, 64.0f);
        float y = (float)buildElevationM - 0.165f;
        if (buildElevationM > 0.05) y = (float)buildElevationM + 0.02f;

        ImmediateMesh minorMesh = new();
        ImmediateMesh majorMesh = new();
        minorMesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        majorMesh.SurfaceBegin(Mesh.PrimitiveType.Lines);

        int step = (halfW > 45.0f) ? 2 : 1;
        for (int x = -(int)halfW; x <= (int)halfW; x += step)
        {
            ImmediateMesh target = (x % 5 == 0) ? majorMesh : minorMesh;
            target.SurfaceAddVertex(new Vector3(x, y, -halfD));
            target.SurfaceAddVertex(new Vector3(x, y, halfD));
        }
        for (int z = -(int)halfD; z <= (int)halfD; z += step)
        {
            ImmediateMesh target = (z % 5 == 0) ? majorMesh : minorMesh;
            target.SurfaceAddVertex(new Vector3(-halfW, y, z));
            target.SurfaceAddVertex(new Vector3(halfW, y, z));
        }
        minorMesh.SurfaceEnd();
        majorMesh.SurfaceEnd();

        StandardMaterial3D minorMat = new()
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.55f, 0.65f, 0.72f, 0.18f)
        };
        StandardMaterial3D majorMat = new()
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.74f, 0.80f, 0.84f, 0.34f)
        };

        _gridContainer.AddChild(new MeshInstance3D { Name = "GridMinor", Mesh = minorMesh, MaterialOverride = minorMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _gridContainer.AddChild(new MeshInstance3D { Name = "GridMajor", Mesh = majorMesh, MaterialOverride = majorMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    public void RebuildProjectPipes(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (_pipesContainer is null) return;
        foreach (Node ch in _pipesContainer.GetChildren()) ch.QueueFree();
        _pipeSegmentMeshesByConnId.Clear();

        StandardMaterial3D steelPipeMat = _materials.GetMaterial(_activePalette, "mat_pipe_steel");
        StandardMaterial3D stainlessPipeMat = new()
        {
            AlbedoColor = new Color("#B9C4CC"),
            Metallic = 0.78f,
            Roughness = 0.28f
        };
        StandardMaterial3D powerCableMat = new()
        {
            AlbedoColor = new Color("#A6873C"),
            Metallic = 0.25f,
            Roughness = 0.52f
        };
        StandardMaterial3D signalCableMat = new()
        {
            AlbedoColor = new Color("#4A8C84"),
            Metallic = 0.20f,
            Roughness = 0.55f
        };

        // For large M3 complexes (> 80 connections), batch straight pipe segments into MultiMesh for minimal draw calls!
        if (project.Connections.Count > 80)
        {
            List<Transform3D> waterSegs = [];
            foreach (ProjectConnection conn in project.Connections)
            {
                if (conn.RouteWaypoints.Count < 2) continue;
                float radius = conn.NetworkType == PortNetworkType.Water
                    ? Math.Clamp((float)(conn.InnerDiameterM * 0.56), 0.045f, 0.13f)
                    : 0.028f;
                for (int i = 0; i < conn.RouteWaypoints.Count - 1; i++)
                {
                    if (TryBuildSegmentTransform(conn.RouteWaypoints[i], conn.RouteWaypoints[i + 1], radius, out Transform3D xf))
                    {
                        waterSegs.Add(xf);
                    }
                }
            }

            if (waterSegs.Count > 0)
            {
                CylinderMesh unitCyl = new() { TopRadius = 1.0f, BottomRadius = 1.0f, Height = 1.0f, RadialSegments = 8, Rings = 1 };
                unitCyl.Material = steelPipeMat;
                MultiMesh mm = new() { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = unitCyl, InstanceCount = waterSegs.Count };
                for (int i = 0; i < waterSegs.Count; i++) mm.SetInstanceTransform(i, waterSegs[i]);
                _pipesContainer.AddChild(new MultiMeshInstance3D { Name = "BatchedPipesMM", Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            }
            return;
        }

        // Standard interactive project: crisp per-connection PBR cylinders + 90° elbow fittings + flanged collars
        CylinderMesh baseCyl = new() { TopRadius = 1.0f, BottomRadius = 1.0f, Height = 1.0f, RadialSegments = 12, Rings = 1 };
        SphereMesh elbowJoint = new() { Radius = 1.0f, Height = 2.0f, RadialSegments = 10, Rings = 6 };

        foreach (ProjectConnection conn in project.Connections)
        {
            if (conn.RouteWaypoints.Count < 2) continue;
            StandardMaterial3D baseMat = conn.NetworkType switch
            {
                PortNetworkType.Power => powerCableMat,
                PortNetworkType.Signal => signalCableMat,
                _ => conn.PipeCatalogId.Contains("stainless", StringComparison.OrdinalIgnoreCase) ? stainlessPipeMat : steelPipeMat
            };
            StandardMaterial3D connMat = (StandardMaterial3D)baseMat.Duplicate();

            float radius = conn.NetworkType switch
            {
                PortNetworkType.Power => 0.032f,
                PortNetworkType.Signal => 0.022f,
                _ => Math.Clamp((float)(conn.InnerDiameterM * 0.58), 0.052f, 0.135f)
            };

            List<MeshInstance3D> segNodes = [];
            for (int i = 0; i < conn.RouteWaypoints.Count - 1; i++)
            {
                if (!TryBuildSegmentTransform(conn.RouteWaypoints[i], conn.RouteWaypoints[i + 1], radius, out Transform3D xf))
                    continue;
                MeshInstance3D seg = new()
                {
                    Name = $"PipeSeg_{conn.ConnectionId}_{i}",
                    Mesh = baseCyl,
                    Transform = xf,
                    MaterialOverride = connMat
                };
                _pipesContainer.AddChild(seg);
                segNodes.Add(seg);

                if (i > 0)
                {
                    Vec3D pt = conn.RouteWaypoints[i];
                    MeshInstance3D elbow = new()
                    {
                        Name = $"Elbow_{conn.ConnectionId}_{i}",
                        Mesh = elbowJoint,
                        Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * (radius * 1.15f)), new Vector3((float)pt.X, (float)pt.Y, (float)pt.Z)),
                        MaterialOverride = connMat
                    };
                    _pipesContainer.AddChild(elbow);
                    segNodes.Add(elbow);
                }
            }

            _pipeSegmentMeshesByConnId[conn.ConnectionId] = segNodes;
        }
    }

    public void RebuildPortMarkers(
        IndustrialProject project,
        IndustrialCatalog catalog,
        bool visible,
        string? sourceEqId = null,
        string? sourcePortId = null)
    {
        if (_portMarkersContainer is null) return;
        foreach (Node ch in _portMarkersContainer.GetChildren()) ch.QueueFree();
        _portMarkersContainer.Visible = visible;
        if (!visible || project.Equipments.Count > 120) return;

        SphereMesh dot = new() { Radius = 0.14f, Height = 0.28f, RadialSegments = 10, Rings = 6 };
        StandardMaterial3D matFree = new() { AlbedoColor = new Color("#5AA876"), EmissionEnabled = true, Emission = new Color("#3A7D52"), EmissionEnergyMultiplier = 0.55f };
        StandardMaterial3D matSource = new() { AlbedoColor = new Color("#E0B24C"), EmissionEnabled = true, Emission = new Color("#B5892A"), EmissionEnergyMultiplier = 0.75f };
        StandardMaterial3D matPower = new() { AlbedoColor = new Color("#D4A13F"), EmissionEnabled = true, Emission = new Color("#9C7224"), EmissionEnergyMultiplier = 0.55f };
        StandardMaterial3D matSignal = new() { AlbedoColor = new Color("#4AA89E"), EmissionEnabled = true, Emission = new Color("#2D736B"), EmissionEnergyMultiplier = 0.55f };

        foreach (ProjectEquipment eq in project.Equipments)
        {
            if (!catalog.TryGetItem(eq.CatalogId, out CatalogItemDefinition cat)) continue;
            foreach (CatalogPortSpec port in cat.Ports)
            {
                Vec3D wp = eq.GetWorldPortPosition(port);
                bool isSrc = string.Equals(eq.Id.Value, sourceEqId, StringComparison.Ordinal) && string.Equals(port.PortId, sourcePortId, StringComparison.Ordinal);
                Material mat = isSrc ? matSource : (port.NetworkType == PortNetworkType.Power ? matPower : (port.NetworkType == PortNetworkType.Signal ? matSignal : matFree));
                _portMarkersContainer.AddChild(new MeshInstance3D
                {
                    Name = $"Port_{eq.Id.Value}_{port.PortId}",
                    Mesh = dot,
                    Position = new Vector3((float)wp.X, (float)wp.Y, (float)wp.Z),
                    Scale = isSrc ? Vector3.One * 1.45f : Vector3.One,
                    MaterialOverride = mat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }
        }
    }

    public void UpdatePlacementGhost(string? catalogId, IndustrialCatalog catalog, Vec3D worldPos, double yawDeg, bool isClear)
    {
        if (_ghostContainer is null) return;
        if (string.IsNullOrWhiteSpace(catalogId) || !catalog.TryGetItem(catalogId, out CatalogItemDefinition cat))
        {
            _ghostContainer.Visible = false;
            return;
        }

        if (!string.Equals(_ghostCatalogId, catalogId, StringComparison.Ordinal))
        {
            foreach (Node ch in _ghostContainer.GetChildren()) ch.QueueFree();
            Node3D? preview = InstantiateGlb(cat.AirAssetKey, EquipmentVisualLod.Lod1Diorama, _activePalette, false, null);
            if (preview is not null)
            {
                preview.Scale = new Vector3((float)cat.VisualScaleVec.X, (float)cat.VisualScaleVec.Y, (float)cat.VisualScaleVec.Z);
                _ghostContainer.AddChild(preview);
            }
            _ghostCatalogId = catalogId;
        }

        StandardMaterial3D ghostMat = new()
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = isClear ? new Color(0.32f, 0.72f, 0.54f, 0.52f) : new Color(0.84f, 0.36f, 0.28f, 0.58f),
            EmissionEnabled = true,
            Emission = isClear ? new Color("#2B664B") : new Color("#8A2E22"),
            EmissionEnergyMultiplier = 0.40f,
            Roughness = 0.45f
        };
        ApplyUniformMaterial(_ghostContainer, ghostMat);

        _ghostContainer.Position = new Vector3((float)worldPos.X, (float)worldPos.Y, (float)worldPos.Z);
        _ghostContainer.RotationDegrees = new Vector3(0.0f, (float)yawDeg, 0.0f);
        _ghostContainer.Visible = true;
    }

    public void HidePlacementGhost()
    {
        if (_ghostContainer is not null) _ghostContainer.Visible = false;
    }

    public void SelectEquipmentById(string? equipmentId, Camera3D? camera)
    {
        if (_manifest is null || string.IsNullOrWhiteSpace(equipmentId))
        {
            SelectEquipmentByIndex(-1, camera);
            return;
        }
        for (int i = 0; i < _manifest.Equipments.Count; i++)
        {
            if (string.Equals(_manifest.Equipments[i].Id.Value, equipmentId, StringComparison.Ordinal))
            {
                SelectEquipmentByIndex(i, camera);
                return;
            }
        }
        SelectEquipmentByIndex(-1, camera);
    }

    public double SyncCompiledProjectHydraulicsToVisuals(
        IndustrialProject project,
        ProjectCompilationResult compiled,
        IReadOnlyDictionary<string, HydraulicStepResult> latestResults)
    {
        if (_manifest is null || compiled.Engine is null || latestResults.Count == 0) return 0.0;

        if (!ReferenceEquals(_cachedCompiledRef, compiled) || !ReferenceEquals(_cachedManifestRef, _manifest) || _cachedProjectAdapter is null)
        {
            Dictionary<string, EquipmentHydraulicBinding> legacyBindings = new(compiled.BindingsByEquipmentId.Count, StringComparer.Ordinal);
            foreach (var kv in compiled.BindingsByEquipmentId)
            {
                legacyBindings[kv.Key] = new EquipmentHydraulicBinding(
                    kv.Value.EquipmentId, kv.Value.NetworkId, kv.Value.HydraulicNodeId, kv.Value.HydraulicLinkId, kv.Value.InstrumentId);
            }

            _cachedProjectAdapter = new HydraulicScenarioBundle
            {
                ScenarioId = HydraulicScenarioId.H04_PumpSystemCurve,
                Code = project.ProjectId.Value,
                TitlePt = project.Name,
                TitleEn = project.Name,
                DescriptionPt = project.Description,
                DescriptionEn = project.Description,
                Engine = compiled.Engine,
                VisualManifest = _manifest,
                BindingsByEquipmentId = legacyBindings,
                TotalHydraulicNodes = compiled.TotalHydraulicNodes,
                TotalHydraulicLinks = compiled.TotalHydraulicLinks,
                LargestCoupledComponentNodes = compiled.Engine.Networks.Count > 0 ? compiled.Engine.Networks.Max(n => n.Definition.Nodes.Count) : 0,
                LargestCoupledComponentLinks = compiled.Engine.Networks.Count > 0 ? compiled.Engine.Networks.Max(n => n.Definition.Links.Count) : 0,
                EquipmentCount = project.Equipments.Count
            };
            _cachedCompiledRef = compiled;
            _cachedManifestRef = _manifest;
        }

        double syncMs = SyncHydraulicsToVisuals(_cachedProjectAdapter, latestResults);

        // Also tint routed 3D pipes according to Flow / Pressure overlay or active flow highlight
        if (_pipeSegmentMeshesByConnId.Count > 0)
        {
            foreach (var kv in _pipeSegmentMeshesByConnId)
            {
                if (!compiled.PipeLinkByConnectionId.TryGetValue(kv.Key, out var pRef)) continue;
                if (!_syncLinkMap.TryGetValue((pRef.NetworkId, pRef.LinkId), out HydraulicLinkResult? lk) || kv.Value.Count == 0) continue;

                double flowM3h = Math.Abs(UnitConversions.FlowM3sToM3h(lk.FlowRateM3s));
                Color pipeCol = _dataOverlayMode == HydraulicVisualOverlayMode.Flow
                    ? EvaluateFlowHeatColor(flowM3h)
                    : (flowM3h > 0.5 ? new Color("#7D95A6") : new Color("#6D747A"));

                if (kv.Value[0].MaterialOverride is StandardMaterial3D sm)
                {
                    sm.AlbedoColor = pipeCol;
                }
            }
        }

        return syncMs;
    }

    private static bool TryBuildSegmentTransform(Vec3D a, Vec3D b, float radius, out Transform3D xform)
    {
        Vector3 va = new((float)a.X, (float)a.Y, (float)a.Z);
        Vector3 vb = new((float)b.X, (float)b.Y, (float)b.Z);
        Vector3 diff = vb - va;
        float len = diff.Length();
        if (len < 0.015f)
        {
            xform = Transform3D.Identity;
            return false;
        }

        Vector3 dir = diff / len;
        Vector3 mid = (va + vb) * 0.5f;
        Vector3 up = MathF.Abs(dir.Y) > 0.98f ? Vector3.Right : Vector3.Up;
        Vector3 side = dir.Cross(up).Normalized();
        Vector3 ortho = side.Cross(dir).Normalized();

        // CylinderMesh extends along local +Y; align local +Y with segment direction!
        Basis basis = new(side * radius, dir * len, ortho * radius);
        xform = new Transform3D(basis, mid);
        return true;
    }

    public void SelectEquipmentByIndex(int index, Camera3D? camera)
    {
        if (_manifest is null || index < 0 || index >= _manifest.Equipments.Count)
        {
            _selectedIndex = -1;
            if (_selectionRing is not null) _selectionRing.Visible = false;
            return;
        }

        _selectedIndex = index;
        EquipmentEntity eq = _manifest.Equipments[index];
        if (_selectionRing is not null)
        {
            Vec3D pos = eq.Transform.Position;
            _selectionRing.Visible = true;
            _selectionRing.Position = new Vector3((float)pos.X, (float)pos.Y + 0.05f, (float)pos.Z);
            float rad = Math.Clamp((float)eq.Catalog.BoundingRadiusMeters * 0.72f, 0.65f, 1.85f);
            _selectionRing.Scale = new Vector3(rad, 1.0f, rad);
        }

        if (camera is not null && (_renderMode == ScalabilityRenderMode.AirHybridInstanced || _renderMode == ScalabilityRenderMode.AirLodNodes))
        {
            EvaluateAndApplyLods(camera, forceFullRebuild: false);
        }
    }

    public int PickEquipmentFromRay(Vector3 rayOrigin, Vector3 rayDir)
    {
        if (_manifest is null) return -1;
        Vector3 dir = rayDir.Normalized();
        int bestIdx = -1;
        float bestT = float.MaxValue;

        IReadOnlyList<EquipmentEntity> list = _manifest.Equipments;
        for (int i = 0; i < list.Count; i++)
        {
            EquipmentEntity eq = list[i];
            Vec3D c = eq.GetWorldBoundsCenter();
            Vector3 center = new((float)c.X, (float)c.Y, (float)c.Z);
            float radius = (float)eq.Catalog.BoundingRadiusMeters * 0.92f;

            Vector3 oc = rayOrigin - center;
            float b = oc.Dot(dir);
            float cVal = oc.Dot(oc) - radius * radius;
            float disc = b * b - cVal;
            if (disc < 0.0f) continue;

            float t = -b - MathF.Sqrt(disc);
            if (t > 0.1f && t < bestT)
            {
                bestT = t;
                bestIdx = i;
            }
        }

        return bestIdx;
    }

    public void EvaluateAndApplyLods(Camera3D camera, bool forceFullRebuild = false)
    {
        if (_manifest is null) return;
        if (_renderMode == ScalabilityRenderMode.TechnicalIsolated || _renderMode == ScalabilityRenderMode.DioramaIsolated)
        {
            _lastLodEvalMs = 0.0;
            _lastTransitions = 0;
            return;
        }

        Stopwatch sw = Stopwatch.StartNew();
        Vector3 camPos = camera.GlobalPosition;
        double fovDeg = camera.Fov;
        double vpHeight = Math.Max(360.0, camera.GetViewport()?.GetVisibleRect().Size.Y ?? 900.0);

        IReadOnlyList<EquipmentEntity> equipments = _manifest.Equipments;
        int n = equipments.Count;
        int transitions = 0;
        HashSet<string> dirtySectors = new(StringComparer.Ordinal);

        // Pre-rank closest LOD0 candidates so giant plants never exceed MaxSimultaneousLod0Nodes detailed Node3Ds
        List<(int Index, double DistSq)> lod0Candidates = new();

        for (int i = 0; i < n; i++)
        {
            EquipmentEntity eq = equipments[i];
            Vec3D ctr = eq.GetWorldBoundsCenter();
            double dx = camPos.X - ctr.X;
            double dy = camPos.Y - ctr.Y;
            double dz = camPos.Z - ctr.Z;
            double distSq = dx * dx + dy * dy + dz * dz;
            double dist = Math.Sqrt(distSq);

            bool isSelected = i == _selectedIndex;
            EquipmentVisualLod desired = AdaptiveLodEvaluator.Evaluate(
                dist, eq.Catalog.BoundingRadiusMeters, fovDeg, vpHeight,
                _currentLods[i], isSelected, _qualityLodBias, _lodConfig);

            if (desired == EquipmentVisualLod.Lod0Technical)
            {
                lod0Candidates.Add((i, isSelected ? -1.0 : distSq));
            }
            else if (desired != _currentLods[i])
            {
                _currentLods[i] = desired;
                transitions++;
                dirtySectors.Add(eq.SectorId);
            }
        }

        // Enforce LOD0 cap deterministically by proximity (selected equipment always wins with -1.0 priority)
        if (lod0Candidates.Count > MaxSimultaneousLod0Nodes)
        {
            lod0Candidates.Sort((a, b) => a.DistSq.CompareTo(b.DistSq));
        }

        for (int k = 0; k < lod0Candidates.Count; k++)
        {
            int idx = lod0Candidates[k].Index;
            EquipmentVisualLod finalLod = k < MaxSimultaneousLod0Nodes
                ? EquipmentVisualLod.Lod0Technical
                : EquipmentVisualLod.Lod1Diorama;
            if (finalLod != _currentLods[idx])
            {
                _currentLods[idx] = finalLod;
                transitions++;
                dirtySectors.Add(equipments[idx].SectorId);
            }
        }

        if (_renderMode == ScalabilityRenderMode.AirLodNodes)
        {
            for (int i = 0; i < n; i++)
            {
                if (forceFullRebuild || !_activeNodes.TryGetValue(i, out Node3D? existing) || existing.GetMeta("lod").AsInt32() != (int)_currentLods[i])
                {
                    MountEquipmentNode(i, _currentLods[i]);
                }
            }
        }
        else // AirHybridInstanced
        {
            // Mount or unmount LOD 0 interactive Node3D instances
            for (int i = 0; i < n; i++)
            {
                bool shouldBeNode = _currentLods[i] == EquipmentVisualLod.Lod0Technical;
                bool isNode = _activeNodes.ContainsKey(i);
                if (shouldBeNode && !isNode)
                {
                    MountEquipmentNode(i, EquipmentVisualLod.Lod0Technical);
                    dirtySectors.Add(equipments[i].SectorId);
                }
                else if (!shouldBeNode && isNode)
                {
                    UnmountEquipmentNode(i);
                    dirtySectors.Add(equipments[i].SectorId);
                }
            }

            if (forceFullRebuild)
            {
                _pendingDirtySectors.Clear();
                _pendingDirtySectorSet.Clear();
                RebuildMultiMeshBatchesForAllSectors();
            }
            else
            {
                foreach (string sectorId in dirtySectors)
                {
                    if (_pendingDirtySectorSet.Add(sectorId))
                    {
                        _pendingDirtySectors.Enqueue(sectorId);
                    }
                }

                // Amortize dirty sector MultiMesh rebuilds to eliminate single-frame hitches on 500+ eq complexes!
                int rebuilt = 0;
                while (_pendingDirtySectors.Count > 0 && rebuilt < MaxDirtySectorsRebuiltPerLodPass)
                {
                    string sectorId = _pendingDirtySectors.Dequeue();
                    _pendingDirtySectorSet.Remove(sectorId);
                    RebuildMultiMeshBatchesForSector(sectorId);
                    rebuilt++;
                }
            }
        }

        sw.Stop();
        _lastLodEvalMs = sw.Elapsed.TotalMilliseconds;
        _lastTransitions = transitions;
    }

    /// <summary>
    /// Smoothly drains at most one queued dirty MultiMesh sector on non-LOD frames so large camera sweeps
    /// stay responsive without 40ms spikes.
    /// </summary>
    public double DrainOnePendingDirtySector()
    {
        if (_pendingDirtySectors.Count == 0 || _manifest is null) return 0.0;
        Stopwatch sw = Stopwatch.StartNew();
        string sectorId = _pendingDirtySectors.Dequeue();
        _pendingDirtySectorSet.Remove(sectorId);
        RebuildMultiMeshBatchesForSector(sectorId);
        sw.Stop();
        return sw.Elapsed.TotalMilliseconds;
    }

    public void SetDataOverlayMode(HydraulicVisualOverlayMode overlay)
    {
        _dataOverlayMode = overlay;
    }

    public void SetPhysicsVisualMode(bool active)
    {
        _physicsVisualMode = active;
    }

    /// <summary>
    /// Synchronizes authoritative ISC hydraulic results to AIR visuals (read-only consumer of ISC state!).
    /// Drives real tank sight-glass levels, pump shaft speeds, valve handwheel angles, gauge needles,
    /// flow direction chevrons, alarm tints, and optional Flow/Pressure/Level/Energy data overlays.
    /// </summary>
    public double SyncHydraulicsToVisuals(
        HydraulicScenarioBundle bundle,
        IReadOnlyDictionary<string, HydraulicStepResult> latestResults)
    {
        if (_manifest is null || latestResults.Count == 0) return 0.0;
        Stopwatch sw = Stopwatch.StartNew();

        // Reuse pre-allocated dictionaries to eliminate per-tick GC pressure on 500+ equipment complexes!
        _syncNodeMap.Clear();
        _syncTankMap.Clear();
        _syncLinkMap.Clear();
        Dictionary<(string Net, string Node), HydraulicNodeResult> nodeMap = _syncNodeMap;
        Dictionary<(string Net, string Node), HydraulicTankResult> tankMap = _syncTankMap;
        Dictionary<(string Net, string Link), HydraulicLinkResult> linkMap = _syncLinkMap;

        foreach (HydraulicStepResult r in latestResults.Values)
        {
            for (int i = 0; i < r.Nodes.Count; i++) nodeMap[(r.NetworkId, r.Nodes[i].NodeId)] = r.Nodes[i];
            for (int i = 0; i < r.Tanks.Count; i++) tankMap[(r.NetworkId, r.Tanks[i].NodeId)] = r.Tanks[i];
            for (int i = 0; i < r.Links.Count; i++) linkMap[(r.NetworkId, r.Links[i].LinkId)] = r.Links[i];
        }

        IReadOnlyList<EquipmentEntity> equipments = _manifest.Equipments;
        for (int i = 0; i < equipments.Count; i++)
        {
            EquipmentEntity eq = equipments[i];
            if (!bundle.BindingsByEquipmentId.TryGetValue(eq.Id.Value, out EquipmentHydraulicBinding? bind))
            {
                continue;
            }

            bundle.Engine.TryGetNetwork(bind.NetworkId, out HydraulicNetworkRuntime? rt);
            Color tint = Colors.White;
            EquipmentOperationalState opState = EquipmentOperationalState.Running;
            double loadMetric = 0.0;

            if (bind.HydraulicNodeId is not null && tankMap.TryGetValue((bind.NetworkId, bind.HydraulicNodeId), out HydraulicTankResult? tk))
            {
                _liveTankFill[i] = tk.FillFraction;
                loadMetric = tk.FillFraction;
                opState = (tk.IsEmpty || tk.StepOverflowVolumeM3 > 1e-6)
                    ? EquipmentOperationalState.Faulted
                    : EquipmentOperationalState.Running;

                UpdateTankSightGlassVisual(i, eq, tk);

                if (_dataOverlayMode == HydraulicVisualOverlayMode.Level)
                {
                    tint = EvaluateLevelHeatColor(tk.FillFraction);
                }
                else if (_dataOverlayMode == HydraulicVisualOverlayMode.Pressure && nodeMap.TryGetValue((bind.NetworkId, bind.HydraulicNodeId), out HydraulicNodeResult? tNode))
                {
                    tint = EvaluatePressureHeatColor(UnitConversions.PaToBar(tNode.GaugePressurePa));
                }
                else
                {
                    tint = tk.StepOverflowVolumeM3 > 1e-6
                        ? new Color("#D47B6A")
                        : (tk.IsEmpty ? new Color("#D9B26F") : Colors.White);
                }
            }
            else if (bind.HydraulicNodeId is not null && nodeMap.TryGetValue((bind.NetworkId, bind.HydraulicNodeId), out HydraulicNodeResult? nd))
            {
                double bar = UnitConversions.PaToBar(nd.GaugePressurePa);
                _liveGaugeBar[i] = bar;
                loadMetric = Math.Clamp(bar / 10.0, 0.0, 1.0);
                opState = nd.UnmetDemandM3s > 1e-6 ? EquipmentOperationalState.Faulted : EquipmentOperationalState.Running;

                if (_dataOverlayMode == HydraulicVisualOverlayMode.Pressure)
                {
                    tint = EvaluatePressureHeatColor(bar);
                }
                else if (nd.UnmetDemandM3s > 1e-6)
                {
                    tint = new Color("#D48A6A");
                }
            }
            else if (bind.HydraulicLinkId is not null && linkMap.TryGetValue((bind.NetworkId, bind.HydraulicLinkId), out HydraulicLinkResult? lk))
            {
                _liveFlowM3s[i] = lk.FlowRateM3s;
                double flowM3h = Math.Abs(UnitConversions.FlowM3sToM3h(lk.FlowRateM3s));
                loadMetric = Math.Clamp(flowM3h / 120.0, 0.0, 1.0);

                if (lk.Kind == HydraulicLinkKind.Pump && rt is not null && rt.Definition.TryGetLinkIndex(lk.LinkId, out int pIdx))
                {
                    bool faulted = rt.PumpFaulted[pIdx] || (rt.PumpRunning[pIdx] && !rt.PumpPowered[pIdx]);
                    bool running = rt.PumpRunning[pIdx] && rt.PumpPowered[pIdx] && !rt.PumpFaulted[pIdx];
                    opState = faulted ? EquipmentOperationalState.Faulted : (running ? EquipmentOperationalState.Running : EquipmentOperationalState.Standby);
                    _livePumpSpeedFactor[i] = running ? rt.PumpRelativeSpeed[pIdx] : 0.0;
                    UpdateFlowChevronVisual(i, eq, lk.FlowRateM3s);

                    if (_dataOverlayMode == HydraulicVisualOverlayMode.Energy)
                    {
                        tint = EvaluateEnergyHeatColor(UnitConversions.WattsToKilowatts(lk.ElectricalPowerW));
                    }
                    else if (_dataOverlayMode == HydraulicVisualOverlayMode.Flow)
                    {
                        tint = EvaluateFlowHeatColor(flowM3h);
                    }
                    else
                    {
                        tint = PilotMaterialLibrary.GetOperationalStateTint(opState);
                    }
                }
                else if (lk.Kind == HydraulicLinkKind.Valve && rt is not null && rt.Definition.TryGetLinkIndex(lk.LinkId, out int vIdx))
                {
                    double open = rt.ValveOpening[vIdx];
                    _liveValveOpening[i] = open;
                    opState = rt.ValveFaultedStuck[vIdx]
                        ? EquipmentOperationalState.Faulted
                        : (lk.IsTopologicallyOpen ? EquipmentOperationalState.Running : EquipmentOperationalState.Standby);
                    UpdateFlowChevronVisual(i, eq, lk.FlowRateM3s);

                    if (_dataOverlayMode == HydraulicVisualOverlayMode.Flow)
                    {
                        tint = EvaluateFlowHeatColor(flowM3h);
                    }
                    else
                    {
                        tint = PilotMaterialLibrary.GetOperationalStateTint(opState);
                    }
                }
            }

            eq.SetOperationalState(opState, loadMetric);

            if (!_lodDebugOverlay && _equipmentMultiMeshLookup.TryGetValue(i, out (MultiMeshSlot Slot, int InstanceIndex) mmRef))
            {
                mmRef.Slot.Node.Multimesh.SetInstanceColor(mmRef.InstanceIndex, tint);
            }
        }

        sw.Stop();
        return sw.Elapsed.TotalMilliseconds;
    }

    private void UpdateTankSightGlassVisual(int eqIndex, EquipmentEntity eq, HydraulicTankResult tk)
    {
        if (_worldContainer is null || _manifest is null || _manifest.Equipments.Count > 120) return;

        if (!_tankLevelColumns.TryGetValue(eqIndex, out MeshInstance3D? bar) || !GodotObject.IsInstanceValid(bar))
        {
            StandardMaterial3D mat = new()
            {
                AlbedoColor = new Color("#3A86A8"),
                Roughness = 0.25f,
                Metallic = 0.05f,
                EmissionEnabled = true,
                Emission = new Color("#26607A"),
                EmissionEnergyMultiplier = 0.35f
            };
            bar = new MeshInstance3D
            {
                Name = $"TankLevelCol_{eq.Id.Value}",
                Mesh = new CylinderMesh { TopRadius = 0.075f, BottomRadius = 0.075f, Height = 1.0f, RadialSegments = 10 },
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _worldContainer.AddChild(bar);
            _tankLevelColumns[eqIndex] = bar;
        }

        float maxVisualH = 3.10f;
        float h = Math.Max(0.06f, (float)tk.FillFraction * maxVisualH);
        Vec3D worldBase = eq.Transform.TransformLocalPoint(new Vec3D(0.0, 0.55, 1.38));
        bar.Position = new Vector3((float)worldBase.X, (float)worldBase.Y + h * 0.5f, (float)worldBase.Z);
        bar.Scale = new Vector3(1.0f, h, 1.0f);

        if (bar.MaterialOverride is StandardMaterial3D sm)
        {
            Color c = tk.StepOverflowVolumeM3 > 1e-6
                ? new Color("#C85A3F")
                : (tk.FillFraction <= 0.15 ? new Color("#C99738") : new Color("#3A86A8"));
            sm.AlbedoColor = c;
            sm.Emission = c * 0.65f;
        }
    }

    private void UpdateFlowChevronVisual(int eqIndex, EquipmentEntity eq, double flowM3s)
    {
        if (_worldContainer is null || _manifest is null || _manifest.Equipments.Count > 120) return;

        if (!_flowMarkers.TryGetValue(eqIndex, out MeshInstance3D? arrow) || !GodotObject.IsInstanceValid(arrow))
        {
            StandardMaterial3D mat = new()
            {
                AlbedoColor = new Color("#4FA3C7"),
                Roughness = 0.35f,
                EmissionEnabled = true,
                Emission = new Color("#327894"),
                EmissionEnergyMultiplier = 0.45f
            };
            arrow = new MeshInstance3D
            {
                Name = $"FlowDirMarker_{eq.Id.Value}",
                Mesh = new PrismMesh { Size = new Vector3(0.22f, 0.30f, 0.10f) },
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _worldContainer.AddChild(arrow);
            _flowMarkers[eqIndex] = arrow;
        }

        double absQ = Math.Abs(flowM3s);
        arrow.Visible = absQ > 1e-5;
        if (!arrow.Visible) return;

        Vec3D p = eq.Transform.TransformLocalPoint(new Vec3D(0.0, 1.48, 0.0));
        float pulse = MathF.Sin(_animTime * 4.5f + eqIndex) * 0.08f;
        float dirSign = flowM3s >= 0.0 ? 1.0f : -1.0f;
        arrow.Position = new Vector3((float)p.X + pulse * dirSign, (float)p.Y, (float)p.Z);
        arrow.RotationDegrees = new Vector3(0.0f, (float)eq.Transform.RotationDeg.Y, dirSign > 0 ? -90.0f : 90.0f);
    }

    private static Color EvaluateFlowHeatColor(double flowM3h)
    {
        float t = Math.Clamp((float)(flowM3h / 120.0), 0.0f, 1.0f);
        return new Color("#6E7880").Lerp(new Color("#4AA3C4"), t);
    }

    private static Color EvaluatePressureHeatColor(double bar)
    {
        float t = Math.Clamp((float)(bar / 4.5), 0.0f, 1.0f);
        return t < 0.5f
            ? new Color("#6B8FA3").Lerp(new Color("#5FA176"), t * 2.0f)
            : new Color("#5FA176").Lerp(new Color("#C98A42"), (t - 0.5f) * 2.0f);
    }

    private static Color EvaluateLevelHeatColor(double fillFrac)
    {
        float t = Math.Clamp((float)fillFrac, 0.0f, 1.0f);
        return t < 0.2f
            ? new Color("#C77054")
            : (t > 0.9f ? new Color("#C99738") : new Color("#4F8EA8").Lerp(new Color("#5DA377"), t));
    }

    private static Color EvaluateEnergyHeatColor(double kw)
    {
        float t = Math.Clamp((float)(kw / 15.0), 0.0f, 1.0f);
        return new Color("#6D787E").Lerp(new Color("#D49844"), t);
    }

    public double SyncOperationalStatesToVisuals(IReadOnlyList<int> changedIndices)
    {
        if (_manifest is null || changedIndices.Count == 0) return 0.0;
        Stopwatch sw = Stopwatch.StartNew();

        for (int k = 0; k < changedIndices.Count; k++)
        {
            int eqIdx = changedIndices[k];
            if (eqIdx < 0 || eqIdx >= _manifest.Equipments.Count) continue;

            EquipmentEntity eq = _manifest.Equipments[eqIdx];
            Color tint = PilotMaterialLibrary.GetOperationalStateTint(eq.OperationalState);

            if (_equipmentMultiMeshLookup.TryGetValue(eqIdx, out (MultiMeshSlot Slot, int InstanceIndex) mmRef))
            {
                mmRef.Slot.Node.Multimesh.SetInstanceColor(mmRef.InstanceIndex, tint);
            }
        }

        sw.Stop();
        return sw.Elapsed.TotalMilliseconds;
    }

    public void UpdateAnimations(double delta, bool enabled)
    {
        if (!enabled || _manifest is null) return;
        _animTime += (float)delta;
        float dt = (float)delta;

        // Only LOD 0 interactive nodes run micro-animations — distant LOD 1..3 incur zero animation CPU cost!
        foreach (KeyValuePair<int, List<Node3D>> kv in _nodeRotors)
        {
            if (kv.Key >= _manifest.Equipments.Count) continue;
            float speedFactor = _physicsVisualMode
                ? (_livePumpSpeedFactor.TryGetValue(kv.Key, out double sf) ? (float)sf : 0.0f)
                : (_manifest.Equipments[kv.Key].OperationalState == EquipmentOperationalState.Running ? 1.0f : 0.0f);
            if (speedFactor <= 0.01f) continue;

            foreach (Node3D rotor in kv.Value)
            {
                if (GodotObject.IsInstanceValid(rotor)) rotor.RotateX(dt * 14.0f * speedFactor);
            }
        }

        foreach (KeyValuePair<int, List<Node3D>> kv in _nodeNeedles)
        {
            if (kv.Key >= _manifest.Equipments.Count) continue;
            EquipmentEntity eq = _manifest.Equipments[kv.Key];
            float target;
            if (_physicsVisualMode && _liveGaugeBar.TryGetValue(kv.Key, out double bar))
            {
                // Real Bourdon 0–10 bar scale mapped across [-1.15, +1.15] rad
                float norm = Math.Clamp((float)(bar / 10.0), 0.0f, 1.0f);
                target = -1.15f + norm * 2.30f;
            }
            else
            {
                float osc = eq.OperationalState == EquipmentOperationalState.Running ? MathF.Sin(_animTime * 2.8f + kv.Key) * 0.05f : 0.0f;
                target = (eq.OperationalState == EquipmentOperationalState.Running ? (float)(eq.DemonstrativeLoadFactor * 1.4 - 0.65) : -0.95f) + osc;
            }

            foreach (Node3D needle in kv.Value)
            {
                if (GodotObject.IsInstanceValid(needle)) needle.Rotation = new Vector3(0.0f, 0.0f, target);
            }
        }

        if (_physicsVisualMode)
        {
            foreach (KeyValuePair<int, List<Node3D>> kv in _nodeHandwheels)
            {
                if (!_liveValveOpening.TryGetValue(kv.Key, out double open)) continue;
                float angle = (float)(open * Math.PI * 2.0);
                foreach (Node3D hw in kv.Value)
                {
                    if (GodotObject.IsInstanceValid(hw)) hw.Rotation = new Vector3(0.0f, angle, 0.0f);
                }
            }
        }
    }

    public HybridRenderStats GetStats(double lastStateDriverMs, double lastVisualSyncMs)
    {
        int l0 = 0, l1 = 0, l2 = 0, l3 = 0;
        for (int i = 0; i < _currentLods.Length; i++)
        {
            switch (_currentLods[i])
            {
                case EquipmentVisualLod.Lod0Technical: l0++; break;
                case EquipmentVisualLod.Lod1Diorama: l1++; break;
                case EquipmentVisualLod.Lod2Simplified: l2++; break;
                default: l3++; break;
            }
        }

        return new HybridRenderStats(
            EquipmentCount: _manifest?.Equipments.Count ?? 0,
            InfrastructurePropCount: _manifest?.InfrastructureProps.Count ?? 0,
            Lod0Count: l0,
            Lod1Count: l1,
            Lod2Count: l2,
            Lod3Count: l3,
            ActiveLod0Nodes: _activeNodes.Count,
            ActiveMultiMeshBatches: _multiMeshes.Count,
            LodTransitionsLastPass: _lastTransitions,
            LodEvalMs: _lastLodEvalMs,
            StateDriverMs: lastStateDriverMs,
            VisualSyncMs: lastVisualSyncMs);
    }

    private void RebuildMultiMeshBatchesForAllSectors()
    {
        if (_manifest is null || _multiMeshContainer is null) return;
        foreach (Node child in _multiMeshContainer.GetChildren())
        {
            child.QueueFree();
        }
        _multiMeshes.Clear();
        _equipmentMultiMeshLookup.Clear();

        foreach (SectorDefinition sec in _manifest.Sectors)
        {
            RebuildMultiMeshBatchesForSector(sec.SectorId);
        }
    }

    private void RebuildMultiMeshBatchesForSector(string sectorId)
    {
        if (_manifest is null || _multiMeshContainer is null) return;

        // Clear existing slots for this sector only (O(sector) instead of O(world)!)
        List<(string, string, EquipmentVisualLod)> keysToRemove = new();
        foreach (var kv in _multiMeshes)
        {
            if (kv.Key.SectorId == sectorId)
            {
                foreach (int eqIdx in kv.Value.EquipmentIndices)
                {
                    _equipmentMultiMeshLookup.Remove(eqIdx);
                }
                kv.Value.Node.QueueFree();
                keysToRemove.Add(kv.Key);
            }
        }
        foreach (var key in keysToRemove) _multiMeshes.Remove(key);

        // Group non-LOD0 equipments in this sector by (AssetKey, Lod)
        Dictionary<(string AssetKey, EquipmentVisualLod Lod), List<int>> grouped = new();
        for (int i = 0; i < _manifest.Equipments.Count; i++)
        {
            EquipmentEntity eq = _manifest.Equipments[i];
            if (eq.SectorId != sectorId) continue;
            EquipmentVisualLod lod = _currentLods[i];
            if (lod == EquipmentVisualLod.Lod0Technical) continue;

            var gKey = (eq.Catalog.AssetKey, lod);
            if (!grouped.TryGetValue(gKey, out List<int>? list))
            {
                list = new List<int>();
                grouped[gKey] = list;
            }
            list.Add(i);
        }

        foreach (var kv in grouped)
        {
            string assetKey = kv.Key.AssetKey;
            EquipmentVisualLod lod = kv.Key.Lod;
            List<int> indices = kv.Value;

            ArrayMesh? bakedMesh = GetOrCreateBakedArrayMesh(assetKey, lod, _activePalette, _lodDebugOverlay);
            if (bakedMesh is null) continue;

            MultiMesh mm = new()
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = bakedMesh,
                InstanceCount = indices.Count
            };

            MultiMeshInstance3D mmi = new()
            {
                Name = $"MM_{sectorId}_{assetKey}_{lod}",
                Multimesh = mm,
                // Skip shadow casting on distant LOD3 proxies for large-complex GPU relief
                CastShadow = lod == EquipmentVisualLod.Lod3Aggregate
                    ? GeometryInstance3D.ShadowCastingSetting.Off
                    : GeometryInstance3D.ShadowCastingSetting.On
            };

            MultiMeshSlot slot = new() { Node = mmi, EquipmentIndices = indices };

            for (int inst = 0; inst < indices.Count; inst++)
            {
                int eqIdx = indices[inst];
                EquipmentEntity eq = _manifest.Equipments[eqIdx];
                mm.SetInstanceTransform(inst, ToGodotTransform(eq.Transform));
                mm.SetInstanceColor(inst, _lodDebugOverlay
                    ? Colors.White
                    : PilotMaterialLibrary.GetOperationalStateTint(eq.OperationalState));
                _equipmentMultiMeshLookup[eqIdx] = (slot, inst);
            }

            _multiMeshContainer.AddChild(mmi);
            _multiMeshes[(sectorId, assetKey, lod)] = slot;
        }
    }

    private void BuildInfrastructureProps(ScalabilityScenarioManifest manifest)
    {
        if (_propsContainer is null) return;

        bool useInstancing = _renderMode == ScalabilityRenderMode.AirHybridInstanced;
        EquipmentVisualLod propLod = _renderMode switch
        {
            ScalabilityRenderMode.TechnicalIsolated => EquipmentVisualLod.Lod0Technical,
            ScalabilityRenderMode.DioramaIsolated => EquipmentVisualLod.Lod1Diorama,
            _ => manifest.Equipments.Count >= 500 ? EquipmentVisualLod.Lod2Simplified : EquipmentVisualLod.Lod1Diorama
        };

        if (!useInstancing)
        {
            foreach (InfrastructurePropPlacement p in manifest.InfrastructureProps)
            {
                Node3D? inst = InstantiateGlb(p.AssetKey, propLod, _activePalette, false, p.SignTextureOverride);
                if (inst is null) continue;
                inst.Name = p.PropId;
                inst.Transform = ToGodotTransform(p.Transform);
                _propsContainer.AddChild(inst);
            }
            return;
        }

        // Batch infrastructure props by (SectorId, AssetKey) into MultiMeshInstance3Ds — massive draw-call reduction!
        Dictionary<(string SectorId, string AssetKey), List<InfrastructurePropPlacement>> groups = new();
        foreach (InfrastructurePropPlacement p in manifest.InfrastructureProps)
        {
            // Keep signage crisp at LOD0 so EST-VM-01 plate stays sharp!
            if (p.AssetKey == "industrial_signage_stand")
            {
                Node3D? sign = InstantiateGlb(p.AssetKey, EquipmentVisualLod.Lod0Technical, _activePalette, false, p.SignTextureOverride ?? "mat_sign_face");
                if (sign is not null)
                {
                    sign.Name = p.PropId;
                    sign.Transform = ToGodotTransform(p.Transform);
                    _propsContainer.AddChild(sign);
                }
                continue;
            }

            var key = (p.SectorId, p.AssetKey);
            if (!groups.TryGetValue(key, out List<InfrastructurePropPlacement>? list))
            {
                list = new List<InfrastructurePropPlacement>();
                groups[key] = list;
            }
            list.Add(p);
        }

        foreach (var kv in groups)
        {
            ArrayMesh? mesh = GetOrCreateBakedArrayMesh(kv.Key.AssetKey, propLod, _activePalette, false);
            if (mesh is null) continue;

            MultiMesh mm = new()
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = mesh,
                InstanceCount = kv.Value.Count
            };

            for (int i = 0; i < kv.Value.Count; i++)
            {
                mm.SetInstanceTransform(i, ToGodotTransform(kv.Value[i].Transform));
            }

            MultiMeshInstance3D mmi = new()
            {
                Name = $"PropMM_{kv.Key.SectorId}_{kv.Key.AssetKey}",
                Multimesh = mm,
                CastShadow = kv.Key.AssetKey == "containment_bund_pad"
                    ? GeometryInstance3D.ShadowCastingSetting.Off
                    : GeometryInstance3D.ShadowCastingSetting.On
            };
            _propsContainer.AddChild(mmi);
        }
    }

    private void MountEquipmentNode(int index, EquipmentVisualLod lod)
    {
        if (_manifest is null || _lod0Container is null) return;
        UnmountEquipmentNode(index);

        EquipmentEntity eq = _manifest.Equipments[index];
        string? signOverride = eq.Catalog.AssetKey == "instrument_pressure_gauge" ? "mat_gauge_dial" : null;
        Node3D? node = InstantiateGlb(eq.Catalog.AssetKey, lod, _activePalette, _lodDebugOverlay, signOverride);
        if (node is null) return;

        node.Name = $"Eq_{index}_{eq.Id.Value}";
        node.Transform = ToGodotTransform(eq.Transform);
        node.SetMeta("lod", (int)lod);
        _lod0Container.AddChild(node);
        _activeNodes[index] = node;

        if (lod == EquipmentVisualLod.Lod0Technical)
        {
            List<Node3D> rotors = new();
            List<Node3D> needles = new();
            List<Node3D> wheels = new();
            CollectNamed(node, "PumpShaftRotor", rotors);
            CollectNamed(node, "GaugeNeedle", needles);
            CollectNamed(node, "ValveHandwheel", wheels);
            if (rotors.Count > 0) _nodeRotors[index] = rotors;
            if (needles.Count > 0) _nodeNeedles[index] = needles;
            if (wheels.Count > 0) _nodeHandwheels[index] = wheels;
        }
    }

    private void UnmountEquipmentNode(int index)
    {
        if (_activeNodes.TryGetValue(index, out Node3D? existing))
        {
            existing.QueueFree();
            _activeNodes.Remove(index);
        }
        _nodeRotors.Remove(index);
        _nodeNeedles.Remove(index);
        _nodeHandwheels.Remove(index);
    }

    private Node3D? InstantiateGlb(string assetKey, EquipmentVisualLod lod, VisualProposal palette, bool lodDebug, string? signOverride)
    {
        string profile = lod switch
        {
            EquipmentVisualLod.Lod0Technical => "technical",
            EquipmentVisualLod.Lod1Diorama => "diorama",
            EquipmentVisualLod.Lod2Simplified => "lod2",
            _ => "lod3"
        };
        string path = $"res://assets/models/pilot_station/{profile}/{assetKey}.glb";
        if (!_sceneCache.TryGetValue(path, out PackedScene? scene))
        {
            scene = ResourceLoader.Load<PackedScene>(path);
            if (scene is null) return null;
            _sceneCache[path] = scene;
        }

        Node3D inst = scene.Instantiate<Node3D>();
        if (lodDebug)
        {
            ApplyUniformMaterial(inst, _materials.GetLodDebugMaterial(lod));
        }
        else
        {
            _materials.ApplyToSubtree(inst, palette, signOverride);
        }
        return inst;
    }

    private ArrayMesh? GetOrCreateBakedArrayMesh(string assetKey, EquipmentVisualLod lod, VisualProposal palette, bool lodDebug)
    {
        var cacheKey = (assetKey, lod, palette, lodDebug);
        if (_bakedMeshCache.TryGetValue(cacheKey, out ArrayMesh? cached))
        {
            return cached;
        }

        string? signOverride = assetKey == "instrument_pressure_gauge" ? "mat_gauge_dial" : null;
        Node3D? temp = InstantiateGlb(assetKey, lod, palette, lodDebug, signOverride);
        if (temp is null)
        {
            _bakedMeshCache[cacheKey] = null;
            return null;
        }

        // Merge child MeshInstances (e.g., ValveGateBody + ValveHandwheel) into one clean multi-surface ArrayMesh
        ArrayMesh merged = new();
        void CollectMesh(Node n, Transform3D xform)
        {
            if (n is MeshInstance3D mi && mi.Mesh is not null)
            {
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    Material? mat = mi.GetSurfaceOverrideMaterial(s) ?? mi.Mesh.SurfaceGetMaterial(s);
                    Godot.Collections.Array arrays = mi.Mesh.SurfaceGetArrays(s);
                    if (xform != Transform3D.Identity)
                    {
                        Vector3[] verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                        for (int v = 0; v < verts.Length; v++) verts[v] = xform * verts[v];
                        arrays[(int)Mesh.ArrayType.Vertex] = verts;
                        if (arrays[(int)Mesh.ArrayType.Normal].VariantType != Variant.Type.Nil)
                        {
                            Vector3[] norms = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                            Basis nBasis = xform.Basis.Inverse().Transposed();
                            for (int v = 0; v < norms.Length; v++) norms[v] = (nBasis * norms[v]).Normalized();
                            arrays[(int)Mesh.ArrayType.Normal] = norms;
                        }
                    }

                    merged.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                    if (mat is not null)
                    {
                        merged.SurfaceSetMaterial(merged.GetSurfaceCount() - 1, mat);
                    }
                }
            }

            foreach (Node child in n.GetChildren())
            {
                Transform3D next = child is Node3D n3 ? xform * n3.Transform : xform;
                CollectMesh(child, next);
            }
        }

        CollectMesh(temp, Transform3D.Identity);
        temp.Free();

        ArrayMesh? result = merged.GetSurfaceCount() > 0 ? merged : null;
        _bakedMeshCache[cacheKey] = result;
        return result;
    }

    private void BuildIndustrialGroundAndRoads(Node3D parent, ScalabilityScenarioManifest manifest)
    {
        float apronW = Math.Max(20.0f, (float)manifest.WorldSpanX + 12.0f);
        float apronD = Math.Max(16.0f, (float)manifest.WorldSpanZ + 12.0f);

        StandardMaterial3D asphalt = (StandardMaterial3D)_materials.GetMaterial(_activePalette, "mat_yard_asphalt").Duplicate();
        asphalt.Uv1Scale = new Vector3(apronW / 3.2f, apronD / 3.2f, 1.0f);

        MeshInstance3D apron = new()
        {
            Name = "ComplexAsphaltApron",
            Mesh = new BoxMesh { Size = new Vector3(apronW, 0.14f, apronD) },
            Position = new Vector3(0.0f, -0.25f, 0.0f),
            MaterialOverride = asphalt,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(apron);

        MeshInstance3D curb = new()
        {
            Name = "ComplexConcreteBorder",
            Mesh = new BoxMesh { Size = new Vector3(apronW + 0.6f, 0.10f, apronD + 0.6f) },
            Position = new Vector3(0.0f, -0.29f, 0.0f),
            MaterialOverride = _materials.GetMaterial(_activePalette, "mat_concrete"),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(curb);

        float terrainSpan = Math.Max(220.0f, Math.Max(apronW, apronD) * 2.4f);
        MeshInstance3D terrain = new()
        {
            Name = "ValeMeridianTerrain",
            Mesh = new PlaneMesh { Size = new Vector2(terrainSpan, terrainSpan) },
            Position = new Vector3(0.0f, -0.34f, 0.0f),
            MaterialOverride = _materials.GetMaterial(_activePalette, "mat_yard_terrain"),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(terrain);
    }

    private static Node3D BuildSelectionRing()
    {
        TorusMesh torus = new() { InnerRadius = 0.92f, OuterRadius = 1.00f, Rings = 32, RingSegments = 10 };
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

    private static Transform3D ToGodotTransform(SpatialTransform xf)
    {
        Basis basis = Basis.FromEuler(new Vector3(
            Mathf.DegToRad((float)xf.RotationDeg.X),
            Mathf.DegToRad((float)xf.RotationDeg.Y),
            Mathf.DegToRad((float)xf.RotationDeg.Z)));
        basis = basis.Scaled(new Vector3((float)xf.Scale.X, (float)xf.Scale.Y, (float)xf.Scale.Z));
        return new Transform3D(basis, new Vector3((float)xf.Position.X, (float)xf.Position.Y, (float)xf.Position.Z));
    }

    private static void ApplyUniformMaterial(Node root, Material mat)
    {
        if (root is MeshInstance3D mi && mi.Mesh is not null)
        {
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
            {
                mi.SetSurfaceOverrideMaterial(i, mat);
            }
        }
        foreach (Node child in root.GetChildren()) ApplyUniformMaterial(child, mat);
    }

    private static void CollectNamed(Node root, string token, List<Node3D> list)
    {
        if (root is Node3D n3 && n3.Name.ToString().Contains(token, StringComparison.OrdinalIgnoreCase))
        {
            list.Add(n3);
        }
        foreach (Node child in root.GetChildren()) CollectNamed(child, token, list);
    }
}
