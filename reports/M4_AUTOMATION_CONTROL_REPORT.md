# Industrial Empire — M4 Automation & Control Report (`0.5.0`)

> **Milestone Status:** **CANDIDATE FOR HUMAN REVIEW** (`0.5.0-m4`) — Technical verification **100% PASS** (`M4_VERIFY_ALL=PASS`, `80/80` xUnit tests). Do **not** begin M5 without explicit founder authorization.
> **Disclaimer:** Inspired by IEC 61131-3 Function Block Diagrams (FBD), deterministic PLC scan cycles, and ISA-101 High-Performance HMI principles for **offline PC entertainment simulation**. Not a certified industrial PLC or safety-rated control system.

---

## 1. Executive Summary & Governance

- **Formal M3 Human Approval Recorded (`DEC-017`):** Created `docs/decisions/M3_HUMAN_APPROVAL.md` anchored to preserved M3 checkpoint `350abab` (`c9da0ac`, tag `v0.4.0-m3-candidate`, backup SHA-256 `3cd161583e3f2d6136d248c287e4e26d2bf7f65ccb0be1ddd0bdede97b7ae16b`). All historical M0, M1, M1.1, M2, and M3 reports, tags, and backup archives remain 100% intact and verified.
- **Core Deliverable:** Industrial Empire now runs a genuine, deterministic, pure `.NET 8` programmable industrial automation system directly coupled to `IndustrialProject` (M3) and `HydraulicSimulationEngine` (M2):
  - Virtual PLC hardware family (`VC-100`, `VC-300`, `VC-500` — *Vetor Automação*) integrated into `content/equipment/industrial_catalog_v1.json` (`29` catalog items, BOM zero LOD duplication).
  - Visual FBD programming language (**36 Function Blocks across 10 categories** including Discrete PID with clamping anti-windup, derivative-on-PV, and bumpless Manual↔Auto transfer), static `FbdProgramCompiler`, flat compiled execution plans, 150-step Undo/Redo, and safe online edit promotion.
  - Deterministic multi-PLC multi-frequency 8-phase scan engine (FPS-independent & LOD-independent), explicit Manual/Auto/Multi-PLC/BadQuality arbitration, deterministic ISA-101 `AutomationAlarmManager`, bounded trend ring buffers, and Virtual Commissioning signal forcing with auto-clear on exit.
  - 6 Assisted Automation Strategies (`STR-01`–`STR-06`) generating genuine editable FBD programs, reusable template library with strict tag remapping, and 7 open-ended Automation Challenges (`A01`–`A07`).
  - Interactive Godot 4.7.2 .NET UI (`FbdEditorCanvasControl`, `HmiTrendChartControl`, `AutomationWorkspacePanel`) localized in PT-BR & EN.
- **Mandatory M3 `500 eq` Performance Audit & Frame-Stability Fix (Section 22):** Isolated and fixed all 4 frame-spike root causes (`EngineeringAssistant` per-tick `O(N²)` overlap check, hidden-tab UI destruction, per-tick dictionary allocations, and unamortized dirty `MultiMesh` sector rebuilds), lifting `500 eq / 720p Medium` **`1% low` from `9.90 FPS` (M3 historical `10.44 FPS`) to `22.02 FPS` (+122%)** and slashing **`P95` from `73.91 ms` to `29.22 ms` (-60.5%)** — surpassing the `>= 20 FPS` target with zero physics or visual degradation.

---

## 2. Architecture & Deterministic Execution

Full design documentation lives in `docs/architecture/AUTOMATION_CONTROL_ARCHITECTURE.md` and `docs/decisions/ADR-007-deterministic-plc-fbd-and-frame-stability.md`.

