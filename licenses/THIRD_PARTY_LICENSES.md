# Third-Party Tooling & Software Dependencies — Industrial Empire (M0–M1)

All dependencies below are free, open-source, and verified from official upstream distributions. No paid services, proprietary SDKs, or local AI models are used.

| Component | Version | Role | Origin | License | Scope |
|---|---|---|---|---|---|
| Godot Engine (.NET / Mono) | `4.7.2-stable` (`4.7.2.stable.mono.official.ed1daf0bf`) | Game engine & C# runtime | Official GitHub Release (`godotengine/godot`, SHA-512 verified) | MIT | Local workspace `.tools/godot-dotnet/` (gitignored) |
| Blender LTS (Portable) | `4.5.9 LTS` (build `2026-04-21`) | Procedural 3D modeling & glTF/GLB export | Official `download.blender.org/release/Blender4.5/` (SHA-256 verified) | GPL-3.0 (external authoring tool; exported assets are unaffected) | Local workspace `.tools/blender/` (gitignored) |
| Godot.NET.Sdk / GodotSharp | `4.7.2` | C# bindings & source generators for Godot 4 .NET | NuGet / bundled with Godot 4.7.2 .NET | MIT | Build-time (`src/IndustrialEmpire.Game`) |
| .NET SDK | `10.0.401` (building `net8.0` TFM) | C# compiler, MSBuild, test runner | Pre-installed (`C:\Program Files\dotnet\dotnet.exe`) | MIT | System toolchain |
| xUnit (`xunit`) | `2.9.3` | Unit & integration test framework | NuGet (`xunit`) | Apache-2.0 | Test-only (`tests/`) |
| xUnit Visual Studio Runner (`xunit.runner.visualstudio`) | `3.1.4` | VSTest adapter for `dotnet test` | NuGet (`xunit.runner.visualstudio`) | Apache-2.0 | Test-only (`tests/`) |
| Microsoft.NET.Test.Sdk | `17.14.1` | .NET test host | NuGet (`Microsoft.NET.Test.Sdk`) | MIT | Test-only (`tests/`) |
| Git for Windows | `2.54.0.windows.1` | Local VCS, checkpoints & `git archive` backups | Pre-installed (`C:\Program Files\Git\cmd\git.exe`) | GPL-2.0 (tooling, not linked) | System toolchain |
| Python | `3.13.14` | Asset registry, CC0 fetcher, procedural PNGs, benchmark analysis | Pre-installed (`Python313`) | PSF-2.0 | System toolchain |
| FFmpeg | `9.0.2` (full build) | Optional future video tooling (not invoked in M0–M1) | Pre-installed via WinGet (`Gyan.FFmpeg`) | GPL/LGPL (external CLI tool, not bundled) | System toolchain |
