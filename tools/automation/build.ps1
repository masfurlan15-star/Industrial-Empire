[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug"
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
Push-Location $repoRoot

try {
    Write-Output "=== [1/2] Building Pure .NET Solution (Core, Application, SimulationLab, Tests) ==="
    & dotnet build "IndustrialEmpire.sln" --configuration $Configuration
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Pure .NET solution build failed with exit code $LASTEXITCODE."
        exit $LASTEXITCODE
    }

    Write-Output "=== [2/2] Building Godot 4 .NET Game Project ==="
    $gameProj = Join-Path $repoRoot "src\IndustrialEmpire.Game\IndustrialEmpire.Game.csproj"
    & dotnet build $gameProj --configuration $Configuration
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Godot Game project build failed with exit code $LASTEXITCODE."
        exit $LASTEXITCODE
    }

    Write-Output "BUILD_STATUS=PASS"
    exit 0
}
finally {
    Pop-Location
}
