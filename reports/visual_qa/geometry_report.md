# M1 Geometry, Material & Optimization Audit Report

Generated deterministically from `art-source/procedural/generated_meshes_manifest.json`.

| Asset Name | Family | Tech Tris | Diorama Tris | Reduction | Tech KB | Diorama KB | Material Slots |
|---|---|---:|---:|---:|---:|---:|---:|
| `catwalk_platform_module` | structures | 660 | 636 | +3.6% | 49 | 47 | 14 |
| `containment_bund_pad` | civil | 380 | 332 | +12.6% | 25 | 21 | 14 |
| `electrical_panel_mcc` | electrical | 692 | 656 | +5.2% | 46 | 44 | 14 |
| `industrial_signage_stand` | signage | 168 | 136 | +19.0% | 12 | 12 | 14 |
| `instrument_pressure_gauge` | instrumentation | 288 | 224 | +22.2% | 19 | 17 | 14 |
| `perimeter_fence_3m` | environment | 264 | 192 | +27.3% | 21 | 16 | 14 |
| `pipe_elbow_90_dn150` | piping | 1,208 | 432 | +64.2% | 54 | 20 | 14 |
| `pipe_spool_1m` | piping | 852 | 308 | +63.8% | 46 | 17 | 14 |
| `pipe_spool_2m` | piping | 852 | 308 | +63.8% | 46 | 17 | 14 |
| `pipe_support_saddle` | supports | 268 | 164 | +38.8% | 19 | 13 | 14 |
| `pipe_tee_dn150` | piping | 1,300 | 484 | +62.8% | 68 | 25 | 14 |
| `pump_centrifugal_skid` | rotating_equipment | 2,552 | 1,440 | +43.6% | 140 | 83 | 14 |
| `scale_figure_175cm` | reference | 532 | 532 | +0.0% | 26 | 26 | 14 |
| `tank_vertical_20m3` | storage | 5,376 | 2,572 | +52.2% | 288 | 147 | 14 |
| `valve_check_dn150` | valves | 1,296 | 520 | +59.9% | 66 | 26 | 14 |
| `valve_gate_dn150` | valves | 1,400 | 744 | +46.9% | 80 | 45 | 14 |
| `yard_bollard` | environment | 240 | 144 | +40.0% | 12 | 8 | 14 |
| `yard_light_pole` | environment | 232 | 208 | +10.3% | 16 | 16 | 14 |
| **TOTAL (18 modular assets)** | **all** | **18,560** | **10,032** | **+45.9%** | **1033 KB** | **600 KB** | **14 shared slots** |

## Key Optimization Observations
- Proposal B (`diorama`) reduces modular library triangle budget by **45.9%** (`18,560` -> `10,032` tris) while keeping identical engineering ports and silhouette legibility.
- All 36 GLB assets share the exact same 14 canonical material slots (17 runtime `StandardMaterial3D` instances total including yard asphalt, terrain, and gauge dial override).
- Every GLB is lightweight (`8 KB` to `265 KB`), Y-up, meters-scale, with preserved editable `.blend` sources under `art-source/blender/pilot_station/technical/`.
