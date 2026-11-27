# Hybrid Visual LOD & Scalability Architecture — Adaptive Industrial Realism (`0.2.1`)

## 1. Purpose & Architectural Principles
This document specifies the M1.1 (`0.2.1`) rendering, LOD, equipment-representation separation, and progressive scalability architecture supporting **Adaptive Industrial Realism (AIR)** (`DEC-014`, `ADR-004`).

1. **Single Artistic Identity Across Scales:** AIR combines the technical close-up craft of M1 Proposal A (`technical`) with the cleaner operational legibility of M1 Proposal B (`diorama`) and lightweight silhouette-preserving proxies (`lod2`, `lod3`), all sharing the **same 17 calibrated PBR material slots** (`PilotMaterialLibrary.cs` -> `VisualProposal.AdaptiveHybrid`).
2. **Strict Separation of Equipment State vs Visual Representation:**
   - **Pure `.NET 8` Domain (`src/IndustrialEmpire.Core/EquipmentDomain.cs`):** `EquipmentEntity` owns persistent `StableId`, `CatalogId`, `SectorId`, `UnitCode`, `SpatialTransform`, `ConnectionPortDefinition[]`, `EquipmentOperationalState` (`Standby`, `Running`, `Faulted`, `Maintenance`), `StateRevision`, and `LoadFactor` with zero Godot or rendering references.
   - **Godot Presentation (`src/IndustrialEmpire.Game/scripts/HybridWorldRenderer.cs`):** Reads domain entities read-only, selects visual LOD (`LOD 0`–`LOD 3`), renders instanced or detailed nodes, and maps operational states into subtle visual cues without owning or mutating domain state.
3. **Explicit Distinction — Visual LOD vs Future Simulation Fidelity Layers (`L0–L3`):**
   - **Visual LOD (`EquipmentVisualLod`: `LOD 0`–`LOD 3`)** governs *only* geometric mesh density, node vs `MultiMesh` batching, and shadow casting on the client renderer. Changing visual LOD NEVER alters simulation state, IDs, connection ports, or physics.
   - **Future Simulation Layers (`L0–L3` in `TECHNICAL_ARCHITECTURE.md`)** belong to future milestones (`M2+`) and will govern physical/economic solver fidelity and scheduling (e.g., active hydraulic plant vs off-screen regional company aggregation). Visual LOD and Simulation Layers are orthogonal and must never be conflated.

---

## 2. Visual LOD Specification (LOD 0 – LOD 3)

| Visual LOD | Source Asset Profile | Rendering Mechanism | Shadow Casting | Primary Role | Triangle Range (Tank / Pump / Valve) |
|---|---|---|---|---|---|
| **LOD 0** (`Lod0Technical`) | M1 `technical/*.glb` (reused untouched) | Detailed animated `Node3D` (capped at `MaxSimultaneousLod0Nodes = 40`, selected prioritized) | Enabled (Low/Med/High) | Close-up technical inspection: bolts, flanges, motor cooling fins, Bourdon dials, signage | `2,200` / `2,040` / `1,350` |
| **LOD 1** (`Lod1Diorama`) | M1 `diorama/*.glb` (reused untouched) | Sector-batched `MultiMeshInstance3D` | Enabled (Med/High) | Intermediate operational view: clear silhouettes, clean shading, zero draw-call bloat | `1,300` / `1,180` / `780` |
| **LOD 2** (`Lod2PlantProxy`) | M1.1 `lod2/*.glb` (`build_lod_proxies.py`) | Sector-batched `MultiMeshInstance3D` | Enabled (Med/High) | Plant & multi-sector view: hollow perimeter handrails, crisp tank/skid massing | `408` / `188` / `60` |
| **LOD 3** (`Lod3Aggregate`) | M1.1 `lod3/*.glb` (`build_lod_proxies.py`) | Sector-batched `MultiMeshInstance3D` | Disabled (`CastShadow = Off`) | Complex overview (`500–2,500` eq): silhouette-true minimal hulls, zero distant shadow cost | `152` / `72` / `32` |

