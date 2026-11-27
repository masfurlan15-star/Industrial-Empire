# Changelog — Industrial Empire

All notable changes to this project will be documented in this file.

## [0.4.0-m3] - 2026-11-27 — M3 Engineering Workspace (Candidate for Human Review)

### Added
- **Formal M2 Human Approval Governance (`DEC-016`):** Created `docs/decisions/M2_HUMAN_APPROVAL.md` anchored to preserved `v0.3.0-m2-candidate` (`d9b10ee`) without altering any historical reports, tags, or backups.
- **Data-Driven Fictional Industrial Catalog (`content/equipment/industrial_catalog_v1.json`, `IndustrialCatalog.cs`):** Schema-validated (`0.4.0-m3-catalog`) catalog with **26** commercial items across *Storage*, *RotatingEquipment*, *Electrical*, *Valves*, *Piping*, *Fittings*, *Instrumentation*, *Boundaries*, and *Structures*, featuring original fictional manufacturers, dimensions, DN/ports, solver influence (PT/EN), reference credits, lead times, and explicit non-certified disclaimer.
- **Single-Source-of-Truth Core Project Model & Orthogonal 3D Pipe Router (`IndustrialProject.cs`, `TransactionalProjectEditor.cs`, `DerivedEngineeringArtifacts.cs`):**
  - `IndustrialProject` (`0.4.0-m3-project`) unifying facilities, placed equipments (`StableId`, 3D `SpatialTransform`, editable `EquipmentParameterOverrides`, decoupled `FlowsheetPosition2D`), routed connections, and `TopologyRevision` vs `VisualOnlyRevision`.
  - `PortCompatibilityAndRouter`: deterministic port compatibility validation (network, direction, occupied flange, auto-reducer on DN mismatch) and orthogonal 3D Manhattan routing with 0.45 m flange departure stubs feeding real pipe length & elbow/reducer minor losses directly into M2 ISC without double-counting elevation.
  - `TransactionalProjectEditor`: 10 atomic Command Pattern operations with 200-step Undo/Redo (including cascade removal of dependent connections, automatic pipe re-routing, and strict SI bounds validation).
  - `ProjectToHydraulicCompiler`, `BomGenerator` (exact logical count + procedural pipe meters + derived elbows/flanges/reducers, zero LOD duplication, RFC-4180 CSV export), `ProcessFlowsheetDeriver` (2D PFD decoupled from 3D), and `EngineeringAssistant` (static topological vs live ISC physics diagnostics).
- **Persistence Separation, 5 Open-Ended Challenges & Progressive M3 Benchmarks (`src/IndustrialEmpire.Application/Engineering/`):**
  - `ProjectJsonStore.cs`: atomic `.ieproj.json` editable project save/load with `.bak` rotation strictly separated from runtime physics execution snapshots (`.iesim.json`), plus unified compatibility loader covering M0 (`0.1.0`), M2 (`0.2.0`), and M3 (`0.4.0`).
  - `EngineeringChallenges.cs`: 5 open-ended Engineering Challenges (`C01`–`C05`) with optional starter sites and real ISC physical evaluators.
  - `ProjectBenchmarkFactory.cs` & `SimulationLab --m3-bench`: progressive headless M3 editing + physics benchmarks (`25`–`2,500` eq) + complementary M2 quantitative power/headloss/energy audit (`H01`–`H12`).
- **3D Engineering Workspace & Localized PT-BR/EN UI in Godot (`src/IndustrialEmpire.Game/scripts/`):**
  - Extended `HybridWorldRenderer.cs` with `BuildProjectWorld`, snap grid, 3D routed pipe cylinders/elbows (batched via MultiMesh at scale), port markers, translucent placement ghost, and live ISC hydraulic sync on player-built plants.
  - Created `FlowsheetCanvasControl.cs`, `WorkspaceUiController.cs`, and `Main.M3Workspace.cs` delivering seamless **Build Mode** ↔ **Test Mode**, 1-click access to M2 `H01–H12` and M1.1 AIR Demo, `--m3-capture` (12 Visual QA PNGs), `--m3-build-video-frames` + FFmpeg `m3_build_to_simulate.mp4`, and `--m3-bench` (`25`, `100`, `500` eq).
