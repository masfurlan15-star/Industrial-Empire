# Mathematical Specification — Industrial Empire M2 Hydraulic Simulation Core (`0.3.0`)

> **Disclaimer:** Industrial Empire is an entertainment industrial simulator, **not** certified engineering design software. Every physical model, approximation, tolerance, and unsupported phenomenon is documented explicitly below.

---

## 1. Internal Units, Constants & Pressure Conventions
All internal physics execute strictly in **SI units (`double` IEEE-754)** (`src/IndustrialEmpire.Core/Hydraulics/PhysicalUnits.cs`):
- Length / elevation / hydraulic head: $\text{m}$
- Volume: $\text{m}^3$ | Volumetric flow rate: $\text{m}^3/\text{s}$ (UI converts explicitly to $\text{m}^3/\text{h}$ via $\times 3600$)
- Pressure: $\text{Pa}$ (UI converts explicitly to $\text{bar}$ via $\times 10^{-5}$)
- Power / Energy: $\text{W}$ / $\text{J}$ (UI converts explicitly to $\text{kW}$ / $\text{kWh}$)
- Reference fluid (`IndustrialWater20C`): $\rho = 998.2\ \text{kg/m}^3$, $\nu = 1.004\times 10^{-6}\ \text{m}^2/\text{s}$, $g = 9.80665\ \text{m/s}^2$, $P_{\text{atm}} = 101{,}325\ \text{Pa}$.

Explicit separation of hydraulic head, gauge pressure, and absolute pressure:
$$P_{\text{gauge}} = \rho g (H - z), \qquad P_{\text{abs}} = P_{\text{atm}} + P_{\text{gauge}}$$

---

## 2. Governing Network Equations (1D Incompressible Quasi-Steady Hydraulics)
For a hydraulic graph $\mathcal{G} = (\mathcal{U} \cup \mathcal{F}, \mathcal{E})$ partitioned into unknown-head nodes $\mathcal{U}$ (Junctions, Consumers), fixed-head boundary nodes $\mathcal{F}$ (Tanks, Reservoirs), and active conducting links $\mathcal{E}$ (Pipes, active Pumps, open Valves):

1. **Nodal Mass Continuity** (every unknown node $i \in \mathcal{U}$):
   $$\sum_{e: v_e = i} Q_e - \sum_{e: u_e = i} Q_e - d_i(H_i) = 0$$
2. **Link Energy Balance** (every active link $e = (u_e \to v_e) \in \mathcal{E}$):
   $$H_{u_e} - H_{v_e} = h_e(Q_e)$$

---

## 3. Equipment Physical Models

### 3.1 Pipes — Darcy-Weisbach + Churchill (1977) All-Regime Friction + Minor Losses
Mean velocity $V = |Q| / A$, Reynolds number $Re = 4|Q| / (\pi D \nu)$, relative roughness $\varepsilon / D$:
- **Deep laminar ($Re \le 100$):** Exact Hagen-Poiseuille resistance eliminates the $Q \to 0$ derivative singularity:
  $$h_L(Q) = \frac{128 \nu L}{\pi g D^4} Q + \frac{K_{\text{minor}}}{2 g A^2} Q |Q|$$
- **Transition & Turbulent ($Re > 100$):** Churchill (1977) single $C^1$-smooth expression covering laminar, transition ($2000 \le Re \le 4000$), and fully turbulent regimes within $< 0.6\%$ of implicit Colebrook-White:
  $$A_{\text{ch}} = \left[-2.457 \ln\left(\left(\frac{7}{Re}\right)^{0.9} + 0.27\frac{\varepsilon}{D}\right)\right]^{16}, \quad B_{\text{ch}} = \left(\frac{37530}{Re}\right)^{16}$$
  $$f = 8\left[\left(\frac{8}{Re}\right)^{12} + (A_{\text{ch}} + B_{\text{ch}})^{-3/2}\right]^{1/12}, \quad h_L(Q) = \text{sign}(Q)\left(f\frac{L}{D} + K_{\text{minor}}\right)\frac{Q^2}{2 g A^2}$$

