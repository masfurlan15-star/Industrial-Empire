# Setup & Reproducible Commands — Industrial Empire (M0–M1.1 `0.2.1`)

## Verified Reference Environment
- **OS:** Windows 11 Pro 64-bit (`10.0.26300`)
- **CPU:** Intel Core i5-1135G7 (4C / 8T @ 2.40 GHz)
- **RAM:** 8 GB class (~7.74 GiB usable)
- **GPU:** Intel Iris Xe Graphics (integrated, Vulkan `1.4.323`, driver `32.0.101.7088`, `1920×1080 @ 60 Hz`)
- **Disk:** `C:\` (~126 GB free)

## Required Toolchain (M0 + M1 + M1.1)
| Tool | Verified Version | Location / Installation |
|---|---|---|
| Git | `2.54.0.windows.1` | Pre-installed (`C:\Program Files\Git\cmd\git.exe`) |
| .NET SDK | `10.0.401` (builds `net8.0` TFM; `Microsoft.NETCore.App 8.0.23` present) | Pre-installed (`C:\Program Files\dotnet\dotnet.exe`) |
| Python | `3.13.14` | Pre-installed (`Python313`) |
| FFmpeg | `9.0.2` | Pre-installed (`ffmpeg.exe`, used for M1.1 flyover MP4 encoding) |
| Godot 4 .NET (Mono) | `4.7.2-stable` (`4.7.2.stable.mono.official.ed1daf0bf`) | Portable isolated install in `.tools/godot-dotnet/Godot_v4.7.2-stable_mono_win64/` (gitignored) |
| Blender LTS (Portable) | `4.5.9 LTS` (build `2026-04-21`) | Portable isolated install in `.tools/blender/blender-4.5.9-windows-x64/` (gitignored) |

## How to Launch & Test Interactively (M1.1 AIR Hybrid & S1–S5 Scalability)
Run from the workspace root (`Industrial Empire`):

```powershell
# Launch M1.1 Hybrid AIR Pilot & Scalability Viewer (Forward+ default, 1600x900)
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe --path src\IndustrialEmpire.Game

# Optional: launch with OpenGL Compatibility fallback renderer
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe --path src\IndustrialEmpire.Game --rendering-method gl_compatibility
```

### Interactive Controls
- **Orbit Camera:** Hold Right Mouse Button + drag
- **Pan Camera:** Middle Mouse Button + drag, or `W/A/S/D` / Arrow keys
- **Zoom:** Mouse Wheel (smooth adaptive range up to `240 m` for large complexes)
- **Select Equipment:** Left Click on any identifiable equipment (across all scenarios up to `S5 = 2,500` equipments; promotes selected equipment to higher LOD)
- **Switch Scenario:** Top bar buttons (`M1`, `S1`, `S2`, `S3`, `S4`, `S5`)
- **Switch Render Mode / Proposal:** UI buttons or keys `1` (`AIR Hybrid` default), `2` (`AIR LOD Nodes`), `3` (`Technical Isolated`), `4` (`Diorama Isolated`)
- **Graphics Quality:** UI buttons or `F1` (Low) / `F2` (Medium) / `F3` (High)
- **Navigation & Diagnostics:** Sector `Prev / Next` buttons, Quick Camera views (`Overview`, `Close-up`, `Pump`, `Panel`), `Diagnostics` drawer (LOD 0–3 counts, `LOD Overlay` toggle, `Simultaneous State Updates` stress toggle, LOD eval / State sync ms)
- **Other Shortcuts:** `H` toggle HUD, `R` reset isometric camera, `Space` toggle demonstrative operational animation, UI top-right button switches `PT-BR / EN`

## Reproducible Verification, Asset & Benchmark Commands (PowerShell)
```powershell
# Full M0 + M1 + M1.1 verification pipeline (includes M0/M1 regressions, 23 xUnit tests, registry, tag/backup preservation)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/verify-m1.1.ps1

# Regenerate M1 36 modular GLBs & 18 .blend sources (only if needed)
.tools\blender\blender-4.5.9-windows-x64\blender.exe --background --python art-source/procedural/build_station_kit.py -- --profiles technical diorama

# Regenerate M1.1 36 lightweight LOD2/LOD3 proxy GLBs (does not touch M1 GLBs or .blend files)
.tools\blender\blender-4.5.9-windows-x64\blender.exe --background --python art-source/procedural/build_lod_proxies.py
python tools/asset_pipeline/update_asset_registry.py
python tools/asset_pipeline/validate_registry.py assets/ASSET_REGISTRY.json

# Capture real M1.1 Visual QA screenshots (13 PNGs) & 120-frame scale-navigation flyover
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe --path src\IndustrialEmpire.Game --rendering-method forward_plus --resolution 1600x900 -- --m11-capture
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe --path src\IndustrialEmpire.Game --rendering-method forward_plus --resolution 1280x720 -- --m11-flyover-frames

# Run full M1.1 progressive scalability benchmark suite (22 runs) & aggregate report
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/run-m1.1-benchmarks.ps1
python tools/asset_pipeline/aggregate_m11_benchmarks.py

# Create clean restorable milestone backup archive (excludes .tools, .godot, bin, obj, backups)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/create-m1-backup.ps1 -TagName M1_1_0.2.1
```

## Deferred Items (Not Installed Automatically)
- **Godot 4.7.2 .NET Export Templates (`~1.15 GB`):** Remains deferred per user instruction; Windows standalone `.exe` export stays `BLOCKED` until authorized.