- **Tests, Automation, Skills, Docs & Report:** Added `EngineeringCoreTests.cs` (`6` unit tests) & `M3EngineeringWorkspaceTests.cs` (`6` integration tests -> **`68/68` xUnit tests PASS**), `verify-m3.ps1`, `run-m3-benchmarks.ps1`, `ENGINEERING_WORKSPACE_ARCHITECTURE.md`, `ADR-006`, `OL-012`/`OL-013`, `.agents/skills/engineering-workspace-qa/SKILL.md`, and `reports/M3_ENGINEERING_WORKSPACE_REPORT.md`.

## [0.3.0-m2] - 2026-11-27 — M2 Industrial Simulation Core (Hydraulic Engine + AIR Live Integration)

### Added
- **Formal Human Approval Governance (`DEC-015`):** Created `docs/decisions/M1_1_HUMAN_APPROVAL.md` tied to preserved checkpoint `v0.2.1-m1.1-candidate` (`cf442f6`); updated `assets/ASSET_REGISTRY.json` to `schema_version = 0.3.0-m2` with `m1_human_pilot_approved = true` (`83` approved assets with explicit reviewer/date metadata) while keeping all historical M1/M1.1 tags, backups, and reports untouched.
- **Pure `.NET 8` Hydraulic Simulation Core (`src/IndustrialEmpire.Core/Hydraulics/`):**
  - `PhysicalUnits.cs`: Strict SI internal math (`m`, `m³`, `m³/s`, `Pa`, `kg`, `s`, `W`, `J`), explicit engineering conversions, separation of hydraulic head / gauge pressure / absolute pressure, and non-finite/bounds validation.
  - `HydraulicModel.cs`: Graph-oriented immutable specs (`TankSpec`, `ReservoirSpec`, `ConsumerSpec`, `PipeSpec`, `PumpCurveSpec` with affinity laws & shutoff electrical power, `ValveSpec`, `InstrumentSpec`), topology validator, deterministic commands, results, alarms, and `IProcessSignalSource` prepared for M4 PLC.
  - `SparseLdltSolver.cs`: Zero-dense-matrix sparse Symmetric Positive-Definite direct solver combining Reverse Cuthill-McKee (RCM) fill-reducing ordering and Davis symbolic/numeric `LDL^T` factorization with cached sparsity patterns.
  - `GlobalGradientHydraulicSolver.cs`: Todini-Pilati Global Gradient Algorithm (GGA) with Hagen-Poiseuille + Churchill (1977) all-regime Darcy-Weisbach friction, Wagner (1988) Pressure-Driven Analysis (PDA) with band-crossing safeguard (`OL-011`), connected-component decomposition, and topological handling of closed valves, offline pumps, check valves, and empty/full tank directions.
  - `HydraulicSimulationEngine.cs`: FPS-independent fixed-tick multi-network time engine (`AdvanceFrame` accumulator, pause, single-step, speed multipliers), deterministic command queue, exact event-driven tank boundary sub-stepping (zero silent volume clamps, explicit overflow accounting), permanent local+global mass/energy audit, rollback-on-convergence-failure safety, and canonical SHA-256 digest.
- **Validation Scenarios `H01`–`H12`, Multi-Facility Complexes & Persistence (`src/IndustrialEmpire.Application/Hydraulics/`):**
  - `HydraulicScenarioLibrary.cs`: All 12 progressive validation scenarios (`H01`–`H12`), live-physics AIR graphical complexes (`Live S1/S2/S3`), invalid topology fixture, and headless scalability generator (`25`–`2,500` eq in both independent and single-coupled looped plant modes).
  - `HydraulicJsonStateStore.cs`: Versioned experimental JSON persistence (`0.2.0-m2-experimental`) with atomic temp-file + `.bak` rotation, warm-start persistence for bit-identical post-load continuation (`OL-010`), and verified read compatibility with legacy M0 (`0.1.0-m0-experimental`) snapshots.
- **Expanded SimulationLab CLI & Independent Mathematical Cross-Check (`tools/simulation_lab/`):**
  - Extended `IndustrialEmpire.SimulationLab` with `--m2-scenario`, `--m2-bench`, `--m2-dt`, `--m2-ticks`, `--m2-equipments`, `--m2-topology`, `--m2-command-every`, `--csv-out`, and `--m2-compare` (preserving 100% M0 CLI behavior).
  - Added independent pure-Python implicit Colebrook-White reference solver (`independent_hydraulic_reference.py`) confirming `< 0.8%` agreement on `H03`, `H04`, `H05`, and `H07`.
