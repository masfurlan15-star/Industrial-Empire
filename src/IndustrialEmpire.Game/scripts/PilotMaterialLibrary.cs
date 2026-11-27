using System.Collections.Generic;
using Godot;
using IndustrialEmpire.Core;

namespace IndustrialEmpire.Game;

public enum VisualProposal
{
    TechnicalRealism = 0, // M1 Proposal A — Realismo Industrial Técnico
    StylizedDiorama = 1,  // M1 Proposal B — Diorama Industrial Estilizado
    AdaptiveHybrid = 2    // M1.1 Adaptive Industrial Realism (AIR) — Unified Hybrid Identity
}

public enum GraphicsQualityPreset
{
    Low = 0,
    Medium = 1,
    High = 2
}

/// <summary>
/// Shared, Art-Bible-calibrated PBR material library supporting Proposal A (Technical Realism)
/// and Proposal B (Stylized Industrial Diorama) over the exact same modular material slots.
/// </summary>
public sealed class PilotMaterialLibrary
{
    private readonly Dictionary<string, Texture2D?> _texCache = new();
    private readonly Dictionary<VisualProposal, Dictionary<string, StandardMaterial3D>> _palettes = new();
    private readonly Dictionary<EquipmentVisualLod, StandardMaterial3D> _lodDebugMaterials = new();

    public PilotMaterialLibrary()
    {
        _palettes[VisualProposal.TechnicalRealism] = BuildTechnicalRealismPalette();
        _palettes[VisualProposal.StylizedDiorama] = BuildStylizedDioramaPalette();
        _palettes[VisualProposal.AdaptiveHybrid] = BuildAdaptiveHybridPalette();

        _lodDebugMaterials[EquipmentVisualLod.Lod0Technical] = MakePbr(new Color("#3A7CA5"), 0.05f, 0.55f);
        _lodDebugMaterials[EquipmentVisualLod.Lod1Diorama] = MakePbr(new Color("#5A8F69"), 0.05f, 0.58f);
        _lodDebugMaterials[EquipmentVisualLod.Lod2Simplified] = MakePbr(new Color("#C89B46"), 0.05f, 0.62f);
        _lodDebugMaterials[EquipmentVisualLod.Lod3Aggregate] = MakePbr(new Color("#A95B45"), 0.05f, 0.68f);
    }

    public StandardMaterial3D GetLodDebugMaterial(EquipmentVisualLod lod) => _lodDebugMaterials[lod];

    public static Color GetOperationalStateTint(EquipmentOperationalState state) => state switch
    {
        EquipmentOperationalState.Running => Colors.White,
        EquipmentOperationalState.Standby => new Color(0.86f, 0.88f, 0.91f),
        EquipmentOperationalState.Maintenance => new Color(1.00f, 0.92f, 0.72f),
        EquipmentOperationalState.Faulted => new Color(1.00f, 0.70f, 0.64f),
        _ => Colors.White
    };

    public StandardMaterial3D GetMaterial(VisualProposal proposal, string slotName)
    {
        Dictionary<string, StandardMaterial3D> map = _palettes[proposal];
        return map.TryGetValue(slotName, out StandardMaterial3D? mat) ? mat : map["mat_steel_structural"];
    }

    public int GetMaterialCount(VisualProposal proposal) => _palettes[proposal].Count;

