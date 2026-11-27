# M1 Art & Technology Pilot — Preparation Checklist (M0 Deliverable)

> **Status:** Preparation only. **No M1 art assets, scenes, or visual approvals are created in M0.** Do not start M1 without explicit user authorization.

## Visual Direction Guardrails (from `docs/art/ART_BIBLE.md`)
- Style: **Realismo Industrial Estilizado** (3D isometric adjustable, modular, technically legible silhouettes).
- Prohibited: generic AI aesthetic, oversaturation, artificial neon/plastic bloom, fake geometry, unlicensed assets, real-world trademarks.
- Proposed initial palette (provisional until M1 human approval): graphite `#30363B`, steel `#78848B`, concrete `#B7B5AB`, industrial blue `#345B70`, muted green `#627C68`, amber `#BD9853`, terracotta `#886B55`, ivory `#DFDED5`.

## Required M1 Pilot Deliverables (when M1 is authorized)
1. **Two distinguishable visual proposals** rendered live inside Godot 4.7.2 .NET using the **same reference station layout**:
   - Proposal A (e.g., clean painted industrial blue/steel + concrete base) vs Proposal B (e.g., restrained weathered concrete + galvanized/muted steel).
   - Shared reference layout: 2 tanks, pump + motor skid, valves, pipes + flanges, gauges/instruments, control panel, supports, access platform/floor, indicative human scale marker, isometric camera.
2. **Procedural & licensed PBR workflow**:
   - Verify/install **Blender** (not currently installed on this workstation — pending user authorization for M1).
   - Use parameterized Blender Python scripts in `art-source/procedural/` outputting clean meters-scale GLB/glTF to `assets/models/`.
   - Source PBR materials only from verified CC0 libraries (e.g., Poly Haven, ambientCG) or original procedural graphs, registered in `assets/ASSET_REGISTRY.json` before import.
3. **Hardware-grounded Renderer Benchmark**:
   - Workstation reference GPU is integrated **Intel Iris Xe Graphics** (8 GB RAM system).
   - Compare Godot 4.7.2 renderers (`Forward+` vs `Mobile` vs `Compatibility`) on the real M1 pilot scene: capture FPS, P50/P95 frame time, RAM/VRAM usage, shadow/PBR fidelity at gameplay zoom, and record via ADR before freezing renderer choice.
4. **Human Approval Gate**:
   - Present raw, unretouched in-engine captures (daylight + operational inspection UI) alongside performance metrics and asset registry validation.
   - Do **not** start mass asset production until the user explicitly approves a visual proposal.
