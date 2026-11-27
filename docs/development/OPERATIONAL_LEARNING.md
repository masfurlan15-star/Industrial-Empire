# Operational Learning Log — Industrial Empire

Evidence-based engineering lessons derived strictly from real failures, proven root causes, verified fixes, and automated prevention checks (no model fine-tuning, no speculation).

---

## OL-001 — `.NET SDK 10` defaults `dotnet new sln` to `.slnx` instead of `.sln`
- **Date:** 2026-11-27
- **Milestone:** M0 Foundation
- **Symptom:** Running `dotnet new sln -n IndustrialEmpire` followed by `dotnet sln IndustrialEmpire.sln add ...` failed with `MSB1009: Arquivo de projeto não existe: IndustrialEmpire.sln`.
- **Verified Root Cause:** `.NET SDK 10.0.401` creates an XML solution (`IndustrialEmpire.slnx`) by default unless `--format sln` is explicitly specified. Classic `.sln` is required for broad compatibility with Godot 4 .NET tooling and existing automation scripts.
- **Fix Applied:** Removed `IndustrialEmpire.slnx` and recreated the solution with `dotnet new sln -n IndustrialEmpire --format sln`.
- **Prevention Mechanism:** `IndustrialEmpire.sln` is tracked in Git and targeted explicitly by `tools/automation/build.ps1` and `tools/automation/test.ps1`.
- **Reusable Rule:** On `.NET SDK 10+`, always pass `--format sln` when generating new solution files intended for Godot 4 .NET compatibility.

---

## OL-002 — IEEE-754 accumulation drift in double wear-threshold check (`2000 * 0.0005 < 1.0`)
- **Date:** 2026-11-27
- **Milestone:** M0 Foundation
- **Symptom:** Unit test `AssetWearLimit_TransitionsToFaultedAndBlocksRestart` failed on first run: expected `RunningTicks = 2000` when `WearFraction` incremented by `0.0005` per tick up to `1.0`, but actual `RunningTicks` was `2001`.
- **Verified Root Cause:** `0.0005` is non-terminating in binary IEEE-754 `double`. Accumulating `+ 0.0005` 2000 times yields `0.999999999999999888977...`, strictly less than `1.0`, delaying the exact `>= 1.0` fault transition by one tick.
- **Fix Applied:** Added an explicit boundary tolerance (`const double WearLimitTolerance = 1e-12;`) in `src/IndustrialEmpire.Core/IndustrialAssetFixture.cs` (`WearFraction >= 1.0 - WearLimitTolerance`), clamping `WearFraction = 1.0` on transition. The test assertion (`Expected: 2000`) was preserved untouched.
- **Prevention Mechanism:** `tests/unit/IndustrialEmpire.Core.Tests/SimulationCoreTests.cs` (`AssetWearLimit_TransitionsToFaultedAndBlocksRestart`).
- **Reusable Rule:** Never compare accumulated `double` physical/state quantities against exact upper/lower thresholds without an explicit, documented epsilon tolerance (aligns with `TECHNICAL_ARCHITECTURE.md`: "física double com tolerância e validação").

---

## OL-003 — PowerShell 5.1 `Invoke-WebRequest` progress rendering slows large downloads
- **Date:** 2026-11-27
- **Milestone:** M0 Foundation
- **Symptom:** Downloading the 111 MB portable Godot archive via `Invoke-WebRequest` in Windows PowerShell 5.1 took >150 seconds.
- **Verified Root Cause:** Windows PowerShell 5.1 redraws the console progress bar for every received HTTP buffer unless `$ProgressPreference = 'SilentlyContinue'` is set (or `curl.exe` is used).
- **Fix Applied:** Documented portable download with SHA-512 verification; future download helper scripts should set `$ProgressPreference = 'SilentlyContinue'` or use `curl.exe -fsSL`.
- **Prevention Mechanism:** Documented in `docs/development/OPERATIONAL_LEARNING.md` and `docs/development/SETUP.md`.
- **Reusable Rule:** In Windows PowerShell 5.1 automation scripts, suppress progress UI (`$ProgressPreference = 'SilentlyContinue'`) before any `Invoke-WebRequest` call.

---

