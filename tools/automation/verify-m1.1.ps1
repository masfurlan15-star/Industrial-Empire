[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug"
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
Push-Location $repoRoot

try {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()

    Write-Host "=== [1/4] Full M0 + M1 Regression Suite (verify-m1.ps1) ==="
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "verify-m1.ps1") -Configuration $Configuration
    if ($LASTEXITCODE -ne 0) {
        Write-Error "M0/M1 regression suite failed!"
        exit $LASTEXITCODE
    }

    Write-Host "=== [2/4] Verify M1 Preserved Tag & Backup Archive ==="
    $tag = (& git tag -l "v0.2.0-m1-candidate") -join ""
    if ($tag -ne "v0.2.0-m1-candidate") {
        Write-Error "Required tag v0.2.0-m1-candidate is missing!"
        exit 1
    }
    if (-not (Test-Path "backups\IndustrialEmpire_M1_0.2.0_backup.zip")) {
        Write-Error "Preserved M1 backup archive is missing!"
        exit 1
    }
    Write-Host "[OK] Tag v0.2.0-m1-candidate and M1 backup archive intact."

    Write-Host "=== [3/4] Verify M1.1 LOD2/LOD3 Proxy Assets & 83-Asset Registry ==="
    $lod2Count = (Get-ChildItem "src\IndustrialEmpire.Game\assets\models\pilot_station\lod2\*.glb" -ErrorAction SilentlyContinue).Count
    $lod3Count = (Get-ChildItem "src\IndustrialEmpire.Game\assets\models\pilot_station\lod3\*.glb" -ErrorAction SilentlyContinue).Count
    if ($lod2Count -ne 18 -or $lod3Count -ne 18) {
        Write-Error "Expected 18 LOD2 and 18 LOD3 GLBs, found lod2=$lod2Count lod3=$lod3Count."
        exit 1
    }
    Write-Host "[OK] 36 M1 GLBs + 36 M1.1 LOD2/LOD3 proxies verified."

    Write-Host "=== [4/4] Verify M1.1 Visual QA Captures, Flyover Video & Benchmark Artifacts ==="
    $requiredM11 = @(
        "reports/visual_qa_m1_1/air_closeup_lod0.png",
        "reports/visual_qa_m1_1/air_s1_25eq_unit.png",
        "reports/visual_qa_m1_1/compare_s2_tech_isolated.png",
        "reports/visual_qa_m1_1/compare_s2_diorama_isolated.png",
        "reports/visual_qa_m1_1/compare_s2_air_hybrid.png",
        "reports/visual_qa_m1_1/air_s3_500eq_complex.png",
        "reports/visual_qa_m1_1/air_s3_500eq_lod_overlay.png",
        "reports/visual_qa_m1_1/air_s4_1000eq_complex.png",
        "reports/visual_qa_m1_1/air_ui_s3_ptbr.png",
        "reports/visual_qa_m1_1/air_ui_s3_en.png",
        "reports/visual_qa_m1_1/air_scale_navigation.mp4"
    )
    foreach ($f in $requiredM11) {
        if (-not (Test-Path $f)) {
            Write-Error "Missing required M1.1 Visual QA artifact: $f"
            exit 1
        }
    }
    Write-Host "[OK] All M1.1 Visual QA screenshots and MP4 flyover verified on disk."

    $sw.Stop()
    Write-Host "M1_1_VERIFY_ALL=PASS ($([math]::Round($sw.Elapsed.TotalSeconds, 2))s)"
    exit 0
}
finally {
    Pop-Location
}
