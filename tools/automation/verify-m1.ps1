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

    Write-Host "=== [1/4] M0 Full Regression Pipeline (verify-m0.ps1) ==="
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "verify-m0.ps1") -Configuration $Configuration
    if ($LASTEXITCODE -ne 0) {
        Write-Error "M0 regression pipeline failed!"
        exit $LASTEXITCODE
    }

    Write-Host "=== [2/4] Verify Portable Blender 4.5.9 LTS & Procedural Kit Manifest ==="
    $blenderExe = Join-Path $repoRoot ".tools\blender\blender-4.5.9-windows-x64\blender.exe"
    if (-not (Test-Path $blenderExe)) {
        Write-Error "Portable Blender 4.5.9 LTS not found at $blenderExe"
        exit 1
    }
    $bVer = (& $blenderExe --version | Select-Object -First 1)
    Write-Host "[OK] Blender => $bVer"

    Write-Host "=== [3/4] Validate Asset Registry, Licenses & Geometry Audit ==="
    & python "tools/asset_pipeline/validate_registry.py" "assets/ASSET_REGISTRY.json" | Tee-Object -FilePath (Join-Path $logsDir "m1_asset_registry.log")
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    & python "tools/asset_pipeline/generate_geometry_report.py" | Tee-Object -FilePath (Join-Path $logsDir "m1_geometry_report.log")
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "=== [4/4] Verify Visual QA Screenshots & Benchmark Artifacts Presence ==="
    $requiredPngs = @(
        "reports/visual_qa/proposal_a_isometric.png",
        "reports/visual_qa/proposal_b_isometric.png",
        "reports/visual_qa/proposal_a_pump_closeup.png",
        "reports/visual_qa/proposal_b_pump_closeup.png",
        "reports/visual_qa/ui_proposal_a_ptbr.png",
        "reports/visual_qa/ui_proposal_b_en.png",
        "reports/visual_qa/quality_low_proposal_a.png",
        "reports/visual_qa/quality_medium_proposal_a.png",
        "reports/visual_qa/quality_high_proposal_a.png"
    )
    foreach ($png in $requiredPngs) {
        if (-not (Test-Path $png)) {
            Write-Error "Missing required Visual QA screenshot: $png"
            exit 1
        }
    }
    Write-Host "[OK] All required Visual QA screenshots verified on disk."

    $sw.Stop()
    Write-Host "M1_VERIFY_ALL=PASS ($([math]::Round($sw.Elapsed.TotalSeconds, 2))s)"
    exit 0
}
finally {
    Pop-Location
}