### Evaluator Rules (`AdaptiveLodEvaluator` in `EquipmentDomain.cs`)
- **Dual Metric:** Combines Euclidean camera distance with projected screen-height fraction (`projectedHeight = boundingRadius / (distance * tan(fov/2))`).
- **Quality Bias Separation:** Global quality presets (`Low = 0.72×`, `Medium = 1.00×`, `High = 1.35×`) bias LOD transition thresholds cleanly without altering AIR color/material identity.
- **Anti-Thrash Hysteresis (`±15%`):** Promoting or demoting an equipment across a threshold requires crossing the hysteresis margin (`0.85×` to promote, `1.15×` to demote), eliminating visual popping and per-frame LOD oscillation during camera orbit/pan.
- **Base Thresholds (tuned after Pass 1 Visual QA):** `Lod0MaxDistance = 18.0 m`, `Lod1MaxDistance = 54.0 m`, `Lod2MaxDistance = 112.0 m`.
- **Selection Boost:** Currently selected equipment receives a distance boost (`1.6×`) and priority slot inside the `LOD 0` detailed node pool.

---

## 3. Spatial Sector Batching, Analytical Selection & Simultaneous State Updates
1. **Sector-Clustered `MultiMeshInstance3D`:** Equipments in `LOD 1–3` and infrastructure props are partitioned by `(SectorId, MeshCatalogKey, LodTier)` so Godot's frustum culling discards entire off-screen industrial sectors in O(sectors) without creating thousands of individual `Node3D`s.
2. **Analytical Raycast Selection (`PickEquipment`):** Selection casts a ray against each `EquipmentEntity`'s analytical bounding sphere/box in C# across all `2,500` equipments (`< 0.1 ms`), eliminating 2,500+ Jolt/Godot physics `StaticBody3D` colliders from the scene tree.
3. **Zero-Draw-Call Operational State Updates (`SimultaneousEquipmentStateDriver` + `SyncOperationalStatesToVisuals`):**
   - Domain state mutations advance `EquipmentEntity.StateRevision` deterministically in `IndustrialEmpire.Application`.
   - The renderer compares dirty revisions and updates `MultiMesh.SetInstanceColor(index, tint)` (enabled via `VertexColorUseAsAlbedo = true` on shared AIR materials) or LOD 0 indicator accents without duplicating materials or splitting batches.
   - **Measured Cost on Reference Hardware (`i5-1135G7 / Intel Iris Xe`):** Updating **100% of 500 equipments (`S3`) every tick** takes `0.267 ms` (domain driver) + `0.800 ms` (visual sync) with **0 FPS drop** (`31.5 FPS` vs `31.0 FPS` idle). Updating **25% of 2,500 equipments (`S5`)** takes `1.574 ms` visual sync.

---

## 4. Measured Initial Scalability Budgets (Reference Hardware: Intel Iris Xe / 8 GB RAM)

| Scenario | Identifiable Equipments | Sectors | Recommended Preset (Intel Iris Xe) | Measured Sustained FPS (`forward_plus`) | Draw Calls | Triangles | Peak RAM / VRAM |
|---|---:|---:|---|---:|---:|---:|---|
| **M1 Pilot** | `10` | `1` | `1600×900 Medium` | `36–57 FPS` (M1 baseline) | `~51` | `~29k` | `~60 / ~195 MB` |
| **S1 (Unit)** | `25` | `1` | `1600×900 Medium` | `30.7 FPS` (`3×60s`, P95 `35.6 ms`) | `85` | `35.5k` | `62 / 201 MB` |
| **S2 (Small Plant)** | `100` | `2` | `1280×720 Medium` / `900p Med` | `34.1 FPS` (720p) / `26.4 FPS` (900p `3×60s`) | `168–171` | `93k–98k` | `65–71 / 185–201 MB` |
| **S3 (Medium Complex)** | `500` | `6` | `1280×720 Medium` / `900p Low` | `31.0 FPS` (`3×60s`, P95 `34.7 ms`) / `30.0 FPS` (900p Low) | `184–226` | `60k–78k` | `69–83 / 187–191 MB` |
| **S4 (Large Complex)** | `1,000` | `12` | `1280×720 Medium` / `900p Low` | `29.5 FPS` (720p Med) / `28.9 FPS` (900p Low) | `327–354` | `99k–116k` | `76–84 / 187–191 MB` |
| **S5 (Extreme Stress)** | `2,500` | `25` | `1280×720 Low` (iGPU limit) | `27.5 FPS` (`med 28.0`, P95 `40.9 ms`) | `511` | `206.1k` | `71 / 180 MB` |

> **Honest Hardware Limit:** On integrated Intel Iris Xe (shared LPDDR4X memory bandwidth), `1920×1080 Medium` (`17.8 FPS` on S3) and `1600×900 High` (`11.9 FPS` with SSAO + MSAA 2×) remain discrete-GPU tiers. `720p Medium` / `900p Low` deliver near-30 FPS scalability all the way up to `1,000` identifiable equipments (`S4`) with `< 85 MB` RAM and `< 205 MB` VRAM.
