# ADR-007 — Deterministic Virtual PLC / FBD Core, ISA-101 HMI, and M3/M4 Frame-Stability Architecture

- **Date:** 2026-11-27
- **Status:** Accepted (M4 0.5.0)
- **Deciders:** Engineering Lead (Antigravity) under user authorization for M4 Automation & Control
- **Related:** `ADR-005` (Sparse GGA/PDA Hydraulic Engine), `ADR-006` (Single-Source `IndustrialProject`), `DEC-017` (M3 Human Approval)

## 1. Context

Milestone M4 (`0.5.0`) introduces real programmable industrial automation into Industrial Empire: virtual PLCs (`VC-100`, `VC-300`, `VC-500`), typed signals/tags with explicit quality, a 36-block visual FBD language, deterministic multi-frequency co-simulation with the M2 hydraulic engine, Manual/Auto/Fault arbitration, ISA-101 High-Performance HMI, deterministic alarms, and Virtual Commissioning.

Simultaneously, the M3 baseline report recorded `1% low = 10.44 FPS` (`P95 = 73.91 ms`) on the `500 eq / 720p Medium` integrated test (`100` concurrent ISC networks on Intel Iris Xe). Before scaling further with live PLCs in M4, a mandatory profiling audit was executed to isolate exact per-subsystem frame-spike causes.

## 2. Profiling Evidence (M3 `500 eq / 720p Medium`, 100 ISC Networks)

Per-subsystem instrumentation (`reports/benchmarks_m4/m3_baseline_500eq_profile.json`) proved that physics was **not** the primary bottleneck (`10.94 ms` avg):
1. `EngineeringAssistant.Analyze`: **`42.36 ms` avg (`65.73 ms` max)** — ran `O(N²)` spatial overlap checks (`250,000` pairs) on every live simulation tick during static Test Mode.
2. `WorkspaceUiController.UpdateDerivedViews`: **`13.92 ms` avg (`20.58 ms` max)** — destroyed (`QueueFree`) and recreated `24` Assistant `Button`s, rebuilt BOM rich text, redrew 2D Flowsheet, and re-applied button styles on every tick even when those tabs were hidden.
3. `HybridWorldRenderer.EvaluateAndApplyLods`: **`44.47 ms` max spike** — rebuilt all dirty `MultiMesh` sectors in a single frame during camera sweeps.
4. `HybridWorldRenderer.SyncCompiledProjectHydraulicsToVisuals`: **`6.97 ms` avg** and **`52.97 MB`** total managed allocations in 18 s from recreating 500-entry `Dictionary` maps every tick.

## 3. Decisions

### D1 — Pure `.NET 8` Flat-Compiled FBD Execution Engine
- `src/IndustrialEmpire.Core/Automation/` remains 100% free of Godot/DB dependencies.
- `FbdProgramCompiler` validates types, required ports, tags, read-only outputs, concurrent writers, and PLC capacity, rejects combinational cycles while permitting stateful feedback via `PreviousValueSlots`, and emits a flat topological `CompiledBlockStep[]` plan (zero graph traversal or dictionary lookups per scan).
- Every co-simulation tick follows an explicit 8-phase scan cycle (PIIT -> flat steps -> stateful block memory -> PIOT/stop-policy -> Manual/Auto/Fault arbitration -> ISC hydraulic step -> post-step publish/trends/alarms), strictly decoupled from rendering FPS and camera LOD.
- Online editing compiles candidate drafts before promotion; failed compilations preserve the previous running program intact.
- Assisted strategies (`STR-01`–`STR-06`) generate genuine editable `FbdProgramDefinition` graphs executed by the exact same engine (no black-box shortcut path).

### D2 — ISA-101 High-Performance HMI & Explicit Commissioning Isolation
- HMI adopts muted dark-slate industrial surfaces (`#11161C`–`#1B232C`), reserving saturated accents exclusively for abnormal conditions, alarms, and active commissioning overrides.
- Virtual Commissioning signal forces are explicitly tagged `SignalQuality.ForcedTest`, surface a prominent amber warning banner, log an audit trail, and clear automatically upon exiting Commissioning Mode.

### D3 — Non-Destructive M3/M4 Frame-Stability Fixes
Without degrading hydraulic accuracy, mass conservation, visual quality, or determinism:
1. Skip `BomGenerator.Generate`, hidden right-panel tabs (`Flowsheet`, `BOM`, `Assistant`), and `O(N²)` spatial overlap checks during live simulation ticks (`skipSpatialOverlapCheck: true`).
2. Cache header highlight keys, inspector keys, BOM revision keys, and Assistant diagnostic signatures in `WorkspaceUiController`, updating only the lightweight live inspector readout (`< 0.8 ms`) during active ticks.
3. Reuse pre-allocated `_syncNodeMap`, `_syncTankMap`, `_syncLinkMap` and cached `HydraulicScenarioBundle` adapters in `HybridWorldRenderer`.
4. Amortize dirty `MultiMesh` sector rebuilds to at most `2` sectors per `0.10 s` LOD pass plus smooth `1`-sector drain on idle frames.

## 4. Measured Consequences

Re-running the exact same M3 `500 eq / 720p Medium` benchmark (`reports/benchmarks_m4/m3_optimized_500eq_profile.json`) proved:
- **`1% low FPS`:** `9.90 FPS` (M3 baseline `10.44 FPS`) -> **`22.02 FPS`** (**+122%**, surpassing the `>= 20 FPS` target)
- **`P95 Frame Time`:** `73.91 ms` -> **`29.215 ms`** (**-60.5%**)
- **`P99 Frame Time`:** `91.73 ms` -> **`38.889 ms`** (**-57.6%**)
- **`avg FPS`:** `32.66 FPS` -> **`37.36 FPS`**
- **`Assistant` / `UI` tick cost:** `42.36 + 13.92 = 56.28 ms` -> **`0.726 ms`** (**-98.7%**)
- **Mass Conservation:** `maxMassBalanceErrorM3 = 1.56E-14 m³` (`massConserved = true`, bit-for-bit physics fidelity preserved).