    public void ApplyToSubtree(Node root, VisualProposal proposal, string? signTextureOverride = null)
    {
        if (root is MeshInstance3D meshInstance && meshInstance.Mesh is not null)
        {
            int surfaceCount = meshInstance.Mesh.GetSurfaceCount();
            for (int i = 0; i < surfaceCount; i++)
            {
                Material? orig = meshInstance.Mesh.SurfaceGetMaterial(i);
                string slotName = orig?.ResourceName ?? string.Empty;
                if (string.IsNullOrEmpty(slotName))
                {
                    continue;
                }

                // Blender glTF exports may append .001 suffixes when merging
                int dotIdx = slotName.IndexOf('.');
                if (dotIdx > 0)
                {
                    slotName = slotName[..dotIdx];
                }

                if (slotName == "mat_sign_face" && !string.IsNullOrEmpty(signTextureOverride))
                {
                    meshInstance.SetSurfaceOverrideMaterial(i, GetMaterial(proposal, signTextureOverride));
                }
                else if (_palettes[proposal].TryGetValue(slotName, out StandardMaterial3D? replacement))
                {
                    meshInstance.SetSurfaceOverrideMaterial(i, replacement);
                }
            }
        }

        foreach (Node child in root.GetChildren())
        {
            ApplyToSubtree(child, proposal, signTextureOverride);
        }
    }

    private Texture2D? LoadTex(string resPath)
    {
        if (_texCache.TryGetValue(resPath, out Texture2D? cached))
        {
            return cached;
        }

        Texture2D? loaded = null;
        if (ResourceLoader.Exists(resPath))
        {
            loaded = ResourceLoader.Load<Texture2D>(resPath);
        }

        _texCache[resPath] = loaded;
        return loaded;
    }

    private StandardMaterial3D MakePbr(
        Color tint,
        float metallic,
        float roughness,
        string? albedoTex = null,
        string? normalTex = null,
        float normalScale = 0.45f,
        string? roughTex = null,
        string? aoTex = null,
        float uvScale = 1.0f,
        bool triplanar = false)
    {
        StandardMaterial3D mat = new()
        {
            AlbedoColor = tint,
            Metallic = metallic,
            Roughness = roughness,
            Uv1Scale = new Vector3(uvScale, uvScale, uvScale),
            // Blender procedural meshes carry authored world-scale box UVs (apply_box_uv);
            // avoid triplanar 3x fragment texture bandwidth overhead on integrated GPUs (OL-007).
            Uv1Triplanar = false,
            // Enables zero-draw-call operational state tinting via MultiMesh.SetInstanceColor (white = neutral).
            VertexColorUseAsAlbedo = true
        };

        if (!string.IsNullOrEmpty(albedoTex))
        {
            mat.AlbedoTexture = LoadTex(albedoTex);
        }

        if (!string.IsNullOrEmpty(normalTex))
        {
            Texture2D? nt = LoadTex(normalTex);
            if (nt is not null)
            {
                mat.NormalEnabled = true;
                mat.NormalTexture = nt;
                mat.NormalScale = normalScale;
            }
        }

        if (!string.IsNullOrEmpty(roughTex))
        {
            Texture2D? rt = LoadTex(roughTex);
            if (rt is not null)
            {
                mat.RoughnessTexture = rt;
            }
        }

        if (!string.IsNullOrEmpty(aoTex))
        {
            Texture2D? aot = LoadTex(aoTex);
            if (aot is not null)
            {
                mat.AOEnabled = true;
                mat.AOTexture = aot;
                mat.AOLightAffect = 0.45f;
            }
        }

        return mat;
    }