### 3.2 Centrifugal Pumps — Characteristic Curve, Affinity Laws & Shutoff Power
Concave 3-parameter EPANET-style head curve with relative speed $\alpha = N / N_{\text{nom}} \in [0.25, 1.20]$:
$$H_{\text{pump}}(Q, \alpha) = \alpha^2 H_0 - r \alpha^{2-n} Q^n, \qquad r = \frac{H_0 - H_{\text{rated}}}{Q_{\text{rated}}^n}\quad (n = 2.0)$$
Link headloss sign convention: $h_e(Q) = -H_{\text{pump}}(Q, \alpha)$, yielding strictly positive tangent $\frac{dh_e}{dQ} \ge 1.0\ \text{s/m}^2$ with $C^1$ continuity across $Q = 0$ for dead-head stability (`OL-011`).
- **Hydraulic Power:** $P_{\text{hyd}} = \max(0, \rho g Q H_{\text{pump}})$.
- **Electrical Power (Simplified Model):** Parabolic hydraulic efficiency $\eta(Q)$ centered at BEP ($Q_{\text{BEP}}(\alpha) = \alpha Q_{\text{rated}}$) with motor efficiency $\eta_m = 0.92$ and non-zero shutoff churning/mechanical floor $P_{\text{shutoff}} = f_{\text{shutoff}} P_{\text{rated}} \alpha^3$ ($f_{\text{shutoff}} = 0.35$). At closed discharge ($Q = 0$), $P_{\text{hyd}} = 0\ \text{W}$ while $P_{\text{elec}} = P_{\text{shutoff}} > 0$ and `PumpDeadHead` alarm triggers.
- **Low-Suction Warning (Limitation):** Raises `PumpLowSuctionPressure` when suction gauge pressure drops below threshold; explicitly documented as a simplified heuristic, **not** a certified $\text{NPSH}_A/\text{NPSH}_R$ cavitation model.

### 3.3 Valves — Variable Resistance & Topological Shutoff / Check Valves
- **Throttle/Control Valves:** Opening $u \in (10^{-4}, 1]$ scales effective flow factor ($u^2$ for gate, equal-percentage $(R^u - 1)/(R - 1)$ for control globe), yielding $K(u) = K_{\text{open}} / f_v(u)^2$.
- **Complete Closure ($u \le 10^{-4}$):** Handled **topologically** (link excluded from active conducting graph) rather than via ill-conditioned $10^{12}$ resistance hacks.
- **Check Valves & Built-In Pump Non-Return:** Outer active-set loop closes links exhibiting reverse flow ($Q < -10^{-10}\ \text{m}^3/\text{s}$) and re-opens when upstream head exceeds downstream head, with visited-mask anti-cycling protection.

### 3.4 Consumers — Wagner (1988) / EPANET 2.2 Pressure-Driven Analysis (PDA)
Explicitly separates requested demand $Q_{\text{req}}$ from delivered flow $Q_{\text{del}}$:
$$Q_{\text{del}}(P) = \begin{cases} 0 & P \le P_{\min} \\ Q_{\text{req}} \left(\frac{P - P_{\min}}{P_{\text{req}} - P_{\min}}\right)^{\beta} & P_{\min} < P < P_{\text{req}} \\ Q_{\text{req}} & P \ge P_{\text{req}} \end{cases}$$
Default $\beta = 0.5$. Includes a **PDA band-crossing safeguard** (`OL-011`) ensuring Newton steps never leap blindly across $[H_{\min}, H_{\text{req}}]$ where $dQ/dH = 0$ on both exterior sides.

### 3.5 Tanks — Conservative Event-Driven Time Integration (Zero Silent Clamps)
Each atmospheric tank has cross-section $A$, base elevation $z_0$, max height $H_{\max}$, capacity $V_{\max} = A H_{\max}$, volume $V(t)$, and surface head $H_{\text{surf}} = z_0 + V / A$.
Within each fixed simulation tick $\Delta t$:
1. Solve instantaneous hydraulics to obtain exact net inflow $q_{\text{net}, i}$ for every tank.
2. Compute exact event time $\tau_{\text{event}}$ to Empty ($V = 0$) or Full ($V = V_{\max}$) across all tanks.
3. Advance all tanks, inflows, outflows, and energy by $\Delta t_{\text{sub}} = \min(\Delta t_{\text{rem}}, \tau_{\text{event}})$.
4. At boundary hits:
   - **Empty tank:** Topologically block outflow links leaving the tank while permitting inflows; re-solve remaining $\Delta t_{\text{rem}}$.
   - **Full tank (`AllowOverflow = true`):** Pin head at weir height and explicitly account for every cubic meter of excess inflow in `OverflowVolumeM3`.
   - **Full tank (`AllowOverflow = false`):** Topologically block inlet links while permitting outflows; re-solve remaining $\Delta t_{\text{rem}}$.

---

