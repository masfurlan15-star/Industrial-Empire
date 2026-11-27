# Changelog — Industrial Empire

All notable changes to this project will be documented in this file.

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
