---
name: m0-verify
description: >-
  Run and verify the Industrial Empire M0 Foundation build, pure-.NET Core/Application
  xUnit tests, deterministic SimulationLab CLI comparison, experimental snapshot
  round-trip, and Godot 4 .NET headless integration smoke test. Use whenever
  verifying M0 health, checking regressions, or collecting gate evidence.
---

# M0 Foundation Verification

Use this skill to execute deterministic, reproducible verification of the Industrial Empire M0 stack on Windows.

## Prerequisites
- Run from the workspace root (`Industrial Empire`).
- `.NET SDK` installed and accessible on `PATH`.
- Portable Godot 4 .NET extracted under `.tools/godot-dotnet/Godot_v4.7.2-stable_mono_win64/` (or configured via `$env:GODOT_DOTNET_EXE`).

## Procedure
1. Execute the master verification script:
   `powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/verify-m0.ps1`
2. Inspect the exit code (must be `0` for PASS) and inspect the generated logs under `reports/logs/`:
   - `env_check.log`
   - `dotnet_build.log`
   - `dotnet_test.log`
   - `cli_determinism.log`
   - `godot_smoke.log`
   - `asset_registry_validation.log`
3. Verify that:
   - `IndustrialEmpire.Core` builds and passes tests without referencing Godot, UI, or database libraries.
   - Two independent `SimulationLab` runs with `--seed 20261127 --ticks 120` produce bit-identical `CanonicalDigest`.
   - Godot headless smoke produces the exact same `CanonicalDigest` as `SimulationLab` for the same seed and tick count.
   - No gate is marked `PASS` without a fresh, verifiable log artifact.

## Failure Handling
If any step fails, do not mask or delete tests. Follow the `operational-learning` skill to record symptom, verified root cause, fix, and prevention test.
