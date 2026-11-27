[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug"
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$logsDir = Join-Path $repoRoot "reports\logs"
New-Item -ItemType Directory -Force -Path $logsDir | Out-Null

Push-Location $repoRoot
try {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()

    Write-Host "=== [1/5] Full M0 + M1 + M1.1 Regression Pipeline (verify-m1.1.ps1) ==="
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "verify-m1.1.ps1") -Configuration $Configuration
    if ($LASTEXITCODE -ne 0) {
        Write-Error "M0/M1/M1.1 regression suite failed!"
        exit $LASTEXITCODE
    }

    Write-Host "=== [2/5] Verify Preserved Tags, Backups & Formal M1.1 Human Approval ==="
    foreach ($reqTag in @("v0.2.0-m1-candidate", "v0.2.1-m1.1-candidate")) {
        $found = (& git tag -l $reqTag) -join ""
        if ($found -ne $reqTag) { Write-Error "Preserved tag missing: $reqTag"; exit 1 }
    }
    foreach ($reqBak in @("backups\IndustrialEmpire_M1_0.2.0_backup.zip", "backups\IndustrialEmpire_M1_1_0.2.1_backup.zip")) {
        if (-not (Test-Path $reqBak)) { Write-Error "Preserved backup missing: $reqBak"; exit 1 }
    }
    if (-not (Test-Path "docs\decisions\M1_1_HUMAN_APPROVAL.md")) {
        Write-Error "Formal human approval record M1_1_HUMAN_APPROVAL.md missing!"
        exit 1
    }
    Write-Host "[OK] Historical tags, backups, and M1.1 human approval record verified."

    Write-Host "=== [3/5] Run M2 Headless SimulationLab H01-H12 Validation + Round-Trip ==="
    & dotnet run --project tools/simulation_lab/IndustrialEmpire.SimulationLab -c $Configuration --no-build -- --m2-scenario ALL --m2-ticks 60 --roundtrip-check --out reports/benchmarks_m2/m2_h01_h12_validation.json --csv-out reports/benchmarks_m2/m2_h01_h12_validation.csv | Tee-Object -FilePath (Join-Path $logsDir "m2_simlab_h01_h12.log")
    if ($LASTEXITCODE -ne 0) { Write-Error "SimulationLab H01-H12 validation failed!"; exit 1 }

    Write-Host "=== [4/5] Run Independent Python Colebrook-White Mathematical Reference ==="
    & python tools/simulation_lab/independent_hydraulic_reference.py reports/benchmarks_m2/independent_reference.json | Tee-Object -FilePath (Join-Path $logsDir "m2_independent_reference.log")
    if ($LASTEXITCODE -ne 0) { Write-Error "Independent Python reference script failed!"; exit 1 }

    Write-Host "=== [5/5] Verify M2 Visual QA Captures & Benchmark Artifacts ==="
    $requiredM2 = @(
        "reports/visual_qa_m2/m2_h04_pump_station_ptbr.png",
        "reports/visual_qa_m2/m2_h04_pump_station_en.png",
        "reports/visual_qa_m2/m2_h06_shutoff_deadhead.png",
        "reports/visual_qa_m2/m2_h08_recirculation_flow_overlay.png",
        "reports/visual_qa_m2/m2_h09_overflow_boundary.png",
        "reports/visual_qa_m2/m2_h12_multifacility.png",
        "reports/visual_qa_m2/m2_live_s3_500eq_pressure_overlay.png",
        "reports/visual_qa_m2/m2_live_s3_500eq_energy_overlay.png",
        "reports/benchmarks_m2/m2_headless_benchmarks.json",
        "reports/benchmarks_m2/m2_headless_benchmarks.csv",
        "reports/benchmarks_m2/integrated_raw/m2_int_s1_25eq_900p_med.json",
        "reports/benchmarks_m2/integrated_raw/m2_int_s2_100eq_720p_med.json",
        "reports/benchmarks_m2/integrated_raw/m2_int_s3_500eq_720p_med.json"
    )
    foreach ($f in $requiredM2) {
        if (-not (Test-Path $f)) {
            Write-Error "Missing required M2 artifact: $f"
            exit 1
        }
    }
    Write-Host "[OK] All M2 Visual QA PNGs and headless/integrated benchmark artifacts verified."

    $sw.Stop()
    Write-Host "M2_VERIFY_ALL=PASS ($([math]::Round($sw.Elapsed.TotalSeconds, 2))s)"
    exit 0
}
finally {
    Pop-Location
}
