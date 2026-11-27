# Setup & Reproducible Commands — Industrial Empire (M0–M2 `0.3.0`)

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

## How to Launch & Test Interactively (M2 Live Hydraulics + Approved AIR `0.3.0`)
Run from the workspace root (`Industrial Empire`):

```powershell
# Launch Industrial Empire M2 Live ISC Hydraulics + AIR (Forward+ default, 1600x900)
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe --path src\IndustrialEmpire.Game

# Optional: launch with OpenGL Compatibility legacy low-VRAM fallback renderer
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe --path src\IndustrialEmpire.Game --rendering-method gl_compatibility
```

### Interactive Controls
- **Execution Mode:** Top-left buttons switch between **Física Real (M2 ISC)** (default: `H01`–`H12`, `Live S1/S2/S3`) and **Demo Visual (M1.1)** (`M1`, `S1`–`S5` demonstrative LOD/state stress).
- **Time Engine (FPS-Independent):** `Play/Pause` (`Space`), `+1 Tick`, `1×`/`2×`/`5×`/`10×`, `Reset`, `Save`, `Load`.
- **Operational Controls:** Pump Start/Stop, Electrical Power ON/OFF, Pump Speed (`25–120%`), Valve Opening (`0–100%`), Process Demand (`m³/h`), Inject/Clear Demonstrative Fault.
- **Physical Data Overlays:** `AIR Natural`, `Flow`, `Pressure`, `Level`, `Energy`.
- **Camera & Inspection:** RMB orbit, MMB / `WASD` pan, Wheel zoom, Left Click selects any equipment (inspects real pressure, flow, level, pump power & alarms), `F1`/`F2`/`F3` graphics presets, `D` Diagnostics drawer, `H` hide HUD, `R` reset camera, top-right button switches `PT-BR / EN`.

## Reproducible Verification, SimulationLab & Benchmark Commands (PowerShell)
```powershell
# Full M0 + M1 + M1.1 + M2 verification pipeline (56 xUnit tests, Colebrook-White ref, H01-H12, artifacts)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/verify-m2.ps1

# Run headless SimulationLab M2 validation (H01-H12 + save/load round-trip)
dotnet run --project tools/simulation_lab/IndustrialEmpire.SimulationLab -c Release -- --m2-scenario ALL --m2-ticks 60 --roundtrip-check --out reports/benchmarks_m2/m2_h01_h12_validation.json --csv-out reports/benchmarks_m2/m2_h01_h12_validation.csv

# Run progressive headless M2 hydraulic benchmarks (25..2,500 eq, Independent & Coupled networks)
dotnet run --project tools/simulation_lab/IndustrialEmpire.SimulationLab -c Release -- --m2-bench --m2-ticks 240 --out reports/benchmarks_m2/m2_headless_benchmarks.json --csv-out reports/benchmarks_m2/m2_headless_benchmarks.csv

# Run independent Python Colebrook-White mathematical cross-check
python tools/simulation_lab/independent_hydraulic_reference.py reports/benchmarks_m2/independent_reference.json

# Capture real M2 Godot Visual QA PNGs (8 screenshots in reports/visual_qa_m2/)
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe --path src\IndustrialEmpire.Game --rendering-method forward_plus --resolution 1600x900 -- --m2-capture

# Run integrated Godot + Live ISC graphical benchmarks (H04, H12, Live S1/S2/S3)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/run-m2-integrated-benchmarks.ps1

# Create clean restorable milestone backup archive (excludes .tools, .godot, bin, obj, backups)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/create-m1-backup.ps1 -TagName M2_0.3.0
```

### M3 Engineering Workspace Verification & Launch (`0.4.0`)
```powershell
# Full M0 + M1 + M1.1 + M2 + M3 verification gate (68 xUnit tests + SimulationLab + Visual QA + Benchmarks)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/verify-m3.ps1 -Configuration Release

# Launch interactive M3 Engineering Workspace directly in Godot 4.7.2 .NET (F4 toggles M3 Workspace <-> M2 Scenarios)
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe --path src/IndustrialEmpire.Game --resolution 1600x900

# Run M3 progressive headless editing/physics benchmarks + complementary M2 physics audit
dotnet run --project tools/simulation_lab/IndustrialEmpire.SimulationLab/IndustrialEmpire.SimulationLab.csproj -c Release -- --m3-bench --out reports/benchmarks_m3/m3_headless_benchmarks.json --csv-out reports/benchmarks_m3/m3_headless_benchmarks.csv --m3-audit-out reports/benchmarks_m3/m2_complementary_physics_audit.json

# Run integrated Godot M3 graphical + physics benchmarks (25 / 100 / 500 equipments)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/run-m3-benchmarks.ps1
```

### M4 Automation & Control Verification & Launch (`0.5.0`)
```powershell
# Full M0 + M1 + M1.1 + M2 + M3 + M4 verification gate (80 xUnit tests + SimulationLab + Visual QA + Benchmarks)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/verify-m4.ps1 -Configuration Release

# Launch interactive M4 Workspace directly in Godot 4.7.2 .NET (use top bar: Piloto M4, ▶ Teste ISC, Editor FBD, Supervisório HMI)
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe --path src/IndustrialEmpire.Game --resolution 1600x900

# Run M4 progressive headless logic (102..10,200 blocks) + co-simulation (25..1,000 eq) benchmarks
dotnet run --project tools/simulation_lab/IndustrialEmpire.SimulationLab/IndustrialEmpire.SimulationLab.csproj -c Release -- --m4-bench --out reports/benchmarks_m4/m4_headless_benchmarks.json --csv-out reports/benchmarks_m4/m4_headless_benchmarks.csv

# Run integrated Godot M4 automated plant benchmarks (26 / 102 / 510 / 1,020 equipments with live PLCs + ISC)
powershell -NoProfile -ExecutionPolicy Bypass -File tools/automation/run-m4-benchmarks.ps1

# Capture all 12 M4 Visual QA PNGs (1600x900)
.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe --path src/IndustrialEmpire.Game --resolution 1600x900 -- --m4-capture --out-dir reports/visual_qa_m4
```

## Deferred Items (Not Installed Automatically)
- **Godot 4.7.2 .NET Export Templates (`~1.15 GB`):** Remains deferred per user instruction; Windows standalone `.exe` export stays `BLOCKED` until authorized.