    private Dictionary<string, StandardMaterial3D> BuildTechnicalRealismPalette()
    {
        const string cc0 = "res://assets/textures/pbr_cc0";
        const string proc = "res://assets/textures/procedural";

        Dictionary<string, StandardMaterial3D> m = new()
        {
            // Industrial painted carbon steel: bright calibration tint over blue_metal_plate CC0 so blacks never crush!
            ["mat_painted_steel_primary"] = MakePbr(
                tint: new Color("#BFD6E6"),
                metallic: 0.06f,
                roughness: 0.68f,
                albedoTex: $"{cc0}/industrial_painted_steel_base/industrial_painted_steel_base_albedo.jpg",
                normalTex: $"{cc0}/industrial_painted_steel_base/industrial_painted_steel_base_normal.jpg",
                normalScale: 0.38f,
                roughTex: $"{proc}/industrial_wear_roughness_mask.png",
                aoTex: $"{cc0}/industrial_painted_steel_base/industrial_painted_steel_base_ao.jpg",
                uvScale: 0.55f,
                triplanar: true),

            // Secondary equipment enamel (muted industrial sage-green for electric motor stator)
            ["mat_painted_steel_secondary"] = MakePbr(
                tint: new Color("#64806C"),
                metallic: 0.06f,
                roughness: 0.62f,
                normalTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_normal.jpg",
                normalScale: 0.30f,
                roughTex: $"{proc}/industrial_wear_roughness_mask.png",
                uvScale: 0.9f,
                triplanar: true),

            // Structural dark carbon steel: calibrated tint over metal_plate_02 CC0 (preserves natural graphite #3D454B)
            ["mat_steel_structural"] = MakePbr(
                tint: new Color("#A8B2B8"),
                metallic: 0.68f,
                roughness: 0.58f,
                albedoTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_albedo.jpg",
                normalTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_normal.jpg",
                normalScale: 0.42f,
                roughTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_roughness.jpg",
                aoTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_ao.jpg",
                uvScale: 1.0f,
                triplanar: true),

            // Galvanized steel: bright neutral tint over corrugated_iron_02 CC0 so zinc stays bright & weathered
            ["mat_steel_galvanized"] = MakePbr(
                tint: new Color("#DCE2E5"),
                metallic: 0.74f,
                roughness: 0.48f,
                albedoTex: $"{cc0}/industrial_galvanized_metal/industrial_galvanized_metal_albedo.jpg",
                normalTex: $"{cc0}/industrial_galvanized_metal/industrial_galvanized_metal_normal.jpg",
                normalScale: 0.25f,
                roughTex: $"{cc0}/industrial_galvanized_metal/industrial_galvanized_metal_roughness.jpg",
                uvScale: 0.9f,
                triplanar: true),

            // Brushed stainless steel (bolts, valve stems, shafts, impulse tubing)
            ["mat_stainless_steel"] = MakePbr(
                tint: new Color("#CFD6DA"),
                metallic: 0.88f,
                roughness: 0.34f,
                normalTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_normal.jpg",
                normalScale: 0.18f,
                uvScale: 1.8f,
                triplanar: true),

            // Poured reinforced concrete (natural industrial concrete #B7B5AB, not over-darkened)
            ["mat_concrete"] = MakePbr(
                tint: new Color("#DDDAD0"),
                metallic: 0.0f,
                roughness: 0.90f,
                albedoTex: $"{cc0}/industrial_concrete_floor/industrial_concrete_floor_albedo.jpg",
                normalTex: $"{cc0}/industrial_concrete_floor/industrial_concrete_floor_normal.jpg",
                normalScale: 0.55f,
                roughTex: $"{cc0}/industrial_concrete_floor/industrial_concrete_floor_roughness.jpg",
                aoTex: $"{cc0}/industrial_concrete_floor/industrial_concrete_floor_ao.jpg",
                uvScale: 0.32f,
                triplanar: true),

            // Industrial EPDM rubber (gaskets, vibration isolators, door seals)
            ["mat_rubber_gasket"] = MakePbr(new Color("#222528"), 0.0f, 0.86f),

            // Functional safety ochre (handrails, coupling guard, bollards — desaturated natural enamel)
            ["mat_safety_accent"] = MakePbr(
                tint: new Color("#BE964C"),
                metallic: 0.05f,
                roughness: 0.56f,
                roughTex: $"{proc}/industrial_wear_roughness_mask.png",
                uvScale: 1.2f,
                triplanar: true),

            // Valve & auxiliary terracotta-oxide accent
            ["mat_valve_accent"] = MakePbr(
                tint: new Color("#8F5E48"),
                metallic: 0.08f,
                roughness: 0.56f,
                normalTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_normal.jpg",
                normalScale: 0.25f,
                roughTex: $"{proc}/industrial_wear_roughness_mask.png",
                uvScale: 1.4f,
                triplanar: true),

            // NEMA/IP65 cabinet enclosure light industrial gray
            ["mat_panel_enclosure"] = MakePbr(
                tint: new Color("#A6ABA8"),
                metallic: 0.10f,
                roughness: 0.56f,
                roughTex: $"{proc}/industrial_wear_roughness_mask.png",
                uvScale: 0.9f,
                triplanar: true),

            // Instrument glass bezel
            ["mat_glass_gauge"] = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.84f, 0.90f, 0.92f, 0.28f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                Metallic = 0.08f,
                Roughness = 0.12f
            },

            // Galvanized steel bar grating deck
            ["mat_grating_deck"] = MakePbr(
                tint: new Color("#AAB1B5"),
                metallic: 0.76f,
                roughness: 0.50f,
                albedoTex: $"{proc}/industrial_grating_albedo.png",
                normalTex: $"{proc}/industrial_grating_normal.png",
                normalScale: 0.85f,
                roughTex: $"{proc}/industrial_grating_roughness.png",
                uvScale: 2.2f),

            // Signage & gauge faces (crisp planar UVs)
            ["mat_sign_face"] = MakePbr(new Color("#FFFFFF"), 0.04f, 0.46f, albedoTex: $"{proc}/station_sign_est_vm_01.png"),
            ["mat_gauge_dial"] = MakePbr(new Color("#FFFFFF"), 0.02f, 0.42f, albedoTex: $"{proc}/pressure_gauge_dial.png"),

            // MCC HMI faceplate (subtle restrained self-illumination, zero neon bloom)
            ["mat_hmi_screen"] = new StandardMaterial3D
            {
                AlbedoColor = new Color("#FFFFFF"),
                AlbedoTexture = LoadTex($"{proc}/mcc_hmi_faceplate.png"),
                EmissionEnabled = true,
                EmissionTexture = LoadTex($"{proc}/mcc_hmi_faceplate.png"),
                EmissionEnergyMultiplier = 0.35f,
                Roughness = 0.28f,
                Metallic = 0.02f
            },

            // Industrial yard asphalt paving (CC0 Poly Haven)
            ["mat_yard_asphalt"] = MakePbr(
                tint: new Color("#7C7F80"),
                metallic: 0.0f,
                roughness: 0.92f,
                albedoTex: $"{cc0}/industrial_yard_asphalt/industrial_yard_asphalt_albedo.jpg",
                normalTex: $"{cc0}/industrial_yard_asphalt/industrial_yard_asphalt_normal.jpg",
                normalScale: 0.72f,
                roughTex: $"{cc0}/industrial_yard_asphalt/industrial_yard_asphalt_roughness.jpg",
                aoTex: $"{cc0}/industrial_yard_asphalt/industrial_yard_asphalt_ao.jpg",
                uvScale: 6.0f),

            // Subtle dry meridian earth/gravel outside the asphalt yard
            ["mat_yard_terrain"] = MakePbr(
                tint: new Color("#7D796C"),
                metallic: 0.0f,
                roughness: 0.96f,
                albedoTex: $"{cc0}/industrial_concrete_wall/industrial_concrete_wall_albedo.jpg",
                normalTex: $"{cc0}/industrial_concrete_wall/industrial_concrete_wall_normal.jpg",
                normalScale: 0.45f,
                uvScale: 10.0f)
        };

