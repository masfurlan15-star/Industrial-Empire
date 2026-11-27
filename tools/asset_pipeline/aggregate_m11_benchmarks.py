#!/usr/bin/env python3
"""Aggregates all M1.1 scalability benchmark JSON logs into reports/benchmarks_m1_1/M1_1_BENCHMARK_SUMMARY.md."""

from __future__ import annotations

import json
import statistics
from pathlib import Path


def row(r: dict, label: str) -> str:
    lod = f"{r['lod0Count']}/{r['lod1Count']}/{r['lod2Count']}/{r['lod3Count']}"
    return (
        f"| `{label}` | `{r['rendererMethod']}` | {r['scenario']} ({r['equipmentCount']}) | {r['renderMode']} | "
        f"{r['resolution']} {r['qualityPreset']} | {r['avgFps']:.1f} | {r['medianFps']:.1f} | {r['low1PercentFps']:.1f} | "
        f"{r['p95FrameTimeMs']:.2f}/{r['p99FrameTimeMs']:.2f} | {r['drawCalls']} | {r['primitivesTriangles']:,} | "
        f"{lod} | {r['staticRamMb']:.1f}/{r['videoMemMb']:.0f} MB | {r['loadTimeMs']:.0f} ms |"
    )


def main() -> int:
    repo_root = Path(__file__).resolve().parents[2]
    raw_dir = repo_root / "reports" / "benchmarks_m1_1" / "raw"
    out_path = repo_root / "reports" / "benchmarks_m1_1" / "M1_1_BENCHMARK_SUMMARY.md"
    thermal_file = repo_root / "reports" / "benchmarks_m1_1" / "thermal_probe.txt"
    thermal = thermal_file.read_text(encoding="utf-8").strip() if thermal_file.exists() else "Not measured"

    files = sorted(raw_dir.glob("*.json"))
    if not files:
        print("No JSON benchmark files found in reports/benchmarks_m1_1/raw/")
        return 1

    rec = {p.stem: json.loads(p.read_text(encoding="utf-8")) for p in files}
    sample = next(iter(rec.values()))

    header = "| Run | Renderer | Scenario (Eq) | Render Mode | Res / Qual | Avg FPS | Med FPS | 1% Low | P95/P99 ms | Draws | Tris | LOD 0/1/2/3 | RAM/VRAM | Load |"
    sep = "|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---|---|---:|"

    lines = [
        "# M1.1 Scalability Benchmark Summary — Adaptive Industrial Realism (`0.2.1`)",
        "",
        f"- **Engine:** Godot `{sample.get('engineVersion', '')}` | **GPU:** `{sample.get('gpuAdapter', '')}`",
        "- **CPU / RAM:** Intel Core i5-1135G7 (4C/8T) • ~8 GB RAM | **VSync:** Disabled",
        f"- **Thermal Probe:** {thermal}",
        "",
        "## 1. Render Mode Ablation on S2 (100 Equipments, `1280×720`, Medium, Identical Camera & Seed)",
        "",
        header,
        sep,
    ]

    for k in (
        "triage_s2_tech_nodes_720p_med",
        "triage_s2_diorama_nodes_720p_med",
        "triage_s2_air_lod_nodes_720p_med",
        "triage_s2_air_instanced_720p_med",
    ):
        if k in rec:
            lines.append(row(rec[k], k))

    lines.extend(
        [
            "",
            "## 2. Primary Sustained Benchmarks — 3 × 60s Runs (`forward_plus`, AIR Hybrid Instanced, Medium)",
            "",
            "| Scenario | Res (3×60s) | Mean Avg FPS | Mean Med FPS | Mean 1% Low | Mean P95 / P99 ms | Draws | Tris | LOD 0/1/2/3 | Peak RAM / VRAM |",
            "|---|---|---:|---:|---:|---:|---:|---:|---|---|",
        ]
    )

    for prefix, title in (
        ("primary_s1_air_900p_med_r", "S1 (25 eq)"),
        ("primary_s2_air_900p_med_r", "S2 (100 eq)"),
        ("primary_s3_air_720p_med_r", "S3 (500 eq)"),
    ):
        grp = [rec[k] for k in sorted(rec.keys()) if k.startswith(prefix)]
        if not grp:
            continue
        g0 = grp[0]
        lod = f"{g0['lod0Count']}/{g0['lod1Count']}/{g0['lod2Count']}/{g0['lod3Count']}"
        lines.append(
            f"| **{title}** | `{g0['resolution']}` ({len(grp)}×60s) | "
            f"{statistics.mean(x['avgFps'] for x in grp):.1f} | "
            f"{statistics.mean(x['medianFps'] for x in grp):.1f} | "
            f"{statistics.mean(x['low1PercentFps'] for x in grp):.1f} | "
            f"{statistics.mean(x['p95FrameTimeMs'] for x in grp):.2f} / {statistics.mean(x['p99FrameTimeMs'] for x in grp):.2f} | "
            f"{g0['drawCalls']} | {g0['primitivesTriangles']:,} | {lod} | "
            f"{max(x['staticRamMb'] for x in grp):.1f} / {max(x['videoMemMb'] for x in grp):.0f} MB |"
        )

    lines.extend(
        [
            "",
            "## 3. Separated Conditions on S3 (Static vs Camera Sweep vs Selection vs Simultaneous State Updates)",
            "",
            "| Condition | Cam | Sel | State Rate | Avg FPS | 1% Low | P95 ms | State Driver ms | Visual Sync ms | Draws | Tris |",
            "|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|",
        ]
    )
    for k in (
        "cond_s3_static_720p_med",
        "rend_s3_forward_plus_720p_med",
        "cond_s3_selected_720p_med",
        "cond_s3_state25_720p_med",
        "cond_s3_state100_720p_med",
    ):
        if k in rec:
            r = rec[k]
            lines.append(
                f"| `{k}` | {r['cameraMode']} | {r['selectionActive']} | {int(r['stateUpdateFraction']*100)}% | "
                f"{r['avgFps']:.1f} | {r['low1PercentFps']:.1f} | {r['p95FrameTimeMs']:.2f} | "
                f"{r['avgStateDriverMs']:.3f} | {r['avgVisualSyncMs']:.3f} | {r['drawCalls']} | {r['primitivesTriangles']:,} |"
            )

    lines.extend(
        [
            "",
            "## 4. Multi-Resolution, Quality Presets & Large-Scale Stress Tests (S3 / S4 1,000 eq / S5 2,500 eq)",
            "",
            header,
            sep,
        ]
    )
    for k in (
        "rend_s3_forward_plus_720p_med",
        "rend_s3_compat_gl_720p_med",
        "res_s3_air_900p_low",
        "res_s3_air_900p_med",
        "res_s3_air_900p_high",
        "res_s3_air_1080p_med",
        "scale_s4_1000eq_fp_720p_med",
        "scale_s4_1000eq_fp_900p_low",
        "scale_s4_1000eq_compat_720p_med",
        "scale_s5_2500eq_fp_720p_low",
        "scale_s5_2500eq_compat_720p_low",
    ):
        if k in rec:
            lines.append(row(rec[k], k))

    out_path.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(f"M11_BENCHMARK_SUMMARY=PASS ({len(rec)} runs -> {out_path.relative_to(repo_root).as_posix()})")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