- **Live AIR Visual Integration & Localized Operational HUD (`src/IndustrialEmpire.Game/`):**
  - Updated `HybridWorldRenderer.cs`, `PilotUiController.cs`, `PilotLocalization.cs`, and `Main.cs` to drive live tank sight-glass levels, pump shaft speeds, valve handwheels, Bourdon gauge needles, directional flow chevrons, and optional `Flow`/`Pressure`/`Level`/`Energy` overlays directly from ISC results while preserving M1.1 visual demo modes clearly separated.
  - Added `--m2-capture` (`8` real `1600×900` PNGs in `reports/visual_qa_m2/`) and `--m2-bench` (`6` integrated Godot+ISC runs confirming zero FPS regression up to `500` live equipments).
- **Tests, Verification, Docs, Skills & Report:** Added `HydraulicCoreTests.cs` (`8` unit tests) and `M2HydraulicScenariosTests.cs` (`25` integration test cases -> **`56/56` xUnit tests PASS**), `verify-m2.ps1`, `run-m2-integrated-benchmarks.ps1`, `HYDRAULIC_SIMULATION_MATH.md`, `ADR-005`, `OL-010`/`OL-011`, `.agents/skills/hydraulic-simulation-qa/SKILL.md`, and `reports/M2_INDUSTRIAL_SIMULATION_REPORT.md`.

## [0.2.1-m1.1] - 2026-11-27 — M1.1 Hybrid Art & Scalability (Adaptive Industrial Realism — Candidate for Human Approval)

### Added
- **Pure `.NET 8` Equipment Domain & Adaptive LOD Evaluator (`src/IndustrialEmpire.Core/EquipmentDomain.cs`):** Strict separation of persistent identifiable equipment entities (`EquipmentEntity`, `StableId`, `SpatialTransform`, `ConnectionPortDefinition`, `EquipmentOperationalState`, `StateRevision`) from visual LOD (`EquipmentVisualLod` 0–3), with screen-size + distance + quality-bias evaluation, `±15%` anti-thrash hysteresis, and selected-equipment LOD boost.
- **Deterministic S1–S5 Scalability Scenarios & Simultaneous State Driver (`src/IndustrialEmpire.Application/ScalabilityScenarioGenerator.cs`):** Deterministic multi-sector complex generator producing exact identifiable equipment counts (`PilotM1=10`, `S1=25`, `S2=100`, `S3=500`, `S4=1,000`, `S5=2,500`) with plausible layouts, separate infrastructure prop counts, `EquipmentConnection`s, canonical SHA-256 layout digest, and `SimultaneousEquipmentStateDriver` for non-physical demonstrative state updates.
- **36 Lightweight Procedural LOD2/LOD3 Proxies (`art-source/procedural/build_lod_proxies.py`):** Generated `18` `lod2/` and `18` `lod3/` GLBs preserving exact pivots, dimensions, and hollow handrail silhouettes (`OL-008`) without altering the `36` M1 GLBs or `18` `.blend` sources. Updated `assets/ASSET_REGISTRY.json` to schema `0.2.1-m1.1` (`83` verified assets, `m1_human_pilot_approved: false`).
- **Unified AIR Material Profile & Hybrid MultiMesh Sector Renderer (`PilotMaterialLibrary.cs`, `HybridWorldRenderer.cs`):** Implemented `VisualProposal.AdaptiveHybrid` sharing all 17 calibrated PBR slots across LOD 0–3 with `VertexColorUseAsAlbedo = true` for zero-draw-call `MultiMesh.SetInstanceColor` operational state tinting, sector-clustered `MultiMeshInstance3D` batching (LOD 1–3 + props), capped `LOD 0` animated nodes (`40` max, selected prioritized), analytical C# raycast selection across `2,500` equipments, and optional LOD 0–3 color debug overlay.
- **Interactive Scale Navigation UI & Diagnostics (`PilotCameraController.cs`, `PilotUiController.cs`, `PilotLocalization.cs`):** Added scenario selector (`M1`, `S1`–`S5`), 4-mode renderer/proposal comparator (`AIR Hybrid`, `AIR LOD Nodes`, `Technical Isolated`, `Diorama Isolated`), sector `Prev/Next` navigation, adaptive zoom up to `240 m`, and collapsible Diagnostics drawer (`LOD 0–3` counts, LOD overlay toggle, simultaneous state update toggle, LOD eval / State sync ms) in PT-BR & EN.
- **M1.1 Visual QA, Flyover Video, Progressive Benchmarks & Tests:** Added `HybridLodDomainTests.cs` (4 unit tests), `M11ScalabilityTests.cs` (8 integration test cases -> `23/23` xUnit tests passing), `--m11-capture` (13 real `1600×900` PNGs), `--m11-flyover-frames` + FFmpeg `air_scale_navigation.mp4` (`120` frames @ 30 FPS), `run-m1.1-benchmarks.ps1` + `aggregate_m11_benchmarks.py` (`28` real runs across `S1`–`S5`, modes, renderers, resolutions, and state stress), `verify-m1.1.ps1`, `HYBRID_LOD_AND_SCALABILITY.md`, `ADR-004`, `DEC-014`, `OL-008`, `OL-009`, and `reports/M1_1_HYBRID_SCALABILITY_REPORT.md`.

