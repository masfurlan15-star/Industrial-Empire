[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release"
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$logsDir = Join-Path $repoRoot "reports\logs"
New-Item -ItemType Directory -Force -Path $logsDir | Out-Null

Push-Location $repoRoot
try {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()

    Write-Host "=== [1/5] Full M0 + M1 + M1.1 + M2 Regression Pipeline (verify-m2.ps1) ==="
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "verify-m2.ps1") -Configuration $Configuration
    if ($LASTEXITCODE -ne 0) {
        Write-Error "M0/M1/M1.1/M2 regression suite failed!"
        exit $LASTEXITCODE
    }

    Write-Host "=== [2/5] Verify Preserved Tags, Backups, Approvals & M3 Data Catalog ==="
    foreach ($reqTag in @("v0.2.0-m1-candidate", "v0.2.1-m1.1-candidate", "v0.3.0-m2-candidate")) {
        $found = (& git tag -l $reqTag) -join ""
        if ($found -ne $reqTag) { Write-Error "Preserved tag missing: $reqTag"; exit 1 }
    }
    foreach ($reqBak in @(
        "backups\IndustrialEmpire_M1_0.2.0_backup.zip",
        "backups\IndustrialEmpire_M1_1_0.2.1_backup.zip",
        "backups\IndustrialEmpire_M2_0.3.0_backup.zip"
    )) {
        if (-not (Test-Path $reqBak)) { Write-Error "Preserved backup missing: $reqBak"; exit 1 }
    }
    foreach ($reqDoc in @(
        "docs\decisions\M1_1_HUMAN_APPROVAL.md",
        "docs\decisions\M2_HUMAN_APPROVAL.md",
        "content\equipment\industrial_catalog_v1.json"
    )) {
        if (-not (Test-Path $reqDoc)) { Write-Error "Required M2/M3 governance or data file missing: $reqDoc"; exit 1 }
    }
    Write-Host "[OK] Historical tags, backups, formal human approvals, and industrial_catalog_v1.json verified."

    Write-Host "=== [3/5] Verify Godot Game C# Clean Build ==="
    & dotnet build src/IndustrialEmpire.Game/IndustrialEmpire.Game.csproj --nologo
    if ($LASTEXITCODE -ne 0) { Write-Error "IndustrialEmpire.Game build failed!"; exit 1 }

    Write-Host "=== [4/5] Run M3 Progressive Headless Benchmark & Complementary M2 Physics Audit ==="
    & dotnet run --project tools/simulation_lab/IndustrialEmpire.SimulationLab -c $Configuration --no-build -- --m3-bench --m2-ticks 30 --out reports/benchmarks_m3/m3_headless_benchmarks.json --csv-out reports/benchmarks_m3/m3_headless_benchmarks.csv --m3-audit-out reports/benchmarks_m3/m2_complementary_physics_audit.json | Tee-Object -FilePath (Join-Path $logsDir "m3_simlab_bench.log")
    if ($LASTEXITCODE -ne 0) { Write-Error "SimulationLab M3 headless benchmark failed!"; exit 1 }

    Write-Host "=== [5/5] Verify M3 Visual QA PNGs, Construction MP4 & Integrated Benchmark Artifacts ==="
    $requiredM3 = @(
        "reports/visual_qa_m3/m3_01_empty_workspace_catalog.png",
        "reports/visual_qa_m3/m3_02_placement_ghost_grid.png",
        "reports/visual_qa_m3/m3_03_build_mode_routed_pipes_ptbr.png",
        "reports/visual_qa_m3/m3_04_closeup_ports_and_elbows.png",
        "reports/visual_qa_m3/m3_05_build_mode_en.png",
        "reports/visual_qa_m3/m3_06_test_mode_live_hydraulics.png",
        "reports/visual_qa_m3/m3_07_test_mode_flow_overlay.png",
        "reports/visual_qa_m3/m3_08_derived_2d_flowsheet.png",
        "reports/visual_qa_m3/m3_09_derived_bom.png",
        "reports/visual_qa_m3/m3_10_engineering_assistant_diagnostics.png",
        "reports/visual_qa_m3/m3_11_challenge_c04_passed.png",
        "reports/visual_qa_m3/m3_12_multifacility_100eq_test.png",
        "reports/visual_qa_m3/m3_build_to_simulate.mp4",
        "reports/benchmarks_m3/m3_headless_benchmarks.json",
        "reports/benchmarks_m3/m3_headless_benchmarks.csv",
        "reports/benchmarks_m3/m2_complementary_physics_audit.json",
        "reports/benchmarks_m3/integrated_raw/m3_int_25eq_900p_med.json",
        "reports/benchmarks_m3/integrated_raw/m3_int_100eq_720p_med.json",
        "reports/benchmarks_m3/integrated_raw/m3_int_500eq_720p_med.json"
    )
    foreach ($f in $requiredM3) {
        if (-not (Test-Path $f)) {
            Write-Error "Missing required M3 artifact: $f"
            exit 1
        }
        $len = (Get-Item $f).Length
        if ($len -lt 100) {
            Write-Error "Artifact '$f' appears empty ($len bytes)."
            exit 1
        }
    }
    Write-Host "[OK] All 12 M3 Visual QA PNGs, construction-to-operation MP4, and M3 benchmarks verified."

    $sw.Stop()
    Write-Host "M3_VERIFY_ALL=PASS ($([math]::Round($sw.Elapsed.TotalSeconds, 2))s)"
    exit 0
}
finally {
    Pop-Location
}
