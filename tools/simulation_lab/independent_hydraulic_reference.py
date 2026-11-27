#!/usr/bin/env python3
"""
Independent external mathematical reference solver (pure Python 3 stdlib, zero shared C# code)
for cross-checking Industrial Empire M2 Hydraulic Core against analytical & independent
Darcy-Weisbach (Colebrook-White + Churchill), centrifugal pump operating points,
parallel pumps, and branched manifold networks.
"""

from __future__ import annotations

import json
import math
import sys
from pathlib import Path

G = 9.80665
RHO = 998.2
NU = 1.004e-6


def colebrook_white_f(re: float, eps_over_d: float) -> float:
    """Exact implicit Colebrook-White friction factor solved via fixed-point iteration."""
    if re <= 2000.0:
        return 64.0 / max(re, 1.0)
    f = 0.02
    for _ in range(40):
        rhs = -2.0 * math.log10(eps_over_d / 3.7 + 2.51 / (re * math.sqrt(f)))
        f = 1.0 / (rhs * rhs)
    return f


def pipe_headloss_cw(q: float, length: float, d: float, eps: float, k_minor: float) -> float:
    area = 0.25 * math.pi * d * d
    v = abs(q) / area
    re = v * d / NU
    f = colebrook_white_f(re, eps / d)
    hl = (f * (length / d) + k_minor) * (v * v) / (2.0 * G)
    return hl if q >= 0 else -hl


def solve_scalar_bisect(fn, lo: float, hi: float, iters: int = 100) -> float:
    flo = fn(lo)
    for _ in range(iters):
        mid = 0.5 * (lo + hi)
        fmid = fn(mid)
        if flo * fmid <= 0:
            hi = mid
        else:
            lo = mid
            flo = fmid
    return 0.5 * (lo + hi)


def ref_h03_two_reservoirs() -> dict:
    # H03: RES-HIGH (35m) -> PIPE-1 (60m, DN150, K=1.25) -> J-MID (z=5m) -> PIPE-2 (60m, DN150, K=1.25) -> RES-LOW (15m)
    # Total L = 120m, K = 2.5, deltaH = 20m
    q = solve_scalar_bisect(lambda x: pipe_headloss_cw(x, 120.0, 0.15, 4.5e-5, 2.5) - 20.0, 1e-6, 1.0)
    h_mid = 35.0 - pipe_headloss_cw(q, 60.0, 0.15, 4.5e-5, 1.25)
    p_mid_pa = RHO * G * (h_mid - 5.0)
    return {
        "scenario": "H03",
        "method": "Colebrook-White exact bisection",
        "flow_m3s": q,
        "midpoint_head_m": h_mid,
        "midpoint_gauge_pa": p_mid_pa,
    }


def ref_h04_pump_operating_point() -> dict:
    # H04 at t=0: TK-01 vol=15m3 (A=5.3092915845667505 -> H1 = 2.8252357m),
    # TK-02 z=12m, vol=4m3 (-> H2 = 12 + 0.753396m = 12.753396m), static lift = 9.92816m
    # Pump: H0=42, Qr=0.025, Hr=30, n=2 => r = 12 / 0.025^2 = 19200
    # Suction pipe (6m, K=1.0) + CV-01 (K=1.5) + V-02 (gate open, K=0.3) + Discharge pipe (60m, K=2.2)
    area_tk = 5.3092915845667505
    h1 = 15.0 / area_tk
    h2 = 12.0 + 4.0 / area_tk
    r_pump = (42.0 - 30.0) / (0.025 ** 2)

    def residual(q: float) -> float:
        h_pump = 42.0 - r_pump * q * q
        hl_sys = (
            pipe_headloss_cw(q, 6.0, 0.15, 4.5e-5, 1.0)
            + pipe_headloss_cw(q, 0.3, 0.15, 0.0, 1.5)  # CV-01 minor loss K=1.5
            + pipe_headloss_cw(q, 0.3, 0.15, 0.0, 0.3)  # V-02 open K=0.3
            + pipe_headloss_cw(q, 60.0, 0.15, 4.5e-5, 2.2)
        )
        return (h1 + h_pump - hl_sys) - h2

    q = solve_scalar_bisect(residual, 1e-5, 0.08)
    h_pump = 42.0 - r_pump * q * q
    p_hyd_w = RHO * G * q * h_pump
    return {
        "scenario": "H04",
        "method": "Pump-System curve Colebrook-White intersection at t=0",
        "flow_m3s": q,
        "pump_head_m": h_pump,
        "hydraulic_power_w": p_hyd_w,
    }


