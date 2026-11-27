# Industrial Empire — Automation & Control Architecture (M4 / 0.5.0)

> **Scope & Disclaimer:** Inspired by IEC 61131-3 Function Block Diagrams (FBD), deterministic PLC scan cycles, and ISA-101 High-Performance HMI design for **offline entertainment simulation**. This system is **not** a certified industrial PLC runtime or safety-rated control system.

## 1. Architectural Separation (Pure .NET Core vs Godot Presentation)

```mermaid
flowchart LR
    Proj["IndustrialProject (Single Source of Truth)<br/>Equipments + PLCs + Connections + FBD Programs"]
    Comp["ProjectToAutomationCompiler"]
    Reg["SignalRegistry<br/>(O(1) Flat Arrays + Quality + Forces)"]
    FbdComp["FbdProgramCompiler<br/>(Static Checks + Cycle Guard + Kahn Sort)"]
    Engine["AutomationExecutionEngine<br/>(Multi-PLC Multi-Hz 8-Phase Scan)"]
    ISC["M2 HydraulicSimulationEngine<br/>(Sparse GGA/PDA + Mass/Energy Audit)"]
    Alarms["AutomationAlarmManager &<br/>Bounded Trends"]
    Godot["Godot 4.7.2 Presentation<br/>(AIR 3D + FBD Canvas + ISA-101 HMI)"]

    Proj --> Comp
    Comp --> Reg
    Comp --> FbdComp
    Comp --> ISC
    FbdComp --> Engine
    Reg <--> Engine
    Engine <--> ISC
    Engine --> Alarms
    Engine -. "Read-only telemetry &<br/>explicit operator commands" .-> Godot
    Godot -. "Transactional edits" .-> Proj
```

- **`src/IndustrialEmpire.Core/Automation/`** (Zero Godot or database references):
  - `AutomationTypesAndSignals.cs`: Typed signal values (`Bool`, `Int`, `Real`), explicit signal quality (`Good`, `Uncertain`, `BadDisconnected`, `BadSensorFault`, `BadOverflow`, `ForcedTest`), `VirtualPlcHardwareSpec`, `SignalRegistry` (slot-indexed O(1) arrays), and `ActuatorArbitrationRecord`.
  - `FunctionBlockLibraryAndProgram.cs`: Complete initial library of **36 Function Blocks** across **10 categories**, `FbdProgramDefinition`, `FbdBlockNode`, `FbdWire`, and `FbdBlockCatalog`.
  - `FbdProgramCompiler.cs`: Static validator & compiler producing flat pre-indexed `CompiledFbdPlan` (zero graph traversal during scan) + `TransactionalFbdEditor` (150-step Undo/Redo).
  - `AutomationExecutionEngine.cs`: Multi-PLC multi-frequency co-simulation engine, 8-phase scan cycle, Manual/Auto/Fault arbitration, `AutomationAlarmManager`, bounded trend queues, and deterministic `AutomationEngineSnapshot` + SHA-256 digest.
- **`src/IndustrialEmpire.Application/Automation/`**:
  - `AutomationStrategiesAndLibrary.cs`: 6 assisted strategies (`STR-01`–`STR-06`) generating genuine editable FBD programs + reusable `FbdProgramTemplate` library with strict tag remapping.
  - `AutomationChallenges.cs`: 7 open-ended Automation Challenges (`A01`–`A07`) evaluated against real PLC + ISC physics.
  - `AutomationBenchmarkFactory.cs`: Automated Showcase, headless stress plants (`100`–`10,200` blocks), and integrated scale plants (`25`–`1,000` equipments).
- **`src/IndustrialEmpire.Game/scripts/`**:
  - `FbdEditorCanvasControl.cs`: Interactive 2D visual FBD graph editor with live Online Monitoring badges.
  - `HmiTrendChartControl.cs`: ISA-101 muted historical trend plot.
  - `AutomationWorkspacePanel.cs`: Integrated FBD Editor, ISA-101 Supervisory HMI, Commissioning Force panel, and A01–A07 Challenge Evaluator.
  - `Main.M4Automation.cs`: Co-simulation integration, fixed-step accumulator, Visual QA captures, video frame capture, and integrated benchmarks.

## 2. Deterministic 8-Phase PLC + ISC Scan Cycle

