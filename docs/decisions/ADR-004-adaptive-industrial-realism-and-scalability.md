# ADR-004 — Adaptive Industrial Realism (AIR), Visual LOD 0–3, and MultiMesh Sector Scalability

- **Status:** Accepted (Technical M1.1 Implementation) — **Concrete Visual Evaluation Pending Human Approval** (`m1_human_pilot_approved = false`)
- **Date:** 2026-11-27
- **Author:** Google Antigravity (Gemini 4 Neon, High)
- **Supersedes / Extends:** Extends `ADR-003` (`forward_plus` primary PC renderer); implements conceptual direction `DEC-014`.

## Context
Following positive human evaluation of both M1 proposals (**Proposal A — Technical Realism** and **Proposal B — Stylized Diorama**), the founder approved combining them into a single adaptive artistic direction (**Adaptive Industrial Realism — AIR**) and authorized intermediate milestone **M1.1 (`0.2.1`)** to prove that Industrial Empire can preserve close-up technical visual quality while scaling smoothly to large multi-sector industrial complexes (`25` to `2,500` identifiable equipments) on the reference integrated GPU (`Intel Core i5-1135G7 / Intel Iris Xe / 8 GB RAM`).

## Alternatives Considered
1. **Maintain Separate Proposal A and B Modes with Individual `Node3D`s Only:**
   - *Rejected:* Doubles art maintenance burden, creates visual style discontinuity, and collapses CPU/draw-call budgets past `100–250` equipments.
2. **Switch Default Large-Scale Renderer to OpenGL `gl_compatibility`:**
   - *Evaluated & Rejected as Primary:* Although `gl_compatibility` led on the tiny 10-equipment M1 scene (`61.3` vs `45.7 FPS` @ 720p), real M1.1 benchmarks across `S3 (500 eq)`, `S4 (1,000 eq)`, and `S5 (2,500 eq)` proved **Vulkan `forward_plus` beats `gl_compatibility` decisively at plant scale** in both throughput and frame-pacing stability:
     - `S3 (500 eq, 720p Med)`: `forward_plus` **`30.0 FPS` (`1% low 14.5`, `P95 35.9 ms`, `226` draws)** vs `gl_compatibility` `26.0 FPS` (`1% low 8.3`, **`P95 78.5 ms`**, `334` draws).
     - `S4 (1,000 eq, 720p Med)`: `forward_plus` **`29.5 FPS` (`1% low 15.7`, `P95 36.4 ms`, `354` draws)** vs `gl_compatibility` `20.5 FPS` (`1% low 7.0`, **`P95 122.9 ms`**, `415` draws).
     - `S5 (2,500 eq, 720p Low)`: `forward_plus` **`27.5 FPS` (`1% low 12.2`, `P95 40.9 ms`)** vs `gl_compatibility` `25.7 FPS` (`1% low 8.4`, **`P95 80.8 ms`**).
   - `gl_compatibility` remains valuable as a low-VRAM (`~101 MB` vs `~186 MB`) fallback for older hardware lacking Vulkan 1.2+.
3. **Unified AIR Palette + 4-Tier Visual LOD (`0–3`) + Sector `MultiMeshInstance3D` + Analytical Picking (Chosen):**
   - Reuses all `36` M1 GLBs (`technical` -> `LOD 0`, `diorama` -> `LOD 1`) and `18` `.blend` files untouched.
   - Adds `36` lightweight procedural proxies (`18` `lod2` + `18` `lod3`) via `art-source/procedural/build_lod_proxies.py` preserving pivots, dimensions, and hollow handrail/tank silhouettes (`OL-008`).
   - Enforces pure `.NET 8` `EquipmentEntity` domain state (`IndustrialEmpire.Core`) strictly decoupled from Godot rendering (`HybridWorldRenderer.cs`).
   - Uses `VertexColorUseAsAlbedo = true` + `MultiMesh.SetInstanceColor` for zero-draw-call simultaneous operational state visualization (`0.80 ms` sync for 100% of 500 equipments).

## Evidence
- **28 real hardware benchmark runs** (`reports/benchmarks_m1_1/M1_1_BENCHMARK_SUMMARY.md`), including `3×60s` sustained runs on `S1`, `S2`, and `S3` showing zero thermal drift (`±0.2 FPS` variance across consecutive 60s runs).
- **13 real `1600×900` Visual QA PNGs + 120-frame continuous scale-navigation MP4 (`reports/visual_qa_m1_1/air_scale_navigation.mp4`)**, verified Pass 1 -> Pass 2 after fixing LOD2/LOD3 proxy caps (`OL-008`).
- **23/23 automated xUnit tests** (`11` pure Core + `12` Integration) verifying domain isolation, hysteresis stability, deterministic layout hashes (`S1–S5`), and 83-asset registry integrity.

## Decision
1. Adopt **Adaptive Industrial Realism (AIR)** (`VisualProposal.AdaptiveHybrid`) as the single canonical artistic profile across `LOD 0–3`.
2. Standardize the **Equipment Domain vs Visual Representation** boundary (`EquipmentEntity` in `IndustrialEmpire.Core`, `HybridWorldRenderer` in `IndustrialEmpire.Game`).
3. Confirm **Vulkan `forward_plus`** as the primary PC renderer at all scales (`M1` through `S5`), retaining `gl_compatibility` strictly as a low-VRAM legacy fallback.
4. Keep **Visual LOD (`0–3`)** permanently separate from future **Simulation Fidelity Layers (`L0–L3`, M2+)**.

## Consequences
- **Positive:** Seamless zoom from close-up flanges/gauges (`LOD 0`) to 1,000-equipment complexes (`S4`, ~30 FPS @ 720p Med / 900p Low, `< 85 MB` RAM, `< 192 MB` VRAM) and 2,500-equipment stress complexes (`S5`, 27.5 FPS @ 720p Low, `511` draws) on an 8 GB integrated-GPU laptop.
- **Trade-offs / Known Limits:** `S2` in `AIR Hybrid` uses full CC0 PBR texture maps rather than untextured Diorama shading (`34.1 FPS` vs `48.0 FPS` Diorama Isolated at 720p Med), trading small-scene fill-rate headroom for unified visual craft; `1080p Medium` (`17.8 FPS` on `S3`) and `900p High` (`11.9 FPS` with SSAO + MSAA 2×) require discrete GPU hardware. Future M2+ optimization can add texture-less LOD2/LOD3 material variants (shared simple roughness/albedo shader without normal/AO fetches) to recover another ~20–30% fill-rate on integrated GPUs at `900p/1080p`.
