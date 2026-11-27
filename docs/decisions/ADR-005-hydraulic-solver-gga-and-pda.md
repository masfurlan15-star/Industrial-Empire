# ADR-005 — M2 Hydraulic Network Solver: Sparse RCM LDL^T Global Gradient Algorithm + Wagner PDA + Event-Driven Tank Integration

- **Status:** Accepted (M2 Industrial Simulation Core `0.3.0`)
- **Date:** 2026-11-27
- **Author:** Google Antigravity (Gemini 4 Neon, Extra)
- **Related Decisions:** `DEC-005`, `DEC-009`, `DEC-015`, `ADR-002`, `ADR-004`

## Context
M2 (`0.3.0`) requires a deterministic, pure `.NET 8` hydraulic simulation engine capable of solving arbitrary pressurized industrial water networks (series, parallel, branched, looped recirculation, multi-tank, pumps, control/check valves, consumers) with strict mass conservation, real-time interactive performance, headless CLI scalability up to `1,000–2,500` equipments (including large single coupled networks), and clean integration into the approved AIR 3D presentation layer.

## Alternatives Considered
1. **Hardy Cross Loop Method:**
   - *Rejected:* Requires explicit fundamental loop basis construction, converges slowly (linearly) on large looped networks, handles pumps/PDA awkwardly, and is brittle under dynamic valve closures.
2. **Demand-Driven Analysis (DDA) with Dense Gaussian Elimination & Large `1e12` Closed-Valve Resistance:**
   - *Rejected:* Dense $O(N^3)$ matrices explode past 200 nodes; DDA fabricates negative pressures (`-10,000 m`) when valves close or pumps trip instead of reducing delivered flow; `1e12` fake resistances destroy Jacobian conditioning and inject ghost leakage across closed valves.
3. **Importing External Native EPANET C DLL:**
   - *Rejected:* Violates pure managed `.NET 8` Core simplicity, complicates cross-platform deterministic snapshotting, couples domain state to C globals, and creates FFI/packaging overhead.
4. **Pure C# Todini-Pilati Global Gradient Algorithm (GGA) + Sparse RCM `LDL^T` + Churchill Friction + Wagner PDA + Topological Valve/Tank Boundaries (Chosen):**
   - Exact direct SPD sparse solve (`SparseLdltSolver.cs`) with symbolic pattern caching -> zero dense matrices, deterministic floating-point order, quadratic Newton convergence (`2–3.2` iterations/tick typical).
   - Churchill (1977) + deep-laminar Hagen-Poiseuille -> $C^1$-smooth strictly positive derivative at $Q = 0$.
   - Topological removal of closed valves/offline pumps + active-set check valves + connected-component decomposition -> zero singular matrices, zero ghost leakage.
   - Wagner (1988) PDA with band-crossing safeguard (`OL-011`) -> physically honest unmet-demand accounting when pressure drops.
   - Event-driven tank sub-stepping -> zero silent volume clamps, cumulative mass conservation at `~1e-12` to `1e-15 m³`.
   - Persistence evolved conservatively to `0.2.0-m2-experimental` JSON (with verified `0.1.0-m0-experimental` read compatibility and warm-start vector persistence for bit-identical continuation, `OL-010`); SQLite remains deferred until campaign/ledger scale justifies a dedicated persistence ADR.

## Evidence
- **56/56 automated xUnit tests PASS** (`19` Core + `37` Integration) including `< 0.8%` agreement against independent Python implicit Colebrook-White (`H03`, `H04`, `H05`, `H07`), `2,000`-tick zero-drift endurance, FPS independence, bit-for-bit save/load continuation, and convergence-failure rollback.
- **Headless Release Benchmarks (`reports/benchmarks_m2/m2_headless_benchmarks.csv`):**
  - `COUPLED_0500eq` (`1` single coupled network: `301` nodes, `313` links): **`2.48 ms/tick`** (`202×` realtime, `massErr = 4.5E-13 m³`).
  - `COUPLED_1000eq` (`1` single coupled network: `601` nodes, `625` links): **`5.97 ms/tick`** (`83.8×` realtime, `massErr = 1.1E-12 m³`).
  - `COUPLED_2500eq` (`1` single coupled network: `1,501` nodes, `1,563` links): **`15.83 ms/tick`** (`31.6×` realtime, `massErr = 3.4E-12 m³`).
  - `IND_2500eq` (`250` independent networks: `1,750` nodes, `1,500` links): **`12.26 ms/tick`** (`40.8×` realtime, `massErr = 2.5E-14 m³`).

## Decision
Adopt the pure `.NET 8` Sparse RCM `LDL^T` GGA + Wagner PDA + Event-Driven Tank Engine (`IndustrialEmpire.Core.Hydraulics`) as the foundational physical simulation core for Industrial Empire (`0.3.0`), retaining experimental versioned JSON persistence (`0.2.0-m2-experimental`) for M2.

## Consequences
- **Positive:** Machine-precision mass conservation, deterministic replay & bit-identical save/load continuation, linear-like sparse scaling across 1,500+ coupled nodes, and clean `IProcessSignalSource` ready for M4 Virtual PLC.
- **Trade-offs / Limits:** Transient water hammer, thermal/compressible effects, and certified cavitation remain out of scope; GC allocations per tick (`~214 KB/tick` on `500` eq coupled) can be pooled further in M3+ if faster-than-100× headless campaign batching becomes necessary.
