# Material Library — M1 Art & Technology Pilot (`0.2.0`)

Operational PBR specification implementing `docs/art/ART_BIBLE.md` inside `src/IndustrialEmpire.Game/scripts/PilotMaterialLibrary.cs`. Both visual proposals share the exact same **17 canonical material slots** to minimize draw calls and prevent asset-ecosystem duplication.

## Core PBR Calibration Rules
1. **Painted metal is dielectric (`metallic = 0.04–0.08`), not raw metal (`1.0`).** Roughness stays in `0.54–0.68` modulated by `industrial_wear_roughness_mask.png` to prevent plastic glare.
2. **Avoid double-darkening textures:** When applying `AlbedoTexture` from dark real-world scans (`blue_metal_plate`, `metal_plate_02`, `corrugated_iron_02`), `AlbedoColor` acts as a bright neutral calibration tint (`#A8B2B8`–`#DCE2E5`), never a second dark color multiply (see `OL-006`).
3. **Texture budget (M1):** 1K JPG for CC0 PBR maps (`albedo`, `normal`, `roughness`, `ao`), 512–1024 px deterministic PNG for procedural grating, wear mask, Bourdon gauge dial, MCC HMI, and `EST-VM-01` signage. Zero 4K bloat on 8 GB / Intel Iris Xe hardware.

## Shared Material Matrix (Proposal A vs Proposal B)

| Slot | Role | Proposal A — Realismo Técnico | Proposal B — Diorama Estilizado |
|---|---|---|---|
| `mat_painted_steel_primary` | Tanks, pump volute, pipes | CC0 `blue_metal_plate` + wear mask (`#BFD6E6`, R `0.68`, M `0.06`, N `0.38`) | Calmer industrial petrol-blue (`#3A667B`, R `0.58`, M `0.05`, N `0.14`) |
| `mat_painted_steel_secondary` | TEFC electric motor stator | Muted sage enamel (`#64806C`, R `0.62`, M `0.06`, N `0.30`) | Clean pine-green (`#5B7B65`, R `0.58`, M `0.05`, N `0.12`) |
| `mat_steel_structural` | Flanges, skids, beams, frames | CC0 `metal_plate_02` (`#A8B2B8`, R `0.58`, M `0.68`, N `0.42`) | Crisp slate-graphite (`#3E464D`, R `0.54`, M `0.64`, N `0.18`) |
| `mat_steel_galvanized` | Ladders, cages, supports, masts, fence | CC0 `corrugated_iron_02` (`#DCE2E5`, R `0.48`, M `0.74`, N `0.25`) | Clean brushed zinc (`#A8B0B2`, R `0.46`, M `0.72`, N `0.14`) |
| `mat_stainless_steel` | Bolts, stems, shafts, impulse tubes | Brushed stainless (`#CFD6DA`, R `0.34`, M `0.88`) | Clean stainless (`#CCD3D6`, R `0.34`, M `0.85`) |
| `mat_concrete` | Containment bund, curbs, plinths | CC0 `concrete_floor_02` (`#DDDAD0`, R `0.90`, N `0.55`) | Warm architectural concrete (`#C8C4B8`, R `0.88`, N `0.24`) |
| `mat_rubber_gasket` | Flanges, isolators, door seals | Matte EPDM (`#222528`, R `0.86`, M `0.00`) | Matte EPDM (`#292D31`, R `0.84`, M `0.00`) |
| `mat_safety_accent` | Handrails, coupling guard, bollards | Weathered ochre (`#BE964C`, R `0.56`, M `0.05`) | Crisp warm ochre (`#CA9E50`, R `0.54`, M `0.04`) |
| `mat_valve_accent` | Gate valve bodies, actuators | Oxide terracotta (`#8F5E48`, R `0.56`, M `0.08`) | Clean copper-terracotta (`#A16A4F`, R `0.54`, M `0.06`) |
| `mat_panel_enclosure` | MCC cabinet & tank gauge backing | Weathered NEMA gray (`#A6ABA8`, R `0.56`, M `0.10`) | Clean warm gray (`#C0C4BE`, R `0.54`, M `0.06`) |
| `mat_grating_deck` | Catwalk deck, treads, floor drain | Procedural bar grating (`#AAB1B5`, R `0.50`, M `0.76`, N `0.85`) | Procedural bar grating (`#B4BCC0`, R `0.50`, M `0.68`, N `0.55`) |
| `mat_glass_gauge` | Instrument bezel glass | Alpha glass (`0.28` alpha, R `0.12`) | Alpha glass (`0.26` alpha, R `0.14`) |
| `mat_sign_face` / `mat_gauge_dial` | Enamel signage & Bourdon dial | Deterministic PNG (`EST-VM-01`, `0–10 BAR`) | Deterministic PNG (`EST-VM-01`, `0–10 BAR`) |
| `mat_hmi_screen` | MCC local HMI display | Procedural HMI PNG (restrained emission `0.35`, no bloom) | Procedural HMI PNG (restrained emission `0.42`, no bloom) |
| `mat_yard_asphalt` / `mat_yard_terrain` | Yard apron & surrounding ground | CC0 `asphalt_02` + `concrete_wall_006` earth (`#7D796C`) | Calmer `asphalt_02` + warm earth (`#8A877B`) |

---

## M1.1 (`0.2.1`) — Adaptive Industrial Realism (AIR) Unified Material Profile
Implemented as `VisualProposal.AdaptiveHybrid` inside `src/IndustrialEmpire.Game/scripts/PilotMaterialLibrary.cs`:
1. **Single coherent palette across LOD 0–3:** Blends Proposal A's tactile PBR textures (calibrated CC0 `blue_metal_plate`, `metal_plate_02`, `corrugated_iron_02`, `concrete_floor_02`, `asphalt_02`, procedural bar grating and wear mask) with Proposal B's cleaner albedo legibility (`#C6DBE8` primary steel, `#64826E` secondary motor green, `#B0B8BE` structural steel, `#DAE0E3` galvanized, `#D8D5CB` concrete, `#C59B4E` safety ochre, `#99644C` valve terracotta).
2. **Zero-pop LOD transitions:** Because LOD 0 (`technical`), LOD 1 (`diorama`), LOD 2 (`lod2`), and LOD 3 (`lod3`) all reference the exact same 17 unified AIR material slots, switching geometric detail never shifts hue, saturation, or specular response.
3. **Zero-draw-call operational state tinting (`MultiMesh`):** Every shared AIR material sets `VertexColorUseAsAlbedo = true`, enabling `MultiMesh.SetInstanceColor` to tint individual equipments subtly by `EquipmentOperationalState` (`Standby`, `Running`, `Faulted`, `Maintenance`) without duplicating materials or splitting draw batches.
4. **LOD Debug Overlay Materials:** `GetLodDebugMaterial(EquipmentVisualLod)` provides four muted diagnostic shades (`LOD0` blue `#2C699A`, `LOD1` green `#488B49`, `LOD2` amber `#C99738`, `LOD3` terracotta `#B55239`) toggleable from the Diagnostics panel without mutating equipment state.
