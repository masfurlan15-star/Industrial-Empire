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

---

## OL-010 — Deterministic iterative solvers require persisting `RootSeed` and warm-start vectors for bit-identical post-load continuation
- **Date:** 2026-11-27
- **Milestone:** M2 Industrial Simulation Core (`0.3.0`)
- **Symptom:** Integration test `Persistence_M2SaveLoadMatchesContinuousRunBitForBitAndLoadsLegacyM0Snapshots` failed on first run: canonical SHA-256 digests diverged between an uninterrupted 50-tick run and a run saved at tick 20, reloaded into a fresh engine, and stepped 30 more ticks.
- **Verified Root Cause:** Two state items were omitted during restore: (1) `HydraulicSimulationEngine.RootSeed` was init-only (`{ get; }`), keeping the placeholder seed of the target instance instead of the saved snapshot's seed; (2) resetting `WarmStartFlows` / `WarmStartHeads` to `null` altered Newton's starting iterate at tick 21, causing ~1e-15 ULP differences in the 15th significant digit.
- **Fix Applied:** Made `RootSeed` mutable internally on restore and added `WarmStartFlows` and `WarmStartHeads` to `HydraulicNetworkStateSnapshot` in `src/IndustrialEmpire.Core/Hydraulics/HydraulicSimulationEngine.cs`.
- **Prevention Mechanism:** `M2HydraulicScenariosTests.Persistence_M2SaveLoadMatchesContinuousRunBitForBitAndLoadsLegacyM0Snapshots` and `SimulationLab --m2-scenario ALL --roundtrip-check`.
- **Reusable Rule:** Whenever a deterministic simulation uses iterative solvers (Newton/GGA/nonlinear solvers), include the solver's warm-start vectors alongside seeds, clocks, and pending command queues in versioned snapshots so save/load continuation is bit-identical.

---

## OL-011 — Pump curve slope jump at $Q=0$ and Wagner PDA outer zero-slope regions cause Newton 2-cycle oscillations
- **Date:** 2026-11-27
- **Milestone:** M2 Industrial Simulation Core (`0.3.0`)
- **Symptom:** `H06_ValveThrottleIsMonotoneAndFullShutoffHandlesDeadHeadAndPowerLossCleanly` failed to converge during steep valve throttling (`opening = 0.15`) and dead-head closure (`opening = 0.0`).
- **Verified Root Cause:** Two classic nonlinear-network traps occurred simultaneously: (1) a 50,000× derivative discontinuity on the pump curve across $Q = 0$ (`1e-3` on $0^+$ vs `50.0` on $0^-$) caused dead-head oscillation; (2) in Wagner PDA ($q = q_{\text{req}} ((P - P_{\min})/(P_{\text{req}} - P_{\min}))^\beta$), both exterior regions ($P \le P_{\min}$ and $P \ge P_{\text{req}}$) have $\frac{\partial q}{\partial H} = 0$, so a full Newton step from high pressure jumped completely past the active transition band $[H_{\min}, H_{\text{req}}]$ into $P < P_{\min}$, then jumped straight back above $P_{\text{req}}$ in a 2-cycle loop.
- **Fix Applied:** Enforced $C^1$ slope continuity across $Q = 0$ on centrifugal pumps (`deriv >= 1.0` matching the negative-flow continuation slope in `HydraulicModel.cs` and `GlobalGradientHydraulicSolver.cs`) and added a **PDA band-crossing safeguard** that clips any step attempting to leap completely across $[H_{\min}, H_{\text{req}}]$ so the consumer lands at the band midpoint where $\frac{\partial q}{\partial H} > 0$ activates quadratic convergence.
- **Prevention Mechanism:** `M2HydraulicScenariosTests.H06_ValveThrottleIsMonotoneAndFullShutoffHandlesDeadHeadAndPowerLossCleanly` and `H07` low-head PDA test.
- **Reusable Rule:** Every piecewise-defined hydraulic curve (pumps at $Q=0$, Wagner PDA consumers, check valves) must guarantee $C^1$ derivative continuity at zero flow and prevent Newton steps from skipping completely across finite active transition bands.

---

### OL-012 — Signal-Only Instruments Must Not Spawn Empty Water Connected Components (M3 0.4.0)
- **Context:** Running `M3EngineeringWorkspaceTests.ShowcaseProject_CompilesSimulatesConservesMass_AndUpdatesFlowsheetLive` after implementing `ProjectToHydraulicCompiler.Compile`.
- **Root Cause:** `IsHydraulicRole` originally included `PhysicalEquipmentRole.Instrument` unconditionally, causing `VLT-05` (`TankLevelM`, signal-only port, zero water ports) to form an isolated 1-equipment component with `0` hydraulic nodes, failing `ValidateTopology()`.
- **Verified Fix:** Restricted `IsHydraulicRole` for `Instrument` to items with at least one `PortNetworkType.Water` port (`VPT-10B`, `VFM-150`); signal-only instruments bind cleanly to their target tank network via `signalConns`.
- **Automated Prevention:** Covered by `M3EngineeringWorkspaceTests.ShowcaseProject_CompilesSimulatesConservesMass_AndUpdatesFlowsheetLive` (68/68 tests PASS).
- **Reusable Rule:** Multi-domain graph partitioning (water, power, signal) must filter equipment membership strictly by ports belonging to that physical network type.

