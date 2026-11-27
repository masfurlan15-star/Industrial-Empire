---
name: hydraulic-simulation-qa
description: >-
  Validate Industrial Empire M2+ hydraulic network models, sparse GGA/PDA numerical
  stability, mass/energy conservation audits, independent Colebrook-White cross-checks,
  headless SimulationLab benchmarks, and Godot AIR physical-visual integration.
---

# Hydraulic Simulation QA & Benchmarking (M2+)

## Core Mathematical & Conservation Invariants
1. **Strict SI Internally:** `m`, `m³`, `m³/s`, `Pa`, `kg`, `s`, `W`, `J`; keep hydraulic head, gauge pressure, and absolute pressure distinct.
2. **No Silent Clamps:** Never clamp tank volumes without accounting for exact boundary event sub-steps (`tau_event`) and explicit `OverflowVolumeM3`.
3. **Topological Shutoff:** Exclude completely closed valves (`opening <= 1e-4`), offline pumps, and reverse-blocked check valves topologically from the active graph instead of injecting `1e12` resistances.
4. **Bit-Identical Snapshot Continuation (`OL-010`):** Always persist `RootSeed`, `RngState`, pending commands, and solver `WarmStartFlows`/`WarmStartHeads`.
5. **PDA & Pump Dead-Head Conditioning (`OL-011`):** Maintain $C^1$ continuity of pump curves at $Q=0$ (`slope >= 1.0`) and guard Newton steps against leaping completely over a Wagner PDA band `[H_min, H_req]`.

## Reproducible Verification Commands
1. **Unit + Integration Tests (56+ xUnit tests):**
   `dotnet test IndustrialEmpire.sln -c Release --verbosity minimal`
2. **Independent Python Colebrook-White Reference:**
   `python tools/simulation_lab/independent_hydraulic_reference.py reports/benchmarks_m2/independent_reference.json`
3. **SimulationLab H01–H12 Validation + Round-Trip:**
   `dotnet run --project tools/simulation_lab/IndustrialEmpire.SimulationLab -c Release -- --m2-scenario ALL --m2-ticks 60 --roundtrip-check --out reports/benchmarks_m2/m2_h01_h12_validation.json --csv-out reports/benchmarks_m2/m2_h01_h12_validation.csv`
4. **Progressive Headless Benchmarks (25–2,500 eq, Independent & Coupled):**
   `dotnet run --project tools/simulation_lab/IndustrialEmpire.SimulationLab -c Release -- --m2-bench --m2-ticks 240 --out reports/benchmarks_m2/m2_headless_benchmarks.json --csv-out reports/benchmarks_m2/m2_headless_benchmarks.csv`
5. **Integrated Godot + Live ISC Visual QA & Benchmarks:**
   - Captures: `.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe --path src\IndustrialEmpire.Game --rendering-method forward_plus --resolution 1600x900 -- --m2-capture`
   - Benchmarks: `powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/run-m2-integrated-benchmarks.ps1`
   - Full Gate Pipeline: `powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/verify-m2.ps1`
