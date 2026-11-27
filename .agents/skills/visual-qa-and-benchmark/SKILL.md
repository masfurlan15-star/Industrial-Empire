---
name: visual-qa-and-benchmark
description: >-
  Run automated in-engine Visual QA screenshot captures, inspect real rendered
  Godot PNGs for PBR/geometry/UI defects, and execute sustained multi-renderer
  and multi-resolution benchmarks on reference hardware.
---

# Visual QA & Performance Benchmarking (M1+)

## Automated Visual QA Captures
1. Capture station proposals, UI (PT-BR/EN), and Low/Medium/High presets:
   `.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe --path src/IndustrialEmpire.Game --rendering-method mobile --resolution 1600x900 -- --m1-capture`
2. Capture isolated hero asset showcase sheets:
   `... --rendering-method mobile --resolution 1280x720 -- --m1-capture-sheets`
3. **Mandatory Inspection:** Open captured PNGs in `reports/visual_qa/` and verify:
   - No double-darkened albedo textures (when `AlbedoTexture` is dark, use bright calibration tint).
   - No floating pipes/flanges or unintended texture slot bleed.
   - No oversaturation, plastic glare, neon bloom, or garbled text.
   - Active renderer reported via `RenderingServer.GetCurrentRenderingMethod()`.
   - Remember: agent Visual QA is preliminary — **human approval is mandatory**.

## Reproducible Benchmarks
1. **M1 Pilot Benchmarks (`0.2.0`):**
   `powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/run-m1-benchmarks.ps1`
   `python tools/asset_pipeline/aggregate_benchmarks.py`
2. **M1.1 Hybrid AIR & S1–S5 Scalability Captures, Flyover & Benchmarks (`0.2.1`):**
   - Visual QA 13 PNGs: `... --rendering-method forward_plus --resolution 1600x900 -- --m11-capture`
   - Continuous 120-frame flyover + FFmpeg MP4 encode: `... --rendering-method forward_plus --resolution 1280x720 -- --m11-flyover-frames`
   - Progressive S1–S5 benchmark suite: `powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/run-m1.1-benchmarks.ps1` followed by `python tools/asset_pipeline/aggregate_m11_benchmarks.py`
3. Inspect `reports/benchmarks/M1_BENCHMARK_SUMMARY.md` and `reports/benchmarks_m1_1/M1_1_BENCHMARK_SUMMARY.md` for Avg FPS, Median FPS, 1% Low, Frame Time P95, Draw Calls, Triangles, RAM, VRAM, LOD evaluation ms, and State Sync ms across renderers (`forward_plus`, `gl_compatibility`) and scales (`S1`–`S5`).