        return m;
    }

    private Dictionary<string, StandardMaterial3D> BuildStylizedDioramaPalette()
    {
        const string cc0 = "res://assets/textures/pbr_cc0";
        const string proc = "res://assets/textures/procedural";

        // Proposal B — Diorama Industrial Estilizado:
        // Intentionally calmer micro-frequency surface noise, clearer architectural value separation
        // between concrete/steel/painted-process families, warm-cool diorama harmony without cartoon saturation.
        Dictionary<string, StandardMaterial3D> m = new()
        {
            ["mat_painted_steel_primary"] = MakePbr(
                tint: new Color("#3A667B"),
                metallic: 0.05f,
                roughness: 0.58f,
                normalTex: $"{cc0}/industrial_painted_steel_base/industrial_painted_steel_base_normal.jpg",
                normalScale: 0.14f,
                roughTex: $"{proc}/industrial_wear_roughness_mask.png",
                uvScale: 0.45f,
                triplanar: true),

            ["mat_painted_steel_secondary"] = MakePbr(
                tint: new Color("#5B7B65"),
                metallic: 0.05f,
                roughness: 0.58f,
                normalTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_normal.jpg",
                normalScale: 0.12f,
                uvScale: 0.6f,
                triplanar: true),

            ["mat_steel_structural"] = MakePbr(
                tint: new Color("#3E464D"),
                metallic: 0.64f,
                roughness: 0.54f,
                normalTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_normal.jpg",
                normalScale: 0.18f,
                uvScale: 0.8f,
                triplanar: true),

            ["mat_steel_galvanized"] = MakePbr(
                tint: new Color("#A8B0B2"),
                metallic: 0.72f,
                roughness: 0.46f,
                normalTex: $"{cc0}/industrial_galvanized_metal/industrial_galvanized_metal_normal.jpg",
                normalScale: 0.14f,
                uvScale: 0.8f,
                triplanar: true),

            ["mat_stainless_steel"] = MakePbr(
                tint: new Color("#CCD3D6"),
                metallic: 0.85f,
                roughness: 0.34f),

            ["mat_concrete"] = MakePbr(
                tint: new Color("#C8C4B8"),
                metallic: 0.0f,
                roughness: 0.88f,
                albedoTex: $"{cc0}/industrial_concrete_floor/industrial_concrete_floor_albedo.jpg",
                normalTex: $"{cc0}/industrial_concrete_floor/industrial_concrete_floor_normal.jpg",
                normalScale: 0.24f,
                uvScale: 0.28f,
                triplanar: true),

            ["mat_rubber_gasket"] = MakePbr(new Color("#292D31"), 0.0f, 0.84f),

            ["mat_safety_accent"] = MakePbr(
                tint: new Color("#CA9E50"),
                metallic: 0.04f,
                roughness: 0.54f),

            ["mat_valve_accent"] = MakePbr(
                tint: new Color("#A16A4F"),
                metallic: 0.06f,
                roughness: 0.54f),

            ["mat_panel_enclosure"] = MakePbr(
                tint: new Color("#C0C4BE"),
                metallic: 0.06f,
                roughness: 0.54f),

            ["mat_glass_gauge"] = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.86f, 0.92f, 0.94f, 0.26f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                Metallic = 0.06f,
                Roughness = 0.14f
            },

            ["mat_grating_deck"] = MakePbr(
                tint: new Color("#B4BCC0"),
                metallic: 0.68f,
                roughness: 0.50f,
                albedoTex: $"{proc}/industrial_grating_albedo.png",
                normalTex: $"{proc}/industrial_grating_normal.png",
                normalScale: 0.55f,
                roughTex: $"{proc}/industrial_grating_roughness.png",
                uvScale: 2.2f),

            ["mat_sign_face"] = MakePbr(new Color("#FFFFFF"), 0.03f, 0.44f, albedoTex: $"{proc}/station_sign_est_vm_01.png"),
            ["mat_gauge_dial"] = MakePbr(new Color("#FFFFFF"), 0.02f, 0.42f, albedoTex: $"{proc}/pressure_gauge_dial.png"),

            ["mat_hmi_screen"] = new StandardMaterial3D
            {
                AlbedoColor = new Color("#FFFFFF"),
                AlbedoTexture = LoadTex($"{proc}/mcc_hmi_faceplate.png"),
                EmissionEnabled = true,
                EmissionTexture = LoadTex($"{proc}/mcc_hmi_faceplate.png"),
                EmissionEnergyMultiplier = 0.42f,
                Roughness = 0.26f,
                Metallic = 0.02f
            },

            ["mat_yard_asphalt"] = MakePbr(
                tint: new Color("#8A8E8F"),
                metallic: 0.0f,
                roughness: 0.90f,
                albedoTex: $"{cc0}/industrial_yard_asphalt/industrial_yard_asphalt_albedo.jpg",
                normalTex: $"{cc0}/industrial_yard_asphalt/industrial_yard_asphalt_normal.jpg",
                normalScale: 0.30f,
                uvScale: 5.5f),

            ["mat_yard_terrain"] = MakePbr(
                tint: new Color("#8A877B"),
                metallic: 0.0f,
                roughness: 0.95f,
                albedoTex: $"{cc0}/industrial_concrete_wall/industrial_concrete_wall_albedo.jpg",
                normalTex: $"{cc0}/industrial_concrete_wall/industrial_concrete_wall_normal.jpg",
                normalScale: 0.24f,
                uvScale: 12.0f)
        };

        return m;
    }

    /// <summary>
    /// Unified Adaptive Industrial Realism (AIR) palette shared identically across LOD 0, 1, 2, and 3.
    /// Marries Proposal A's tactile CC0 PBR wear/micro-detail with Proposal B's crisp isometric legibility.
    /// </summary>
    private Dictionary<string, StandardMaterial3D> BuildAdaptiveHybridPalette()
    {
        const string cc0 = "res://assets/textures/pbr_cc0";
        const string proc = "res://assets/textures/procedural";

        return new Dictionary<string, StandardMaterial3D>
        {
            ["mat_painted_steel_primary"] = MakePbr(
                tint: new Color("#CDE3F0"),
                metallic: 0.06f,
                roughness: 0.62f,
                albedoTex: $"{cc0}/industrial_painted_steel_base/industrial_painted_steel_base_albedo.jpg",
                normalTex: $"{cc0}/industrial_painted_steel_base/industrial_painted_steel_base_normal.jpg",
                normalScale: 0.26f,
                roughTex: $"{proc}/industrial_wear_roughness_mask.png",
                aoTex: $"{cc0}/industrial_painted_steel_base/industrial_painted_steel_base_ao.jpg",
                uvScale: 0.50f),

            ["mat_painted_steel_secondary"] = MakePbr(
                tint: new Color("#5E7D68"),
                metallic: 0.06f,
                roughness: 0.60f,
                normalTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_normal.jpg",
                normalScale: 0.22f,
                roughTex: $"{proc}/industrial_wear_roughness_mask.png",
                uvScale: 0.75f),

            ["mat_steel_structural"] = MakePbr(
                tint: new Color("#B4BEC4"),
                metallic: 0.66f,
                roughness: 0.56f,
                albedoTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_albedo.jpg",
                normalTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_normal.jpg",
                normalScale: 0.30f,
                roughTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_roughness.jpg",
                uvScale: 0.90f),

            ["mat_steel_galvanized"] = MakePbr(
                tint: new Color("#E0E6E8"),
                metallic: 0.74f,
                roughness: 0.46f,
                albedoTex: $"{cc0}/industrial_galvanized_metal/industrial_galvanized_metal_albedo.jpg",
                normalTex: $"{cc0}/industrial_galvanized_metal/industrial_galvanized_metal_normal.jpg",
                normalScale: 0.20f,
                roughTex: $"{cc0}/industrial_galvanized_metal/industrial_galvanized_metal_roughness.jpg",
                uvScale: 0.85f),

            ["mat_stainless_steel"] = MakePbr(
                tint: new Color("#CFD6DA"),
                metallic: 0.86f,
                roughness: 0.34f,
                normalTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_normal.jpg",
                normalScale: 0.14f,
                uvScale: 1.5f),

            ["mat_concrete"] = MakePbr(
                tint: new Color("#E2DFD5"),
                metallic: 0.0f,
                roughness: 0.88f,
                albedoTex: $"{cc0}/industrial_concrete_floor/industrial_concrete_floor_albedo.jpg",
                normalTex: $"{cc0}/industrial_concrete_floor/industrial_concrete_floor_normal.jpg",
                normalScale: 0.38f,
                roughTex: $"{cc0}/industrial_concrete_floor/industrial_concrete_floor_roughness.jpg",
                aoTex: $"{cc0}/industrial_concrete_floor/industrial_concrete_floor_ao.jpg",
                uvScale: 0.30f),

            ["mat_rubber_gasket"] = MakePbr(new Color("#25292D"), 0.0f, 0.84f),

            ["mat_safety_accent"] = MakePbr(
                tint: new Color("#C49B4E"),
                metallic: 0.05f,
                roughness: 0.54f,
                roughTex: $"{proc}/industrial_wear_roughness_mask.png",
                uvScale: 1.0f),

            ["mat_valve_accent"] = MakePbr(
                tint: new Color("#98644B"),
                metallic: 0.07f,
                roughness: 0.55f,
                normalTex: $"{cc0}/industrial_steel_plate/industrial_steel_plate_normal.jpg",
                normalScale: 0.18f,
                uvScale: 1.2f),

            ["mat_panel_enclosure"] = MakePbr(
                tint: new Color("#B4B9B5"),
                metallic: 0.08f,
                roughness: 0.54f,
                roughTex: $"{proc}/industrial_wear_roughness_mask.png",
                uvScale: 0.85f),

            ["mat_glass_gauge"] = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.85f, 0.91f, 0.93f, 0.27f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                Metallic = 0.07f,
                Roughness = 0.13f
            },

            ["mat_grating_deck"] = MakePbr(
                tint: new Color("#B0B8BC"),
                metallic: 0.72f,
                roughness: 0.50f,
                albedoTex: $"{proc}/industrial_grating_albedo.png",
                normalTex: $"{proc}/industrial_grating_normal.png",
                normalScale: 0.68f,
                roughTex: $"{proc}/industrial_grating_roughness.png",
                uvScale: 2.2f),

            ["mat_sign_face"] = MakePbr(new Color("#FFFFFF"), 0.04f, 0.45f, albedoTex: $"{proc}/station_sign_est_vm_01.png"),
            ["mat_gauge_dial"] = MakePbr(new Color("#FFFFFF"), 0.02f, 0.42f, albedoTex: $"{proc}/pressure_gauge_dial.png"),

            ["mat_hmi_screen"] = new StandardMaterial3D
            {
                AlbedoColor = new Color("#FFFFFF"),
                AlbedoTexture = LoadTex($"{proc}/mcc_hmi_faceplate.png"),
                EmissionEnabled = true,
                EmissionTexture = LoadTex($"{proc}/mcc_hmi_faceplate.png"),
                EmissionEnergyMultiplier = 0.38f,
                Roughness = 0.27f,
                Metallic = 0.02f
            },

            ["mat_yard_asphalt"] = MakePbr(
                tint: new Color("#84888A"),
                metallic: 0.0f,
                roughness: 0.91f,
                albedoTex: $"{cc0}/industrial_yard_asphalt/industrial_yard_asphalt_albedo.jpg",
                normalTex: $"{cc0}/industrial_yard_asphalt/industrial_yard_asphalt_normal.jpg",
                normalScale: 0.48f,
                roughTex: $"{cc0}/industrial_yard_asphalt/industrial_yard_asphalt_roughness.jpg",
                uvScale: 6.0f),

            ["mat_yard_terrain"] = MakePbr(
                tint: new Color("#838073"),
                metallic: 0.0f,
                roughness: 0.96f,
                albedoTex: $"{cc0}/industrial_concrete_wall/industrial_concrete_wall_albedo.jpg",
                normalTex: $"{cc0}/industrial_concrete_wall/industrial_concrete_wall_normal.jpg",
                normalScale: 0.32f,
                uvScale: 18.0f)
        };
    }
}
