---
name: engineering-workspace-qa
description: Validate Industrial Empire M3 Engineering Workspace catalog schema, single-source Core/Application tests, orthogonal 3D pipe routing, progressive headless editing/physics benchmarks, Visual QA captures, construction MP4, and integrated Godot M3 benchmarks.
---

# Engineering Workspace QA (M3+)

Use this skill whenever modifying the M3 Engineering Workspace (`IndustrialCatalog`, `IndustrialProject`, `TransactionalProjectEditor`, `DerivedEngineeringArtifacts`, `ProjectJsonStore`, `EngineeringChallenges`, `HybridWorldRenderer` M3 extensions, `FlowsheetCanvasControl`, `WorkspaceUiController`, or `Main.M3Workspace.cs`).

## Full Automated Gate
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/verify-m3.ps1 -Configuration Release
```
Confirm `M3_VERIFY_ALL=PASS` (executes full M0/M1/M1.1/M2 regression + 68+ xUnit tests + catalog validation + SimulationLab `--m3-bench` + Visual QA / MP4 / integrated benchmark artifact checks).

## Targeted Commands
- **Unit & Integration Tests (Release):**
  `dotnet build IndustrialEmpire.sln -c Release --nologo; dotnet test IndustrialEmpire.sln -c Release --no-build --nologo`
- **Headless M3 Editing + Physics Benchmarks & Complementary M2 Physics Audit:**
  `dotnet run --project tools/simulation_lab/IndustrialEmpire.SimulationLab/IndustrialEmpire.SimulationLab.csproj -c Release -- --m3-bench --out reports/benchmarks_m3/m3_headless_benchmarks.json --csv-out reports/benchmarks_m3/m3_headless_benchmarks.csv --m3-audit-out reports/benchmarks_m3/m2_complementary_physics_audit.json`
- **Godot M3 Visual QA Captures (12 PNGs):**
  `.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe --path src/IndustrialEmpire.Game --resolution 1600x900 -- --m3-capture`
- **Godot Integrated M3 Benchmarks (25 / 100 / 500 eq):**
  `powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/run-m3-benchmarks.ps1`

## Mandatory Inspection Checklist
1. Always inspect rendered PNGs in `reports/visual_qa_m3/` via `read_file` after UI or 3D pipe/mesh changes — verify LOD0 + MultiMesh equipments all render, zero vertical label wrapping in `HBoxContainer` rows, and 2D PFD/BOM/Assistant readability.
2. Verify editable project saves (`*.ieproj.json`) never embed transient physics runtime state, and 2D PFD drags never mutate `ProjectEquipment.Transform` or `TopologyRevision`.
3. Never modify historical reports, tags (`v0.2.0-m1-candidate`, `v0.2.1-m1.1-candidate`, `v0.3.0-m2-candidate`), or backups.
