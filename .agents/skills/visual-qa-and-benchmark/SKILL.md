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
1. Run benchmark suite (avoid heavy background CPU/GPU work during measurement):
   `powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/run-m1-benchmarks.ps1`
2. Aggregate JSON metrics into Markdown report:
   `python tools/asset_pipeline/aggregate_benchmarks.py`
3. Inspect `reports/benchmarks/M1_BENCHMARK_SUMMARY.md` for Avg FPS, Median FPS, 1% Low, Frame Time P95, Draw Calls, Triangles, RAM, and VRAM across renderers (`forward_plus`, `mobile`, `gl_compatibility`) and resolutions (`1280x720`, `1600x900`, `1920x1080`).