### 2.1 Pure `.NET 8` Core Isolation
`src/IndustrialEmpire.Core/Automation/` has zero Godot, UI, or database references (enforced by reflection test `CoreAssembly_MustNotReferenceGodotOrDatabasePackages`):
- `AutomationTypesAndSignals.cs`: Allocation-free `SignalValue` struct (`Bool`/`Int`/`Real`), explicit `SignalQuality` (`Good`, `Uncertain`, `BadDisconnected`, `BadSensorFault`, `BadOverflow`, `ForcedTest`), `NaN`/`Infinity` guard, `VirtualPlcHardwareSpec`, slot-indexed O(1) `SignalRegistry`, and `ActuatorArbitrationRecord`.
- `FunctionBlockLibraryAndProgram.cs`: Complete 36-block library across 10 categories (`InstrumentationAndIO`, `Logic`, `Comparison`, `Math`, `MemoryAndEdge`, `Timers`, `Counters`, `AnalogConditioning`, `Actuation`, `Control`).
- `FbdProgramCompiler.cs`: Validates port types, required inputs, tag existence, read-only output writes, concurrent writers, finite parameters, PLC I/O & block capacity, and combinational cycles (while permitting legitimate stateful feedback via `PreviousValueSlots` through `SR`/`RS`/`Z_DELAY`/`TON`/`TOF`/`TP`/`CTU`/`CTD`/`HYST`/`CTRL_ONOFF`/`PID`). Emits flat pre-indexed `CompiledBlockStep[]` in deterministic `(X, Y, BlockId)` topological order.
- `AutomationExecutionEngine.cs`: Executes the 8-phase co-simulation scan cycle (PIIT -> flat steps -> stateful memory -> PIOT/stop-policy -> Manual/Auto/Fault arbitration -> M2 ISC step -> post-step publish/trends/alarms), completely decoupled from rendering FPS and camera LOD.

### 2.2 Persistence & Backward Compatibility (`ProjectJsonStore.cs`)
- **Editable Project (`0.5.0-m4-project`):** Saves equipment, pipes, PLCs, `ControllerConfigs`, and FBD `Programs` cleanly while preserving full loading of M3 (`0.4.0-m3-project`).
- **Execution Snapshot (`0.5.0-m4-automation-snapshot`):** Persists exact `BlockRuntimeState` buffers (using auto-properties per `OL-015`), controller scan accumulators, equipment modes/manual overrides, alarms, and embedded M2 `HydraulicEngineSnapshot`. Verified **bit-identical SHA-256 continuation** when saving and reloading right in the middle of an active `TON` timer!
- **Unified Loader (`LoadAnyCompatible`):** Verified across all 5 formats: Legacy M0 (`0.1.0`), M2 (`0.2.0`), M3 Project (`0.4.0`), M4 Project (`0.5.0`), and M4 Execution Snapshot (`0.5.0`).

---

## 3. Mandatory M3 `500 eq` Performance Audit & Frame-Stability Fix (Before vs After)

Measured on reference hardware (**Windows 11 Pro, Intel Core i5-1135G7, 8 GB RAM, Intel Iris Xe Vulkan `forward_plus`**, `1280×720 Medium`, `500` equipments, `400` pipes, `100` concurrent ISC networks, sweeping camera):

| Metric | M3 Historical (`0.4.0`) | M4 Pre-Fix Profile (`m3_baseline_500eq_profile.json`) | M4 Post-Fix (`m3_optimized_500eq_profile.json`) | Delta (Pre -> Post) |
| :--- | ---: | ---: | ---: | ---: |
| **Average FPS** | `31.43` | `32.66` | **`37.36`** | **+14.4%** |
| **1% Low FPS** *(Target `>= 20`)* | `10.44` | `9.90` | **`22.02`** | **+122.4% (TARGET MET)** |
| **P95 Frame Time (ms)** | `76.67` | `73.91` | **`29.215`** | **-60.5%** |
| **P99 Frame Time (ms)** | — | `91.73` | **`38.889`** | **-57.6%** |
| `EngineeringAssistant.Analyze` (avg / max ms) | — | `42.36 / 65.73` | **`0.000 / 0.000`** *(live tick)* | **-100%** |
| `WorkspaceUiController` UI rebuild (avg / max ms) | — | `13.92 / 20.58` | **`0.726 / 1.669`** | **-94.8%** |
| `BOM + PFD` derivation (avg ms) | — | `2.24` | **`0.000`** *(hidden tabs)* | **-100%** |
| `LOD MultiMesh` max spike (ms) | — | `44.47` | **`30.92`** *(amortized `<=2` sectors)* | **-30.5%** |
| Managed Allocations (MB) | — | `52.97 MB` (18 s) | **`30.88 MB`** (20 s) | **-41.7%** |
| **ISC Mass Balance Error (m³)** | `0` (`True`) | `1.56E-14` (`True`) | **`1.56E-14` (`True`)** | **100% Preserved** |