### Changed
- **Renderer Evidence at Scale (`ADR-004`, `OL-009`):** Confirmed Vulkan `forward_plus` outperforms OpenGL `gl_compatibility` across `S3–S5` (`29.5 FPS` / `P95 36.4 ms` vs `20.5 FPS` / `P95 122.9 ms` at `S4 1,000 eq`), retaining `gl_compatibility` strictly as a low-VRAM (`~101 MB`) legacy fallback.

## [0.2.0-m1] - 2026-11-27 — M1 Art & Technology Pilot (Candidate for Human Approval)

### Added
- **Portable Blender 4.5.9 LTS Pipeline:** Installed isolated portable Blender 4.5.9 LTS (SHA-256 verified) under `.tools/blender/` (gitignored). Created reusable parameterized Python `bmesh` generators (`art-source/procedural/common_geometry.py`, `build_station_kit.py`) exporting **36 modular GLB assets** (`18` industrial families × `technical` & `diorama` profiles; Proposal B reduces triangle budget by ~41%) and preserving `18` editable `.blend` sources.
- **Verified CC0 + Procedural PBR Material Library:** Downloaded `6` verified Poly Haven CC0-1.0 1K PBR sets (`24` maps via `tools/asset_pipeline/fetch_cc0_textures.py`), generated `5` deterministic procedural PNG texture families (steel bar grating, wear roughness mask, `EST-VM-01` enamel station sign, `0–10 BAR` Bourdon gauge dial, MCC HMI faceplate), and implemented `PilotMaterialLibrary.cs` sharing `17` calibrated PBR slots across Proposals A & B.
- **Executable M1 Pilot Station (`EST-VM-01`):** Assembled physically connected water transfer station (`PilotStationBuilder.cs`: 2 vertical 20 m³ tanks, centrifugal pump + 20-fin TEFC motor skid, gate/check valves, flanged piping/elbows/supports, Bourdon pressure gauges, IP65 MCC cabinet, galvanized catwalk & stairs, concrete containment bund, signage, bollards, light masts, perimeter fence, toggleable 1.75 m human scale reference) with adjustable isometric camera (`PilotCameraController.cs`), raycast equipment selection, and demonstrative operational animations (linked to M0 Core, clearly marked non-physical).
- **Localized Industrial Pilot UI (`PilotUiController.cs`, `PilotLocalization.cs`):** PT-BR & EN industrial HUD with Proposal A/B switcher, Low/Medium/High quality presets, camera presets, Equipment Inspector, live M0 Core summary, and realtime GPU/FPS/draw-call/RAM telemetry.
- **Automated Visual QA & Benchmarks:** Added `--m1-capture`, `--m1-capture-sheets`, and `--m1-bench` modes in `Main.cs`, `tools/automation/run-m1-benchmarks.ps1`, `tools/asset_pipeline/aggregate_benchmarks.py`, and `tools/asset_pipeline/generate_geometry_report.py`. Captured `19` real in-engine PNG screenshots (`reports/visual_qa/`) and executed `18` real sustained benchmark runs (`reports/benchmarks/M1_BENCHMARK_SUMMARY.md`) plus pre-optimization baseline archive (`reports/benchmarks/pre_optimization/`).
- **Tests, Skills, Governance & Backup:** Added `M1AssetPipelineTests.cs` (`tests/integration/`), `verify-m1.ps1`, `create-m1-backup.ps1`, Antigravity skills (`blender-procedural-kit`, `visual-qa-and-benchmark`), `ADR-003`, `MATERIAL_LIBRARY.md`, `VISUAL_QA.md`, `ART_REFERENCES.md`, `OL-005`–`OL-007`, and `reports/M1_ART_TECHNOLOGY_REPORT.md`.

