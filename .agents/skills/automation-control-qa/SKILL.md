---
name: automation-control-qa
description: Validate Industrial Empire M4 Automation & Control pure-.NET PLC/FBD compiler & deterministic scan engine, Manual/Auto/Fault arbitration, ISA-101 HMI & alarms, A01-A07 challenges, M3/M4 frame stability, Visual QA PNGs, automation MP4, and verify-m4 regression.
---

# Industrial Empire — Automation & Control QA (M4+)

Use this skill whenever implementing, modifying, auditing, or verifying M4+ programmable automation, FBD compilation, PLC co-simulation with M2 ISC hydraulics, ISA-101 HMI, or frame-stability regressions.

## 1. Non-Negotiable Architecture Rules
- **Pure `.NET 8` Core:** `src/IndustrialEmpire.Core/Automation/` MUST NEVER reference `GodotSharp`, databases, or UI types.
- **Single Source of Truth:** Virtual PLCs (`VC-100`, `VC-300`, `VC-500`) are ordinary `ProjectEquipment` entities inside `IndustrialProject`; BOM counts them with zero LOD duplication; `SignalRegistry` derives equipment tags directly from `IndustrialProject` + `ProjectCompilationResult`.
- **Deterministic 8-Phase PLC Scan:** Input image (PIIT) -> topological flat compiled step execution -> stateful block memory -> Output image (PIOT) -> deterministic Manual/Auto/Fault arbitration -> M2 ISC hydraulic step -> post-step physical sync, bounded trends, and deterministic alarms. Strictly FPS-independent and LOD-independent.
- **Compiler Rigor:** Reject combinational cycles, type mismatches, unknown tags, read-only tag writes, concurrent writers, and PLC I/O or block capacity overflow. Allow legitimate stateful feedback through stateful blocks (`SR`, `RS`, `Z_DELAY`, `TON`, `TOF`, `TP`, `CTU`, `CTD`, `PID`, `HYST`, `CTRL_ONOFF`) via `PreviousValueSlots`.
- **Safe Online Editing:** If a candidate program fails compilation, preserve the previously running `CompiledFbdPlan` untouched.
- **Explicit Commissioning Separation:** Forced signals are tagged `SignalQuality.ForcedTest`, show an explicit HMI warning banner, and MUST auto-clear when exiting Commissioning Mode.
- **Entertainment Simulation Disclaimer:** Inspired by IEC 61131-3 FBD and ISA-101 HMI principles for gameplay; NEVER claim certified PLC or industrial safety compliance.

## 2. Verification Pipeline
Run the end-to-end M4 gate (chains `verify-m3.ps1` + 80+ xUnit tests + headless logic/co-sim benchmarks + Godot smoke + Visual QA / MP4 / benchmark artifact check):
```powershell
.\tools\automation\verify-m4.ps1 -Configuration Release
```

## 3. Headless & Integrated Benchmarks
- Headless logic (`100`..`10,200` blocks) + co-simulation (`25`..`1,000` eq):
  ```powershell
  dotnet run --project tools/simulation_lab/IndustrialEmpire.SimulationLab/IndustrialEmpire.SimulationLab.csproj -c Release -- --m4-bench --out reports/benchmarks_m4/m4_headless_benchmarks.json --csv-out reports/benchmarks_m4/m4_headless_benchmarks.csv
  ```
- Integrated Godot automated plant benchmarks (`25`, `100`, `500`, `1000` eq):
  ```powershell
  .\tools\automation\run-m4-benchmarks.ps1 -WarmupSec 3 -DurationSec 18
  ```

## 4. Visual QA & Frame-Stability Checks
- Capture all 12 M4 `1600x900` PNGs:
  `Godot_v4.7.2-stable_mono_win64_console.exe --path src/IndustrialEmpire.Game --resolution 1600x900 -- --m4-capture --out-dir reports/visual_qa_m4`
- Inspect rendered PNGs via `read_file` to verify crisp legibility, zero overlapping UI text, ISA-101 muted contrast, live online monitoring badges, and commissioning warning visibility.
- Always verify `500 eq / 720p Medium` maintains `1% low >= 20 FPS` with zero hidden-tab UI churn, zero per-tick `O(N²)` overlap checks, and amortized dirty `MultiMesh` sector rebuilds.