---

## 4. Progressive Benchmarks (Headless & Integrated Godot + Live PLCs)

### 4.1 Headless Automation & Co-Simulation Benchmarks (`SimulationLab --m4-bench`, Release, `dt = 0.5 s`, `60` ticks)
Saved in `reports/benchmarks_m4/m4_headless_benchmarks.json` & `.csv` (`M4_HEADLESS_BENCH_STATUS=PASS`):

| Benchmark | PLCs | FBD Blocks | Signals | Compile (ms) | Auto Avg (ms/t) | Hyd Avg (ms/t) | Total P95 (ms/t) | Det / MassOk |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | :---: |
| `LOGIC_001c_102b` | 1 | 102 | 10 | 1.6 | **0.017** | — | **0.021** | **True** |
| `LOGIC_010c_1020b` | 10 | 1,020 | 100 | 32.3 | **0.554** | — | **1.149** | **True** |
| `LOGIC_050c_5100b` | 50 | 5,100 | 500 | 133.0 | **2.875** | — | **5.816** | **True** |
| `LOGIC_100c_10200b` | 100 | **10,200** | 1,000 | 387.6 | **3.821** | — | **9.771** | **True** |
| `COSIM_0025eq` | 1 | 7 | 90 | 28.1 | **0.120** | 0.794 | **0.695** | **True** |
| `COSIM_0100eq` | 2 | 14 | 360 | 1.4 | **0.209** | 1.199 | **2.203** | **True** |
| `COSIM_0500eq` | 10 | 70 | 1,800 | 20.0 | **1.428** | 5.634 | **14.464** | **True** |
| `COSIM_1000eq` | 20 | 140 | 3,600 | 29.8 | **1.298** | 6.066 | **14.711** | **True** |

### 4.2 Integrated Godot 4.7.2 .NET Vulkan `forward_plus` Automated Plants (`run-m4-benchmarks.ps1`)
Saved in `reports/benchmarks_m4/m4_integrated_benchmarks.csv` & `integrated_raw/*.json` (`M4_INTEGRATED_BENCH_STATUS=PASS`):

| Run | Equipments | PLCs | Signals | Scans | Res / Qual | Compile | Avg FPS | **1% Low FPS** | **P95 ms** | Draws | MassOk |
| :--- | ---: | ---: | ---: | ---: | :--- | ---: | ---: | ---: | ---: | ---: | :---: |
| `m4_01_auto_25eq_900p_med` | 26 | 1 | 90 | 43 | `1600×900` Med | 63.66 ms | **36.80** | **25.21** | 32.43 ms | 106 | **True** |
| `m4_02_auto_100eq_720p_med` | 102 | 2 | 360 | 150 | `1280×720` Med | 45.59 ms | **42.19** | **30.64** | 26.39 ms | 182 | **True** |
| `m4_03_auto_500eq_720p_med` | 510 | 10 | 1,800 | 750 | `1280×720` Med | 96.61 ms | **35.95** | **26.97** | 29.28 ms | 221 | **True** |
| `m4_04_auto_1000eq_720p_low` | **1,020** | **20** | **3,600** | **1,500** | `1280×720` Low | 65.63 ms | **44.45** | **31.25** | 25.00 ms | 284 | **True** |

---

## 5. Automated Testing, Visual QA & Verification Gates

- **xUnit Suite (`80/80` PASS, 0 warnings, 0 errors):**
  - `IndustrialEmpire.Core.Tests` (`32/32`): Preserved M0/M1.1/M2/M3 tests + 6 new M4 tests (`SignalRegistry`, compiler errors/cycles/capacity, logic/math/div-by-zero, timers/counters/edges/FPS independence, Discrete PID anti-windup/bumpless, safe online edit promotion).
  - `IndustrialEmpire.Integration.Tests` (`48/48`): Preserved M0–M3 tests + 6 new M4 integration tests (automated showcase + BOM zero LOD duplication, mid-timer save/load bit-identical continuation + M0/M2/M3/M4 compatibility, RUN/STOP/FAULT & deleted-equipment `BROKEN_AUTOMATION_TAG_REF` diagnostics, template remapping validation, **all 7 Challenges `A01`–`A07`**, and multi-frequency `2 Hz`+`5 Hz` FPS-independent determinism).
