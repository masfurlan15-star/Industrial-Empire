# Setup & Reproducible Commands — Industrial Empire (M0–M1 `0.2.0`)

## Verified Reference Environment
- **OS:** Windows 11 Pro 64-bit (`10.0.26300`)
- **CPU:** Intel Core i5-1135G7 (4C / 8T @ 2.40 GHz)
- **RAM:** 8 GB class (~7.74 GiB usable)
- **GPU:** Intel Iris Xe Graphics (integrated, Vulkan `1.4.323`, driver `32.0.101.7088`, `1920×1080 @ 60 Hz`)
- **Disk:** `C:\` (~126 GB free)

## Required Toolchain (M0 + M1)
| Tool | Verified Version | Location / Installation |
|---|---|---|
| Git | `2.54.0.windows.1` | Pre-installed (`C:\Program Files\Git\cmd\git.exe`) |
| .NET SDK | `10.0.401` (builds `net8.0` TFM; `Microsoft.NETCore.App 8.0.23` present) | Pre-installed (`C:\Program Files\dotnet\dotnet.exe`) |
| Python | `3.13.14` | Pre-installed (`Python313`) |
| Godot 4 .NET (Mono) | `4.7.2-stable` (`4.7.2.stable.mono.official.ed1daf0bf`) | Portable isolated install in `.tools/godot-dotnet/Godot_v4.7.2-stable_mono_win64/` (gitignored) |
| Blender LTS (Portable) | `4.5.9 LTS` (build `2026-04-21`) | Portable isolated install in `.tools/blender/blender-4.5.9-windows-x64/` (gitignored) |

## How to Launch & Test the M1 Pilot Scene Interactively
Run from the workspace root (`Industrial Empire`):

```powershell
# Launch M1 Art & Technology Pilot directly (Forward+ default, 1600x900)
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe --path src\IndustrialEmpire.Game

# Optional: launch with OpenGL Compatibility fallback renderer
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe --path src\IndustrialEmpire.Game --rendering-method gl_compatibility
```

### Interactive Pilot Controls
- **Orbit Camera:** Hold Right Mouse Button + drag
- **Pan Camera:** Middle Mouse Button + drag, or `W/A/S/D` / Arrow keys
- **Zoom:** Mouse Wheel
- **Select Equipment:** Left Click on any tank, pump, valve, gauge, electrical panel, catwalk, or bund
- **Switch Art Proposal:** UI buttons or keys `1` (Proposal A — Technical Realism) / `2` (Proposal B — Stylized Diorama)
- **Graphics Quality:** UI buttons or `F1` (Low) / `F2` (Medium) / `F3` (High)
- **Other Shortcuts:** `H` toggle HUD, `R` reset isometric camera, `Space` toggle demonstrative operational animation, UI top-right button switches `PT-BR / EN`

## Reproducible Verification, Asset & Benchmark Commands (PowerShell)
```powershell
# Full M0 + M1 verification pipeline (includes M0 regression, xUnit, registry, geometry audit)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/verify-m1.ps1

# Regenerate all 36 modular GLBs & 18 .blend sources in Blender 4.5.9 LTS
.tools\blender\blender-4.5.9-windows-x64\blender.exe --background --python art-source/procedural/build_station_kit.py -- --profiles technical diorama
python tools/asset_pipeline/update_asset_registry.py
python tools/asset_pipeline/validate_registry.py assets/ASSET_REGISTRY.json

# Capture real Visual QA screenshots & asset sheets
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe --path src\IndustrialEmpire.Game --rendering-method forward_plus --resolution 1600x900 -- --m1-capture
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe --path src\IndustrialEmpire.Game --rendering-method forward_plus --resolution 1280x720 -- --m1-capture-sheets

# Run full sustained benchmark suite & aggregate report
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/run-m1-benchmarks.ps1
python tools/asset_pipeline/aggregate_benchmarks.py

# Create clean restorable milestone backup archive (excludes .tools, .godot, bin, obj, backups)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/create-m1-backup.ps1 -TagName M1_0.2.0
```

## Deferred Items (Not Installed Automatically)
- **Godot 4.7.2 .NET Export Templates (`~1.15 GB`):** Remains deferred per user instruction; Windows standalone `.exe` export stays `BLOCKED` until authorized.