def ref_h05_parallel_pumps() -> dict:
    # Two identical pumps in parallel from RES-SUC (2m) to RES-DIS (22m)
    # Each branch flow = q_each; common trunk flow = 2 * q_each
    r_pump = (42.0 - 30.0) / (0.025 ** 2)

    def residual(q_each: float) -> float:
        h_pump = 42.0 - r_pump * q_each * q_each
        hl_branch = pipe_headloss_cw(q_each, 5.0, 0.15, 4.5e-5, 0.8) + pipe_headloss_cw(q_each, 0.3, 0.15, 0.0, 1.5)
        hl_trunk = pipe_headloss_cw(2.0 * q_each, 95.0, 0.15, 4.5e-5, 2.5)
        return (2.0 + h_pump - hl_branch - hl_trunk) - 22.0

    q_each = solve_scalar_bisect(residual, 1e-5, 0.06)
    return {
        "scenario": "H05",
        "method": "Symmetric parallel pump Colebrook-White intersection",
        "per_pump_flow_m3s": q_each,
        "total_trunk_flow_m3s": 2.0 * q_each,
        "pump_head_m": 42.0 - r_pump * q_each * q_each,
    }


def ref_h07_branched() -> dict:
    # H07: RES-MAIN (38m) -> TRUNK (80m, DN200, K=1.5) -> J-MAN (z=2m)
    #   Branch A (55m, DN125, K=2.0) -> DEM-A (z=2m, Q=0.016, P_req=140kPa -> H_req=16.29m)
    #   Branch B (70m, DN125, K=2.0) -> DEM-B (z=15m, Q=0.012, P_req=140kPa -> H_req=29.29m)
    # Check full delivery: Q_trunk = 0.028 m3/s
    q_a, q_b = 0.016, 0.012
    q_trk = q_a + q_b
    h_man = 38.0 - pipe_headloss_cw(q_trk, 80.0, 0.20, 4.5e-5, 1.5)
    h_a = h_man - pipe_headloss_cw(q_a, 55.0, 0.125, 4.5e-5, 2.0)
    h_b = h_man - pipe_headloss_cw(q_b, 70.0, 0.125, 4.5e-5, 2.0)
    return {
        "scenario": "H07",
        "method": "Analytical branched Colebrook-White verification",
        "trunk_flow_m3s": q_trk,
        "manifold_head_m": h_man,
        "dem_a_head_m": h_a,
        "dem_b_head_m": h_b,
        "dem_a_gauge_bar": (RHO * G * (h_a - 2.0)) * 1e-5,
        "dem_b_gauge_bar": (RHO * G * (h_b - 15.0)) * 1e-5,
    }


def main() -> int:
    results = {
        "tool": "Independent Python 3 Colebrook-White Reference Solver",
        "constants": {"g": G, "rho": RHO, "nu": NU},
        "references": {
            "H03": ref_h03_two_reservoirs(),
            "H04": ref_h04_pump_operating_point(),
            "H05": ref_h05_parallel_pumps(),
            "H07": ref_h07_branched(),
        },
    }
    print(json.dumps(results, indent=2))
    if len(sys.argv) > 1:
        out = Path(sys.argv[1])
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_text(json.dumps(results, indent=2), encoding="utf-8")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