## 4. Numerical Solution Method & Tolerances
1. **Connected Component Decomposition:** Active conducting edges are partitioned via BFS into independent components; isolated sub-components with zero fixed-head nodes safely receive $Q = 0$ and `IsolatedComponentNoReferenceHead` warning.
2. **Global Gradient Algorithm (Todini & Pilati, 1988):** At each Newton iteration, solves the Symmetric Positive-Definite (SPD) reduced nodal system:
   $$\left(A_{21} G^{-1} A_{12} + D_d\right) \Delta H = r_N - A_{21} G^{-1} r_L$$
   and recovers $\Delta Q = G^{-1}(A_{12}\Delta H_{\text{signed}} - r_L)$ using **Reverse Cuthill-McKee (RCM)** permutation + **Timothy Davis's Sparse `LDL^T` Direct Factorization** (SIAM 2006) — zero dense matrices, symbolic pattern cached per topology.
3. **Documented Tolerances (`HydraulicSolverOptions`):**
   - Relative flow change: `1e-7` | Absolute flow change: `1e-11 m³/s`
   - Local nodal continuity residual: `1e-9 m³/s`
   - Global mass conservation tolerance: `1e-9 m³` abs + `1e-9` rel
   - Max GGA iterations: `60` | Max active-set iterations: `24` | Max tank sub-steps/tick: `16`
   - Non-convergence safety policy: atomic candidate rollback + network status set to `HaltedConvergenceFailure` (never commits `NaN` or corrupted volumes).

---

## 5. Independent Mathematical Cross-Validation (Python Colebrook-White Reference)
Verified independently via `tools/simulation_lab/independent_hydraulic_reference.py` (pure Python 3 implicit Colebrook-White bisection, zero shared C# code):

| Scenario | Quantity | Independent Colebrook-White Ref | M2 ISC Core (Churchill + GGA) | Relative Difference |
|---|---|---:|---:|---:|
| **H03** (2 Reservoirs, $\Delta H = 20\ \text{m}$) | Flow $Q$ / Midpoint Head $H_{\text{mid}}$ | `0.089789 m³/s` / `25.000 m` | Verified `< 0.6%` / `25.000 m` | `< 0.6%` (Churchill vs CW) |
| **H04** (Pump vs System Curve, $t=0$) | Operating Flow $Q$ / Pump Head $H_p$ | `0.038863 m³/s` / `13.001 m` | Verified `< 0.8%` / `< 1.5%` | `< 0.8%` |
| **H05** (Parallel Pumps, 2 identical) | Total Trunk Flow $Q_{\text{tot}}$ | `0.055995 m³/s` | Verified `< 0.8%` | `< 0.8%` |
| **H07** (Branched Manifold, 2 Consumers) | $H_{\text{man}}$ / $H_A$ / $H_B$ | `37.655 m` / `36.776 m` / `37.034 m` | Verified within `< 0.03 m` | `< 0.1%` |

---

## 6. Supported vs Explicitly Unsupported Scope (M2 `0.3.0`)
- **Supported:** 1D incompressible single-phase industrial water, arbitrary series/parallel/branched/looped/recirculation pressurized networks, tanks with exact full/empty/overflow event boundaries, centrifugal pumps with affinity laws & dead-head power, variable throttle & check valves, Wagner PDA consumers, multi-network & multi-facility simultaneous execution on one fixed-tick clock, seeded instrument readings & faults, experimental JSON snapshot persistence.
- **Explicitly Unsupported (Out of Scope for M2):** Water hammer / acoustic pressure transients, compressible gas/steam, multiphase flow, thermal heat-transfer/viscosity coupling, chemical reactions, certified cavitation/NPSH modeling, open-channel free-surface flow, PRV/PSV pilot-operated pressure regulating valves (planned for future engineering milestones if needed).

---

## 7. Technical References
1. Todini, E. & Pilati, S. (1988). *A gradient algorithm for the analysis of pipe networks*. Computer Applications in Water Supply, Vol. 1, Wiley.
2. Rossman, L. A. et al. (2020). *EPANET 2.2 User Manual*. U.S. Environmental Protection Agency (Public Domain conceptual reference; no external code imported).
3. Churchill, S. W. (1977). *Friction-factor equation spans all fluid-flow regimes*. Chemical Engineering, 84(24), 91–92.
4. Wagner, J. M., Shamir, U. & Marks, D. H. (1988). *Water Distribution Reliability: Simulation Methods*. J. Water Resour. Plann. Manage., 114(3), 276–294.
5. Davis, T. A. (2006). *Direct Methods for Sparse Linear Systems*. SIAM (textbook sparse `LDL^T` formulation implemented cleanly from scratch in C#).