Every co-simulation tick (`dt = 0.5 s` default, independent of rendering FPS and camera LOD):
1. **Read Physical Process Signals:** Populate `SignalRegistry` physical slots from authoritative `HydraulicNetworkRuntime` tanks, pumps, valves, pressures, flows, and electrical kW.
2. **Input Image Snapshot (PIIT):** Each controller due to scan (sorted deterministically by `ControllerId`, using its own `ScanHz` accumulator) copies its referenced read tags into `InputImage[]`, guaranteeing consistent input readings throughout the entire scan.
3. **Previous-State Capture & Topological Evaluation:** Save `ValueSlots` -> `PreviousValueSlots` (enabling legitimate stateful feedback through memory/timer/counter/PID blocks without combinational paradoxes) and iterate the flat `CompiledBlockStep[]` array with zero heap allocations.
4. **Stateful Block Memory Update:** Advance `TON`/`TOF`/`TP` elapsed timers, `CTU`/`CTD` counters, `SR`/`RS` latches, `R_TRIG`/`F_TRIG` edges, `Z_DELAY`, hysteresis, and Discrete PID (`clamping` anti-windup, derivative-on-PV, bumpless Manual↔Auto transfer).
5. **Output Image Formation (PIOT) & Stop Policies:** Write actuator outputs to `OutputImage` (or apply `SafeFallback` / `HoldLast` if controller is in `STOP` or `FAULT`).
6. **Deterministic Arbitration:** Resolve every actuator output explicitly across:
   - Equipment `MANUAL` mode (operator wins; PLC commands explicitly rejected & logged),
   - Concurrent multi-PLC writers on the same output tag (rejected to safe fallback; zero silent last-writer-wins),
   - Controller `MANUAL` mode or bad output quality (`BadOverflow`/`BadDisconnected` -> safe fallback),
   - Accepted `AUTO` commands enqueued into `HydraulicSimulationEngine`.
7. **Authoritative Hydraulic Step:** Advance M2 ISC (`StepOneTick()`) with mass/energy conservation audit.
8. **Publish Signals, Trends & Alarms:** Update post-tick `SignalRegistry`, record bounded analog trend samples (`90` samples/tag), and evaluate deterministic `AutomationAlarmManager` state machine (`ActiveUnacked` / `ActiveAcked` / `ClearedUnacked` / `Normalized`, with deduplication & bounded `250`-entry history).

## 3. Virtual Controller Catalog & Persistence

Three fictional virtual controllers (*Vetor Automação*) live directly in `content/equipment/industrial_catalog_v1.json` (`29` total catalog items, `catalogRevision: "1.1.0"`):

| Catalog ID | Model | I/O Capacity (DI/DO/AI/AO) | Scan Rate (Default / Max) | Max Blocks |
| :--- | :--- | :--- | :--- | :--- |
| `cat.plc.compact_vc100` | Vetor VC-100 Compacto | 16 / 12 / 4 / 2 | 2 Hz / 5 Hz | 64 |
| `cat.plc.modular_vc300` | Vetor VC-300 Modular | 48 / 32 / 16 / 8 | 5 Hz / 10 Hz | 256 |
| `cat.plc.rack_vc500` | Vetor VC-500 Rack Industrial | 128 / 96 / 48 / 24 | 10 Hz / 20 Hz | 1,024 |

- **Editable Project (`0.5.0-m4-project`):** Persists equipment, pipes, PLCs, `ControllerConfigs`, and `Programs` cleanly while preserving full backward loading of M3 (`0.4.0-m3-project`).
- **Execution Snapshot (`0.5.0-m4-automation-snapshot`):** Persists exact `BlockRuntimeState` buffers (active timers, counters, PID integrators), controller scan accumulators, equipment Manual/Auto overrides, alarms, and the embedded M2 `HydraulicEngineSnapshot` for **bit-identical post-load continuation**.
- **Unified Compatibility Loader (`ProjectJsonStore.LoadAnyCompatible`):** Detects and loads M0 (`0.1.0-experimental`), M2 (`0.3.0-m2-hydraulic`), M3 (`0.4.0-m3-project`), M4 Project (`0.5.0-m4-project`), and M4 Snapshot (`0.5.0-m4-automation-snapshot`).