### Changed
- **GPU Bandwidth Optimization (`OL-007` / `ADR-003`):** Disabled redundant triplanar sampling in favor of authored Blender box UVs, reduced directional shadow atlas to `2048`, switched Medium AA to `FXAA`, and set `forward_plus` as primary PC renderer after real Intel Iris Xe measurements proved +36% FPS over `mobile` (+94% to +101% total speedup over unoptimized baseline).
- **Asset Registry (`assets/ASSET_REGISTRY.json`):** Updated to `0.2.0-m1` with `47` verified `candidate` assets (`m1_human_pilot_approved: false`).

## [0.1.0-m0] - 2026-11-27 — M0 Foundation

### Added
- **Local Git & Workspace Hygiene:** Initialized local Git repository (`main`, no remote) with comprehensive `.gitignore` excluding `.tools/`, `.godot/`, `bin/`, `obj/`, `builds/`, saves, and secrets. Preserved all original 0.1.0 pre-production documents untouched in baseline commit `2c836ed`.
- **Portable Toolchain Setup:** Verified existing Windows 11 environment (`Git 2.54.0`, `.NET SDK 10.0.401`, `Python 3.13.14`, `FFmpeg 9.0.2`) and installed isolated portable `Godot Engine 4.7.2-stable .NET (Mono)` under gitignored `.tools/godot-dotnet/` (SHA-512 verified), preserving pre-existing `Godot 4.7.1 Standard` untouched.
- **Core & Application Architecture (`net8.0`):**
  - `src/IndustrialEmpire.Core`: Pure .NET library with zero Godot/UI/database references (`StableId`, `SimulationClock`, `DeterministicRng`, `IndustrialAssetFixture`, `SimulationSession`, canonical SHA-256 digest, domain invariants).
  - `src/IndustrialEmpire.Application`: Command/query gateway (`SimulationWorkspaceService`), shared M0 fixture factory (`M0FixtureFactory`), persistence port (`IStateSnapshotStore`), and experimental atomic JSON snapshot store (`ExperimentalJsonStateStore`, schema `0.1.0-m0-experimental`).
- **Headless CLI & Engine Integration:**
  - `tools/simulation_lab/IndustrialEmpire.SimulationLab`: Deterministic fixed-seed CLI with `--roundtrip-check` and JSON summary export.
  - `src/IndustrialEmpire.Game`: Godot 4.7.2 .NET project (`project.godot`, `IndustrialEmpire.Game.csproj`, `scenes/Main.tscn`, `scripts/Main.cs`) with interactive M0 placeholder UI and headless `-- --smoke` mode verifying identical canonical digest against CLI.
- **Automated Tests & Validation:**
  - `tests/unit/IndustrialEmpire.Core.Tests` (7 xUnit tests including assembly-isolation reflection check, determinism, wear-boundary tolerance, snapshot invariants).
  - `tests/integration/IndustrialEmpire.Integration.Tests` (2 xUnit tests covering command/query boundary and experimental JSON round-trip with `.bak` rotation).
  - `tools/asset_pipeline/validate_registry.py` validating `assets/ASSET_REGISTRY.json` against the 24-field `ASSET_PIPELINE.md` schema and M1 human pilot gate.
- **Automation Scripts (`tools/automation/`):** `check-env.ps1`, `build.ps1`, `test.ps1`, `run-cli.ps1`, `smoke-godot.ps1`, and master runner `verify-m0.ps1` generating logs under `reports/logs/`.
- **Antigravity Local Skills (`.agents/skills/`):** `m0-verify`, `context-management`, `operational-learning`, and `asset-licensing` (auto-discovered natively; `AGENTS.md` kept canonical without `GEMINI.md` duplication).
- **Documentation, ADRs, Licenses & Reporting:**
  - `docs/development/SETUP.md`, `docs/development/CURRENT_STATE.md`, `docs/development/OPERATIONAL_LEARNING.md` (`OL-001`–`OL-004`).
  - `docs/decisions/ADR-001-portable-godot-dotnet-toolchain.md`, `docs/decisions/ADR-002-m0-modular-solution-and-experimental-snapshot.md`.
  - `docs/art/M1_PILOT_PREP.md`, `assets/ASSET_REGISTRY.json`, `licenses/ASSET_LICENSES.md`, `licenses/THIRD_PARTY_LICENSES.md`.
  - `reports/M0_FOUNDATION_REPORT.md` and raw verification logs in `reports/logs/`.
