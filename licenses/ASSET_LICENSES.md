# Asset Licenses — Industrial Empire (M1 Art & Technology Pilot `0.2.0`)

**Status (M1 Candidate):** `47` candidate assets registered in `assets/ASSET_REGISTRY.json` (`m1_human_pilot_approved = false`). Zero assets have unknown provenance, zero assets are marked `approved` prior to human review, and zero AI-generated meshes/textures are included.

## Policy
1. Every external, procedural, or original visual asset is registered in `assets/ASSET_REGISTRY.json` (canonical 24-field schema) with SHA-256 hash before runtime use.
2. External textures incorporated in M1 are strictly **CC0-1.0 (Public Domain)** from **Poly Haven** (`https://polyhaven.com/license`), verified via public API metadata and recorded in `art-source/references/polyhaven_cc0_manifest.json`.
3. All 3D meshes (`36` GLBs + `18` `.blend` sources) and procedural 2D maps (`5` families: bar grating, wear roughness mask, `EST-VM-01` station sign, `0–10 BAR` pressure gauge dial, MCC HMI faceplate) are **original project procedural outputs** (not subject to Blender's GPL-3.0 tooling license).
4. Re-verify upstream CC0 terms prior to commercial Steam release.

## Registered External CC0 Assets (Poly Haven)
| Asset ID | Poly Haven Source | License | Commercial Verified | Maps (1K JPG) | Review Status |
|---|---|---|---|---|---|
| `tex.cc0.ph.industrial_concrete_floor` | `https://polyhaven.com/a/concrete_floor_02` | `CC0-1.0` | Yes | Albedo, Normal, Roughness, AO | `candidate` |
| `tex.cc0.ph.industrial_concrete_wall` | `https://polyhaven.com/a/concrete_wall_006` | `CC0-1.0` | Yes | Albedo, Normal, Roughness, AO | `candidate` |
| `tex.cc0.ph.industrial_steel_plate` | `https://polyhaven.com/a/metal_plate_02` | `CC0-1.0` | Yes | Albedo, Normal, Roughness, AO | `candidate` |
| `tex.cc0.ph.industrial_painted_steel_base` | `https://polyhaven.com/a/blue_metal_plate` | `CC0-1.0` | Yes | Albedo, Normal, Roughness, AO | `candidate` |
| `tex.cc0.ph.industrial_yard_asphalt` | `https://polyhaven.com/a/asphalt_02` | `CC0-1.0` | Yes | Albedo, Normal, Roughness, AO | `candidate` |
| `tex.cc0.ph.industrial_galvanized_metal` | `https://polyhaven.com/a/corrugated_iron_02` | `CC0-1.0` | Yes | Albedo, Normal, Roughness, AO | `candidate` |

## Registered Original Procedural Families
- **Procedural Textures (`5` families):** `tex.proc.industrial_grating`, `tex.proc.industrial_wear_mask`, `tex.proc.station_sign_est_vm_01`, `tex.proc.pressure_gauge_dial`, `tex.proc.mcc_hmi_faceplate` (`PROPRIETARY-ORIGINAL`, script `tools/asset_pipeline/generate_procedural_textures.py`).
- **Procedural 3D Models (`36` GLBs = `18` modular families × `technical` & `diorama` profiles):** `mesh.proc.{technical|diorama}.*` (`PROPRIETARY-ORIGINAL`, script `art-source/procedural/build_station_kit.py`, Blender 4.5.9 LTS).