### OL-013 — `EquipmentEntity` Parameter Order & Godot `HBoxContainer` Inline Label Wrapping (M3 0.4.0)
- **Context:** Pass 1 Visual QA inspection of real `1600×900` Godot renders (`m3_03`, `m3_04`, `m3_11`, `m3_12`) caught two defects invisible to headless compilation: (1) non-LOD0 `MultiMeshInstance3D` equipments disappeared because `BuildManifestFromProject` passed `DisplayName` into `EquipmentEntity.sectorId` instead of `FacilityId`, breaking `eq.SectorId == sectorId` sector batching; (2) inline `Label`s inside `HBoxContainer` rows wrapped vertically character-by-character because `AutowrapMode.WordSmart` was applied alongside `ExpandFill` siblings.
- **Verified Fix:** Corrected `EquipmentEntity` constructor arguments (`pe.FacilityId, pe.FacilityId, pe.DisplayName`) in `HybridWorldRenderer.cs` and set `AutowrapMode.Off` for all inline row labels in `WorkspaceUiController.cs`, verified visually on Pass 2 (`12/12` PNGs in `reports/visual_qa_m3/`).
- **Automated Prevention:** Mandatory real-PNG Visual QA Pass 1 → Pass 2 inspection (`.agents/skills/engineering-workspace-qa/SKILL.md`).
- **Reusable Rule:** Always use named arguments when instantiating domain entities with multiple adjacent `string` parameters, and disable `AutowrapMode` on inline `HBoxContainer` labels next to `ExpandFill` editors.

---

## OL-014 — M3 `500 eq` `1% low` Frame Spikes Caused by Per-Tick `O(N²)` Assistant Checks, Hidden-Tab UI Churn & Unamortized MultiMesh Rebuilds
- **Date / Milestone:** 2026-11-27 / M4 (`0.5.0`, Section 22 Performance Audit)
- **Symptom:** M3 `500 eq / 720p Medium` (`100` concurrent ISC networks on Intel Iris Xe) achieved `31.43–32.66 FPS` average, but suffered `1% low = 9.90–10.44 FPS` (`P95 = 73.91 ms`, `P99 = 91.73 ms`).
- **Proven Root Cause (Per-Phase Profiling):** `reports/benchmarks_m4/m3_baseline_500eq_profile.json` proved physics was only `10.94 ms/tick`, whereas:
  1. `EngineeringAssistant.Analyze` burned **`42.36 ms` avg (`65.73 ms` max)** running `O(N²)` `CheckEquipmentOverlap` (`250,000` checks) on every live tick even during static Test Mode;
  2. `WorkspaceUiController.UpdateDerivedViews` burned **`13.92 ms` avg (`20.58 ms` max)** calling `QueueFree()` + recreating `24` Assistant buttons, rebuilding BOM text, and re-styling buttons even while those tabs were hidden;
  3. `HybridWorldRenderer.EvaluateAndApplyLods` spiked to **`44.47 ms`** rebuilding all dirty `MultiMesh` sectors in one frame;
  4. `SyncCompiledProjectHydraulicsToVisuals` allocated new 500-entry `Dictionary` maps every tick (`52.97 MB` / 18 s).
- **Verified Fix (`ADR-007`):** Skipped `O(N²)` spatial overlap checks and hidden-tab BOM/PFD/Assistant derivations during live ticks, cached UI state/diagnostic signatures, reused pre-allocated sync dictionaries, and amortized dirty `MultiMesh` sector rebuilds to `<= 2` per LOD pass (`+1` smooth drain on idle frames).
- **Measured Result:** `1% low` jumped from **`9.90 FPS` -> `22.02 FPS`** (`+122%`), `P95` dropped from **`73.91 ms` -> `29.215 ms`** (`-60.5%`), UI/Assistant tick overhead fell from `56.28 ms` -> `0.726 ms`, and automated `510 eq + 10 PLCs` achieved **`26.97 FPS` 1% low** with exact `1.56E-14 m³` mass conservation.
- **Reusable Rule:** Never run static geometric `O(N²)` checks, rebuild hidden UI tabs, allocate per-tick 500-entry dictionaries, or flush unbounded dirty `MultiMesh` sectors synchronously inside live simulation ticks.

---

## OL-015 — `System.Text.Json` Struct Fields Silently Dropped in Snapshots & `ProjectId` Coupling in Canonical Digests
- **Date / Milestone:** 2026-11-27 / M4 (`0.5.0`)
- **Symptom:** Mid-timer M4 snapshot save/load test failed bit-identical continuation, and duplicating a project changed `ComputeCanonicalDigest()`.
- **Root Cause:**
  1. `BlockRuntimeState` was declared with public fields (`public double ElapsedSeconds;`) instead of `{ get; set; }` properties; `System.Text.Json` ignores public fields by default, serializing `{}` and resetting active TON timers to `0.0 s` on load.
  2. `IndustrialProject.Duplicate` generates a new random `ProjectId`, which `ProjectToHydraulicCompiler` passes as `ScenarioId` into `HydraulicSimulationEngine.ComputeCanonicalDigest()`.
- **Verified Fix:** Converted `BlockRuntimeState` fields to auto-properties (`{ get; set; }`) in `AutomationExecutionEngine.cs` and verified bit-identical mid-timer continuation across JSON save/load plus FPS-independence (10 FPS vs 100 FPS fixed-step accumulator) in `M4AutomationControlTests.cs` (`80/80` xUnit tests PASS).
- **Reusable Rule:** Every snapshot DTO or embedded `struct` persisted via `System.Text.Json` MUST use `{ get; set; }` properties (never bare public fields) and MUST be verified by a mid-timer save/load bit-identical continuation test.
