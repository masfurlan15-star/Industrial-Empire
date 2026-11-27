param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$SkipM3Chain
)

$ErrorActionPreference = "Stop"
$sw = [System.Diagnostics.Stopwatch]::StartNew()
$wsRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$godotExe = Join-Path $wsRoot ".tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
$gameDir = Join-Path $wsRoot "src\IndustrialEmpire.Game"

Write-Host "=== Industrial Empire M4 Automation & Control Verification ($Configuration) ==="

# 1. Verify M3 Human Approval record & historical preservation
$m3Approval = Join-Path $wsRoot "docs\decisions\M3_HUMAN_APPROVAL.md"
if (!(Test-Path $m3Approval)) { throw "Missing M3_HUMAN_APPROVAL.md." }
Write-Host "[1/6] M3_HUMAN_APPROVAL=PASS"

# 2. Chain M3 verification (includes M0 + M1 + M1.1 + M2 + M3 gates)
if (-not $SkipM3Chain) {
    & (Join-Path $wsRoot "tools\automation\verify-m3.ps1") -Configuration $Configuration
    if ($LASTEXITCODE -ne 0) { throw "verify-m3 chain failed." }
    Write-Host "[2/6] M3_CHAIN_REGRESSION=PASS"
} else {
    Write-Host "[2/6] M3_CHAIN_REGRESSION=SKIPPED"
}

# 3. Build solution & run full xUnit suite (M0 + M1 + M1.1 + M2 + M3 + M4 = 80+ tests)
dotnet build (Join-Path $wsRoot "IndustrialEmpire.sln") -c $Configuration --nologo | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Solution build failed." }

dotnet test (Join-Path $wsRoot "IndustrialEmpire.sln") -c $Configuration --no-build --nologo | Out-Host
if ($LASTEXITCODE -ne 0) { throw "xUnit test suite failed." }
Write-Host "[3/6] DOTNET_TESTS_M0_TO_M4=PASS"

# 4. Headless M4 progressive logic + co-simulation benchmarks
$m4HeadlessJson = Join-Path $wsRoot "reports\benchmarks_m4\m4_headless_benchmarks.json"
$m4HeadlessCsv = Join-Path $wsRoot "reports\benchmarks_m4\m4_headless_benchmarks.csv"
dotnet run --project (Join-Path $wsRoot "tools\simulation_lab\IndustrialEmpire.SimulationLab\IndustrialEmpire.SimulationLab.csproj") -c $Configuration --no-build -- --m4-bench --out $m4HeadlessJson --csv-out $m4HeadlessCsv | Out-Host
if ($LASTEXITCODE -ne 0 -or !(Test-Path $m4HeadlessJson)) { throw "SimulationLab --m4-bench failed." }
Write-Host "[4/6] M4_HEADLESS_BENCH=PASS"

# 5. Godot C# build + headless smoke test verifying M0 + M2 + M3 + M4
dotnet build (Join-Path $gameDir "IndustrialEmpire.Game.csproj") -c Debug --nologo | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Godot Game build failed." }

$ErrorActionPreference = "Continue"
$smokeOut = & $godotExe --headless --path $gameDir -- --smoke 2>&1
$smokeCode = $LASTEXITCODE
$ErrorActionPreference = "Stop"
$smokeOut | Out-Host
if ($smokeCode -ne 0 -or -not ($smokeOut -match "GODOT_SMOKE_M4_AUTOMATION=True") -or -not ($smokeOut -match "GODOT_SMOKE_STATUS=PASS")) {
    throw "Godot M4 headless smoke failed."
}
Write-Host "[5/6] GODOT_M4_SMOKE=PASS"

# 6. Verify M4 Visual QA artifacts, automation MP4, M3 optimization profile & integrated benchmarks
$qaDir = Join-Path $wsRoot "reports\visual_qa_m4"
$pngs = @(Get-ChildItem -Path $qaDir -Filter "m4_*.png" -ErrorAction SilentlyContinue)
$mp4 = Join-Path $qaDir "m4_automate_and_run.mp4"
$m3Before = Join-Path $wsRoot "reports\benchmarks_m4\m3_baseline_500eq_profile.json"
$m3After = Join-Path $wsRoot "reports\benchmarks_m4\m3_optimized_500eq_profile.json"
$m4IntCsv = Join-Path $wsRoot "reports\benchmarks_m4\m4_integrated_benchmarks.csv"

if ($pngs.Count -lt 10) { throw "Expected >= 10 M4 Visual QA PNGs in $qaDir, found $($pngs.Count)." }
if (!(Test-Path $mp4) -or (Get-Item $mp4).Length -lt 50KB) { throw "Missing or invalid $mp4." }
if (!(Test-Path $m3Before) -or !(Test-Path $m3After)) { throw "Missing M3 before/after 500eq profiling JSONs." }
if (!(Test-Path $m4IntCsv)) { throw "Missing $m4IntCsv." }

$sw.Stop()
Write-Host "[6/6] M4_ARTIFACTS_AND_EVIDENCE=PASS (pngs=$($pngs.Count), mp4=$((Get-Item $mp4).Length) bytes)"
Write-Host "M4_VERIFY_ALL=PASS ($([Math]::Round($sw.Elapsed.TotalSeconds, 2))s)"
