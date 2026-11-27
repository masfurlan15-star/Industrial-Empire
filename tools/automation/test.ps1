[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
Push-Location $repoRoot

try {
    Write-Output "=== [1/2] Running Pure .NET Unit & Integration Tests (xUnit) ==="
    $testArgs = @("test", "IndustrialEmpire.sln", "--configuration", $Configuration, "--verbosity", "normal")
    if ($NoBuild) {
        $testArgs += "--no-build"
    }
    & dotnet @testArgs
    if ($LASTEXITCODE -ne 0) {
        Write-Error "dotnet test failed with exit code $LASTEXITCODE."
        exit $LASTEXITCODE
    }

    Write-Output "=== [2/2] Validating Asset Registry Schema & Licensing Gate ==="
    & python "tools/asset_pipeline/validate_registry.py" "assets/ASSET_REGISTRY.json"
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Asset registry validation failed with exit code $LASTEXITCODE."
        exit $LASTEXITCODE
    }

    Write-Output "TEST_STATUS=PASS"
    exit 0
}
finally {
    Pop-Location
}