## OL-004 — PowerShell 5.1 converts native stderr (`2>&1`) into terminating `NativeCommandError` under `Stop`
- **Date:** 2026-11-27
- **Milestone:** M0 Foundation
- **Symptom:** `smoke-godot.ps1` aborted during `Godot --headless --import --quit` with `NativeCommandError` despite import finishing cleanly (`[ DONE ] loading_editor_layout`) and returning exit code `0`.
- **Verified Root Cause:** In Windows PowerShell 5.1, combining `$ErrorActionPreference = 'Stop'` with `2>&1` on native executables promotes any stderr message (such as Godot's benign headless shutdown warning) into a terminating PowerShell exception before `$LASTEXITCODE` is evaluated.
- **Fix Applied:** Scoped `$ErrorActionPreference = 'Continue'` around native `Godot` invocations in `tools/automation/smoke-godot.ps1` and explicitly enforced `$LASTEXITCODE -ne 0` plus explicit `GODOT_SMOKE_STATUS=PASS` stdout verification.
- **Prevention Mechanism:** `tools/automation/smoke-godot.ps1` and `tools/automation/verify-m0.ps1`.
- **Reusable Rule:** In Windows PowerShell 5.1 wrappers around native CLI engines (Godot, Blender, FFmpeg), capture `2>&1` under `$ErrorActionPreference = 'Continue'` and always gate pass/fail strictly on `$LASTEXITCODE` and explicit structured output tokens.

---

## OL-005 — Godot Mobile renderer rejects SSAO and `ProjectSettings` ignores CLI `--rendering-method`
- **Date:** 2026-11-27
- **Milestone:** M1 Art & Technology Pilot
- **Symptom:** Launching Godot with `--rendering-method mobile` logged `WARNING: Screen-space ambient occlusion (SSAO) is only available when using the Forward+ or Compatibility renderers`, while the HUD reported `forward_plus` from `ProjectSettings.GetSetting("rendering/renderer/rendering_method")`.
- **Verified Root Cause:** `ProjectSettings` reflects the static `project.godot` file rather than the runtime renderer selected via CLI; meanwhile Godot's `mobile` renderer does not support SSAO.
- **Fix Applied:** Replaced static setting reads with `RenderingServer.GetCurrentRenderingMethod()` in `src/IndustrialEmpire.Game/scripts/Main.cs` and guarded `env.SsaoEnabled` so SSAO only enables on renderers that support it.
- **Prevention Mechanism:** `Main.GetActiveRendererName()` and `Main.ApplyGraphicsPreset()` in `src/IndustrialEmpire.Game/scripts/Main.cs`.
- **Reusable Rule:** Always query `RenderingServer.GetCurrentRenderingMethod()` for runtime renderer telemetry and feature gating (SSAO/SSR/volumetrics).

---

## OL-006 — Multiplying dark PBR albedo scans by dark `AlbedoColor` crushes industrial metals to near-black
- **Date:** 2026-11-27
- **Milestone:** M1 Art & Technology Pilot
- **Symptom:** In Pass 1 Visual QA captures (`proposal_a_isometric.png`), painted steel tanks, pump casings, and structural steel rendered nearly pitch-black despite proper daylight illumination.
- **Verified Root Cause:** Poly Haven CC0 scans (`blue_metal_plate`, `metal_plate_02`, `corrugated_iron_02`) already carry realistic medium-dark albedo values. Multiplying them in linear space by dark `AlbedoColor` tints (`#476E82`, `#3A4146`) double-darkened surfaces (`~0.15 × 0.15 ≈ 0.02`).
- **Fix Applied:** Calibrated `AlbedoColor` on textured materials in `src/IndustrialEmpire.Game/scripts/PilotMaterialLibrary.cs` to bright neutral calibration multipliers (`#BFD6E6`, `#A8B2B8`, `#DCE2E5`), verified visually in Pass 2 captures.
- **Prevention Mechanism:** Documented in `docs/art/MATERIAL_LIBRARY.md`, `docs/art/VISUAL_QA.md`, and `.agents/skills/visual-qa-and-benchmark/SKILL.md`.
- **Reusable Rule:** Whenever a `StandardMaterial3D` uses a photographic `AlbedoTexture`, calibrate `AlbedoColor` near white/bright-neutral rather than multiplying by a second dark base color, and always inspect real in-engine captures.

---

## OL-007 — Triplanar PBR + 4096 Shadow Atlas + MSAA 2× bottlenecks integrated Intel Iris Xe memory bandwidth
- **Date:** 2026-11-27
- **Milestone:** M1 Art & Technology Pilot
- **Symptom:** Initial sustained benchmarks on Intel Iris Xe Graphics (`mobile` renderer, Medium) plateaued at `22.9 FPS` (`1280×720`), `18.8 FPS` (`1600×900`), and `16.5 FPS` (`1920×1080`) despite only ~51 draw calls and ~29k triangles.
- **Verified Root Cause:** Enabling `Uv1Triplanar = true` on 6 four-map PBR materials tripled fragment texture sampling (`12` fetches/pixel instead of `4`), compounded by Godot's default `4096×4096` directional shadow atlas and `MSAA 2×` on Medium over shared LPDDR4X memory bandwidth. Furthermore, real hardware measurements proved `forward_plus` outperforms `mobile` on Intel Iris Xe Windows Vulkan (`45.7` vs `33.6 FPS` at 720p) thanks to desktop depth pre-pass overdraw culling.
- **Fix Applied:** Disabled redundant triplanar sampling in `PilotMaterialLibrary.cs` (relying on Blender's authored `apply_box_uv` coordinates), configured `directional_shadow/size = 2048` in `project.godot`, switched Medium AA to `FXAA`, and adopted `forward_plus` as primary PC renderer (`ADR-003`).
- **Prevention Mechanism:** Before/after benchmark JSON archives (`reports/benchmarks/pre_optimization/` vs `reports/benchmarks/raw/`) and `tools/automation/run-m1-benchmarks.ps1`.
- **Reusable Rule:** Never enable triplanar mapping on procedural meshes that already carry clean authored UVs, keep shadow atlas at `2048` for mid-tier presets, reserve `SSAO + MSAA` for discrete GPU `High` presets, and always choose renderers from real hardware measurements rather than assumptions.

---

## OL-008 — Solid-box LOD2/LOD3 proxies create yellow roof-slab and tank-cap artifacts in mid/far views
- **Date:** 2026-11-27
- **Milestone:** M1.1 Hybrid Art & Scalability (`0.2.1`)
- **Symptom:** Pass 1 Visual QA captures (`compare_s2_air_hybrid.png`, `air_s3_500eq_complex.png`, `air_s4_1000eq_complex.png`) showed bright solid yellow rectangular roofs over catwalks and yellow circular bottle-caps on distant vertical tanks.
- **Verified Root Cause:** Initial LOD2/LOD3 proxy geometry in `art-source/procedural/build_lod_proxies.py` approximated catwalk safety handrails as a single solid ochre prism and tank top railings as a solid ochre cylinder cap; combined with aggressive LOD1/LOD2 distance thresholds, these solid yellow volumes replaced open railings too close to the camera.
- **Fix Applied:** Replaced solid handrail volumes in `build_lod_proxies.py` with hollow thin perimeter handrail segments (preserving open interior visibility at ~180 tris for catwalk LOD2 and ~152 tris for tank LOD3), and raised `AdaptiveLodEvaluator` base thresholds to `Lod1MaxDistance = 54 m` and `Lod2MaxDistance = 112 m`. Re-exported all 36 proxies, re-validated the 83-asset registry, and verified clean silhouettes in Pass 2 captures + 120-frame flyover MP4.
- **Prevention Mechanism:** Mandatory visual inspection of real rendered PNGs across S1–S4 (`docs/art/VISUAL_QA.md`) after any LOD proxy generation.
- **Reusable Rule:** Never approximate hollow industrial safety railings, cages, or catwalks with solid colored bounding boxes in LOD2/LOD3 proxies; preserve negative space with thin perimeter rails or omit top caps cleanly at LOD3.

---

## OL-009 — Renderer performance inverts at industrial plant scale: Vulkan `forward_plus` beats OpenGL `gl_compatibility` on `S3–S5`
- **Date:** 2026-11-27
- **Milestone:** M1.1 Hybrid Art & Scalability (`0.2.1`)
- **Symptom:** Whereas OpenGL `gl_compatibility` outperformed Vulkan `forward_plus` on the 10-equipment M1 pilot (`61.3` vs `45.7 FPS` @ 720p), scaling up to `500–2,500` equipments (`S3–S5`) reversed the ranking: `gl_compatibility` suffered severe frame-time spikes (`P95 = 78.5–122.9 ms`, `1% low = 7.0–8.4 FPS`) and higher draw counts (`334–534` draws).
- **Verified Root Cause:** Godot's `gl_compatibility` OpenGL backend incurs higher per-batch driver overhead and lacks Vulkan's batched instancing/depth-prepass efficiency when rendering hundreds of sector `MultiMeshInstance3D` batches with shadows and per-instance state colors, even though it saves ~85 MB VRAM (`~101 MB` vs `~186 MB`).
- **Fix Applied:** Confirmed Vulkan `forward_plus` as primary PC renderer at all scales in `ADR-004` (`29.5 FPS` / `P95 36.4 ms` on `S4 1,000 eq` vs `20.5 FPS` / `P95 122.9 ms` on `gl_compatibility`), documenting `gl_compatibility` strictly as a low-VRAM legacy fallback.
- **Prevention Mechanism:** Progressive multi-scale renderer comparisons in `tools/automation/run-m1.1-benchmarks.ps1` and `reports/benchmarks_m1_1/M1_1_BENCHMARK_SUMMARY.md`.
- **Reusable Rule:** Never extrapolate renderer selection from a single small pilot scene; always re-benchmark renderers under realistic multi-sector instanced complexity (`500+` equipments) and evaluate `1% Low` and `P95` frame times alongside average FPS.
