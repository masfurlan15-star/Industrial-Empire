#!/usr/bin/env python3
"""Aggregates real M1 Godot benchmark JSON logs into reports/benchmarks/M1_BENCHMARK_SUMMARY.md."""

from __future__ import annotations

import json
import statistics
from pathlib import Path


def main() -> int:
    repo_root = Path(__file__).resolve().parents[2]
    raw_dir = repo_root / "reports" / "benchmarks" / "raw"
    out_path = repo_root / "reports" / "benchmarks" / "M1_BENCHMARK_SUMMARY.md"

    files = sorted(raw_dir.glob("*.json"))
    if not files:
        print("No benchmark JSON files found in reports/benchmarks/raw/")
        return 1

    records = {p.stem: json.loads(p.read_text(encoding="utf-8")) for p in files}
    sample = next(iter(records.values()))

    lines = [
        "# M1 Performance Benchmark Summary — Reference Hardware",
        "",
        f"- **Engine:** Godot `{sample.get('engineVersion', 'unknown')}`",
        f"- **GPU Adapter Reported by Engine:** `{sample.get('gpuAdapter', 'unknown')}`",
        "- **CPU / RAM:** Intel Core i5-1135G7 (4C/8T) • ~8 GB RAM (7.74 GiB usable)",
        "- **VSync:** Disabled during benchmark measurement to capture real frame-time ceiling & 1% low.",
        "- **Camera Motion:** Continuous smooth orbital/zoom sweep active on every run; Proposal A↔B live switch exercised on final 1080p primary run.",
        "",
        "## 1. Renderer Comparison (`1280×720`, Medium, Proposal A)",
        "",
        "| Renderer | Actual Res | Duration | Avg FPS | Median FPS | 1% Low FPS | Avg FT (ms) | P95 FT (ms) | Draw Calls | Triangles | Static RAM | VRAM | Load (ms) |",
        "|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|",
    ]

    for key in ("renderer_forward_plus_720p_med_a", "renderer_mobile_720p_med_a", "renderer_gl_compatibility_720p_med_a"):
        if key in records:
            r = records[key]
            lines.append(
                f"| `{r['rendererMethod']}` | {r['resolution']} | {r['measuredSeconds']}s | {r['avgFps']:.1f} | {r['medianFps']:.1f} | "
                f"{r['low1PercentFps']:.1f} | {r['avgFrameTimeMs']:.2f} | {r['p95FrameTimeMs']:.2f} | {r['drawCalls']} | "
                f"{r['primitivesTriangles']:,} | {r['staticRamMb']:.1f} MB | {r['videoMemMb']:.1f} MB | {r['loadTimeMs']:.0f} |"
            )

    lines.extend(
        [
            "",
            "## 2. Primary Sustained Benchmarks — 3 × 60s Runs (`forward_plus` Renderer, Medium, Proposal A)",
            "",
            "| Requested Res | Actual Res (Avg across 3 runs) | Mean Avg FPS | Mean Median FPS | Mean 1% Low FPS | Mean P95 FT (ms) | Draw Calls | Triangles | Peak Static RAM | Peak VRAM |",
            "|---|---|---:|---:|---:|---:|---:|---:|---:|---:|",
        ]
    )

    for res in ("1280x720", "1600x900", "1920x1080"):
        group = [records[k] for k in sorted(records.keys()) if k.startswith(f"primary_forward_plus_{res}_med_a_r")]
        if not group:
            continue
        actual_res = group[0]["resolution"]
        lines.append(
            f"| `{res}` | `{actual_res}` ({len(group)}×{group[0]['measuredSeconds']:.0f}s) | "
            f"{statistics.mean(x['avgFps'] for x in group):.1f} | "
            f"{statistics.mean(x['medianFps'] for x in group):.1f} | "
            f"{statistics.mean(x['low1PercentFps'] for x in group):.1f} | "
            f"{statistics.mean(x['p95FrameTimeMs'] for x in group):.2f} | "
            f"{group[0]['drawCalls']} | {group[0]['primitivesTriangles']:,} | "
            f"{max(x['staticRamMb'] for x in group):.1f} MB | {max(x['videoMemMb'] for x in group):.1f} MB |"
        )

    lines.extend(
        [
            "",
            "## 3. Quality Presets, Proposal B & Compatibility 1080p Comparison",
            "",
            "| Scenario ID | Renderer | Proposal | Quality | Actual Res | Duration | Avg FPS | Median FPS | 1% Low FPS | P95 FT (ms) | Draw Calls | Triangles |",
            "|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|",
        ]
    )

    for key in (
        "preset_forward_plus_1600x900_low_a",
        "primary_forward_plus_1600x900_med_a_r1",
        "preset_forward_plus_1600x900_high_a",
        "proposal_b_forward_plus_1600x900_med",
        "proposal_b_forward_plus_1600x900_high",
        "proposal_b_forward_plus_1080p_med",
        "compat_gl_1080p_med_a",
    ):
        if key in records:
            r = records[key]
            lines.append(
                f"| `{key}` | `{r['rendererMethod']}` | {r['proposal']} | {r['qualityPreset']} | {r['resolution']} | {r['measuredSeconds']}s | "
                f"{r['avgFps']:.1f} | {r['medianFps']:.1f} | {r['low1PercentFps']:.1f} | {r['p95FrameTimeMs']:.2f} | "
                f"{r['drawCalls']} | {r['primitivesTriangles']:,} |"
            )

    lines.extend(["", "## 4. Complete Individual Runs Inventory", ""])
    lines.append("| Run ID | Renderer | Proposal | Quality | Res | Dur | Avg FPS | 1% Low | Switch? |")
    lines.append("|---|---|---|---|---|---:|---:|---:|---|")
    for key, r in sorted(records.items()):
        lines.append(
            f"| `{key}` | `{r['rendererMethod']}` | {r['proposal']} | {r['qualityPreset']} | {r['resolution']} | "
            f"{r['measuredSeconds']}s | {r['avgFps']:.1f} | {r['low1PercentFps']:.1f} | {r['includedProposalSwitch']} |"
        )

    out_path.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(f"BENCHMARK_SUMMARY=PASS ({len(records)} runs -> {out_path.relative_to(repo_root).as_posix()})")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
