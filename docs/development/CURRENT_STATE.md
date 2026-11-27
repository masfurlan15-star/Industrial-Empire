# Current State — Industrial Empire

- **Active Milestone:** M1.1 Hybrid Art & Scalability (`0.2.1` — **CANDIDATE FOR HUMAN EVALUATION; do NOT start M2 without authorization**)
- **Last Verified Date:** 2026-11-27
- **M0 Foundation Checkpoint:** `a106eca` (code/tests `d51d17c`)
- **M1 Pilot Checkpoint & Tag (Preserved):** `9ecdffc` / tag `v0.2.0-m1-candidate` + clean backup `backups/IndustrialEmpire_M1_0.2.0_backup.zip` (`ac6bb13fd752e1740748e292370bb3184ad9a61e47b6895b7d9f103435dbc12a`)
- **M1.1 Hybrid Scalability Checkpoint & Tag:** `7abb46b` (`7abb46bb168c57e23761c9f7257d674aa69e4668`) / tag `v0.2.1-m1.1-candidate` + clean backup `backups/IndustrialEmpire_M1_1_0.2.1_backup.zip` (`87.58 MB`, SHA-256 `a1e803c46bcde5a1b70f6526a17257a2c86820fd486b11c5b6470ea2447fb407`)
- **Primary Agent / Effective Model:** Google Antigravity — Gemini 4 Neon (High)

## Objective (M1.1)
Consolidate the founder-approved conceptual hybrid artistic direction **Adaptive Industrial Realism (AIR)** (`DEC-014`, `ADR-004`) into a single adaptive visual identity with LOD 0–3, strict separation between pure-`.NET` equipment domain entities and Godot visual representation, sector-batched `MultiMeshInstance3D` rendering, deterministic scalability scenarios (`S1=25` through `S5=2,500` identifiable equipments), simultaneous demonstrative state updates, continuous scale-navigation Visual QA, and real progressive benchmarks on reference hardware (`i5-1135G7 / Intel Iris Xe / 8 GB RAM`).

## Gate Summary (Technical Execution vs Human Evaluation Separated)
- **PASS (Technical):** M0 & M1 Regression (`verify-m0.ps1`, `verify-m1.ps1`), M1.1 Verification (`verify-m1.1.ps1`, `23/23` xUnit tests), Architecture (pure `.NET 8` `EquipmentEntity` & `AdaptiveLodEvaluator` isolated from Godot), Asset Continuity & Proxies (`36` M1 GLBs + `18` `.blend` untouched, `36` new LOD2/LOD3 proxies, `83` assets validated in `ASSET_REGISTRY.json`), Unified AIR Materials & Hybrid MultiMesh Renderer, Real Visual QA (`13` PNGs + `120`-frame `air_scale_navigation.mp4` verified Pass 1 -> Pass 2), Progressive Benchmarks (`28` real runs including `3×60s` on `S1`/`S2`/`S3`, `S4=1,000 eq`, `S5=2,500 eq`, separated static/sweep/selection/state-update conditions), Operational Security, Documentation, Local Git + Restorable Backup.
- **PENDING HUMAN APPROVAL:** Final human evaluation of the concrete M1.1 AIR implementation & scalability trade-offs before large-scale art production or M2 authorization (`m1_human_pilot_approved = false`).
- **BLOCKED (deferred per user authorization):** Windows standalone `.exe` export (`4.7.2.stable.mono` export templates deferred).

## Key Measured Results & Decisions (M1.1)
- **Scale Achieved on Intel Iris Xe (`forward_plus`):**
  - `S1 (25 eq, 900p Med, 3×60s)`: **`30.7 FPS`** (`P95 35.6 ms`, `85` draws, `62 MB` RAM, `201 MB` VRAM).
  - `S2 (100 eq, 720p Med / 900p Med 3×60s)`: **`34.1 FPS`** (720p) / **`26.4 FPS`** (900p, `168` draws, `201 MB` VRAM).
  - `S3 (500 eq, 720p Med 3×60s / 900p Low)`: **`31.0 FPS`** (`P95 34.7 ms`, `200` draws, `83 MB` RAM, `187 MB` VRAM) / **`30.0 FPS`** (900p Low).
  - `S4 (1,000 eq, 720p Med / 900p Low, 25% live state updates)`: **`29.5 FPS`** (`med 30.0`, `P95 36.4 ms`, `354` draws, `0.75 ms` sync) / **`28.9 FPS`** (900p Low).
  - `S5 (2,500 eq, 720p Low, 25% live state updates)`: **`27.5 FPS`** (`med 28.0`, `P95 40.9 ms`, `511` draws, `1.57 ms` sync, `180 MB` VRAM).
- **Simultaneous State Updates (`S3`, 500 eq):** `100%` of equipments updating every tick = `0.267 ms` driver + `0.800 ms` `MultiMesh.SetInstanceColor` sync with **0 FPS drop** (`31.5 FPS`).
- **Renderer Scaling Proof (`ADR-004` / `OL-009`):** Vulkan `forward_plus` beats OpenGL `gl_compatibility` across `S3–S5` (`29.5 FPS` / `P95 36.4 ms` vs `20.5 FPS` / `P95 122.9 ms` at `S4`).
- **Honest iGPU Limits:** `1080p Medium` (`17.8 FPS` on `S3`) and `900p High` (`11.9 FPS` with SSAO + MSAA 2×) are discrete-GPU tiers.
- **Visual LOD vs Simulation Layers:** Visual LOD (`0–3`) controls rendering only and remains strictly distinct from future M2+ simulation fidelity layers (`L0–L3`).

## Immediate Next Steps (Pending User Decision)
1. User reviews `reports/M1_1_HYBRID_SCALABILITY_REPORT.md`, inspects `reports/visual_qa_m1_1/` (PNGs + `air_scale_navigation.mp4`), and tests the interactive Godot scene across `M1`–`S5`.
2. User decides whether to approve the concrete AIR implementation (`m1_human_pilot_approved`), request targeted visual/LOD refinements, or authorize **M2 Industrial Simulation Core (`0.3.0`)**.
