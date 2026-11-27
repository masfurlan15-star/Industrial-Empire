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
