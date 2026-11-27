# Changelog — Industrial Empire

All notable changes to this project will be documented in this file.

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