- **Master Verification Pipeline (`tools/automation/verify-m4.ps1`):** **`M4_VERIFY_ALL=PASS` (`109.88 s`)** chaining `verify-m3.ps1` -> `verify-m2.ps1` -> `verify-m1.1.ps1` -> `verify-m1.ps1` -> `verify-m0.ps1`, 80 xUnit tests, `SimulationLab --m4-bench`, Godot headless smoke (`GODOT_SMOKE_M4_AUTOMATION=True`), and all M4 Visual QA / benchmark artifacts.
- **Visual QA Pass 1 -> Pass 2 (`docs/art/VISUAL_QA.md`):** Captured and visually inspected `12` real `1600×900` PNGs in `reports/visual_qa_m4/` + 92-frame `1280×720` H.264 MP4 (`reports/visual_qa_m4/m4_automate_and_run.mp4`, `1.81 MB`). Caught and fixed clipped right-side FBD output labels, Tag Picker initialization order, solid overlay opacity, and safe non-valve challenge handling between Pass 1 and Pass 2.

| Gate | Status | Notes |
| :--- | :---: | :--- |
| M0–M3 Preservation & Formal M3 Approval (`DEC-017`) | **PASS** | `verify-m3` chained cleanly; all prior tags/backups/reports intact |
| Pure `.NET 8` Automation Core & Determinism | **PASS** | Zero Godot/DB deps; 80/80 xUnit; bit-identical mid-timer save/load |
| M3 `500 eq` Frame-Stability Fix (`1% low >= 20 FPS`) | **PASS** | `9.90 -> 22.02 FPS` (+122%); automated `510 eq + 10 PLCs` = `26.97 FPS` |
| Challenges `A01`–`A07` & Strategies `STR-01`–`STR-06` | **PASS** | All 7 challenges validated against real PLC + ISC hydraulics |
| Visual QA (12 PNGs + MP4) & PT-BR/EN UI | **PASS** | Pass 1 defects fixed & verified in Pass 2 |
| Windows Standalone `.exe` Export | **BLOCKED** | Godot `4.7.2.stable.mono` Export Templates (`~1.15 GB`) deferred per user policy |
| Human Review & Authorization for M5 | **PENDING** | Awaiting founder interactive testing and explicit sign-off |

---

## 6. Known Limitations (Honest Scope Boundaries)

1. **No Ladder / Structured Text (ST):** M4 intentionally implements FBD as the primary visual language; ST/Ladder remain future post-M4 options.
2. **Entertainment Simulation Fidelity:** Discrete PID, timers, and scan cycles are deterministic engineering gameplay abstractions, not certified IEC 61131-3 / SIL safety systems.
3. **No Real Hardware Protocols / Networked PLCs:** Offline virtual PLCs only (no Modbus/OPC-UA/S7 physical sockets).
4. **No M5 Economy/Management Yet:** Reference credits in catalog/BOM remain static informational values; company ledger, contracts, purchasing, and staff belong to M5.
5. **Windows Standalone `.exe` Export:** Remains `BLOCKED` pending user authorization to download Godot `4.7.2.stable.mono` Export Templates.
6. **Godot Debug Exit Warning:** Console exit logs `1 RID of type "CanvasItem"` / `2 ObjectDB instances` from Godot's C# shutdown order on UI tests (zero runtime leak during gameplay; tracked for polish).

---

## 7. Checkpoint, Clean Backup & M5 Model Recommendation

- **Git Checkpoint & Tag:** `3ca23fa` (`3ca23fae05e3d718c340016daa6a55960692262c`) / tag `v0.5.0-m4-candidate`
- **Clean Backup Archive:** `backups/IndustrialEmpire_M4_0.5.0_backup.zip` (`136.17 MB`, SHA-256 `a1d8410a2dab5c814965e673b92aa0aaba4efc104d33ada0e9ac9829acece093`)
- **M5 Recommendation (`docs/development/MODEL_POLICY.md`):** Recommend **Gemini 4 Neon / High** for M5 Business & Operations (`0.6.0`: company ledger, contracts, purchasing, client/supplier simulation, and campaign state reconciliation), reserving **Extra** only if complex multi-year economic equilibrium or ledger migration edge cases require deep invariant proofs.
