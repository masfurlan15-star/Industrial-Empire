# Setup & Reproducible Commands — Industrial Empire (M0 Foundation)

## Verified Reference Environment
- **OS:** Windows 11 Pro 64-bit (`10.0.26300`)
- **CPU:** Intel Core i5-1135G7 (4C / 8T @ 2.40 GHz)
- **RAM:** 8 GB class (~7.74 GiB usable)
- **GPU:** Intel Iris Xe Graphics (integrated, driver `32.0.101.7088`)
- **Disk:** `C:\` (~127 GB free at M0 inspection)

## Required Toolchain (M0)
| Tool | Verified Version | Location / Installation |
|---|---|---|
| Git | `2.54.0.windows.1` | Pre-installed (`C:\Program Files\Git\cmd\git.exe`) |
| .NET SDK | `10.0.401` (builds `net8.0` TFM; `Microsoft.NETCore.App 8.0.23` present) | Pre-installed (`C:\Program Files\dotnet\dotnet.exe`) |
| Python | `3.13.14` | Pre-installed (`Python313`) |
| Godot 4 .NET (Mono) | `4.7.2-stable` (`4.7.2.stable.mono.official.ed1daf0bf`) | Portable isolated install in `.tools/godot-dotnet/Godot_v4.7.2-stable_mono_win64/` (gitignored) |

### Restoring Portable Godot 4.7.2 .NET on a Fresh Machine
1. Download official `Godot_v4.7.2-stable_mono_win64.zip` and `SHA512-SUMS.txt` from:
   `https://github.com/godotengine/godot/releases/tag/4.7.2-stable`
2. Verify the SHA-512 hash against `SHA512-SUMS.txt` (`79229fd112b0c9cbeab82363a4ef7be18ea70f1caf86bf912789335b136fbe7e01db0053a33461438c5da1c680c17bbb10040bd09bedc51221cd4423d0367757`).
3. Extract into `.tools/godot-dotnet/Godot_v4.7.2-stable_mono_win64/` (or point `$env:GODOT_DOTNET_EXE` to `Godot_v4.7.2-stable_mono_win64_console.exe`).
4. Do **not** modify or uninstall any system-wide Godot Standard installation.

## Optional / Deferred Tools (Not Installed Automatically in M0)
- **Godot 4.7.2 .NET Export Templates (`Godot_v4.7.2-stable_mono_export_templates.tpz`, ~1.15 GB):** Required only when testing Windows `.exe` export. Install into `%APPDATA%\Godot\export_templates\4.7.2.stable.mono\` after user authorization.
- **Blender (4.x LTS):** Not required for M0. Required for M1 procedural modeling pilot (`art-source/procedural/`).

## Reproducible Commands (Windows PowerShell)
Run all commands from the workspace root (`Industrial Empire`):

```powershell
# 1. Check required & optional environment tools
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/check-env.ps1

# 2. Build pure .NET solution (Core, Application, CLI, Tests) and Godot Game project
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/build.ps1

# 3. Run pure .NET xUnit tests and Asset Registry schema validator
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/test.ps1 -NoBuild

# 4. Run SimulationLab CLI twice with fixed seed (determinism + experimental round-trip)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/run-cli.ps1 -Seed 20261127 -Ticks 120

# 5. Run Godot 4 .NET headless import & Game -> Application -> Core smoke test
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/smoke-godot.ps1 -Seed 20261127 -Ticks 120

# 6. Run complete M0 verification pipeline and write logs to reports/logs/
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/verify-m0.ps1
```

## Antigravity Local Customizations
- Canonical workspace rules: `AGENTS.md` (not duplicated in `GEMINI.md`; global `~/.gemini` untouched).
- On-demand workspace skills (discovered under `.agents/skills/<name>/SKILL.md`):
  - `m0-verify`
  - `context-management`
  - `operational-learning`
  - `asset-licensing`
