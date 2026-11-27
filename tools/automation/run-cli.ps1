[CmdletBinding()]
param(
    [UInt64]$Seed = 20261127,
    [int]$Ticks = 120,
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug"
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
Push-Location $repoRoot

try {
    $cliProj = "tools/simulation_lab/IndustrialEmpire.SimulationLab/IndustrialEmpire.SimulationLab.csproj"

    Write-Output "=== SimulationLab CLI Determinism Run #1 (seed=$Seed, ticks=$Ticks) ==="
    $run1 = (& dotnet run --project $cliProj --configuration $Configuration --no-build -- --seed $Seed --ticks $Ticks)
    if ($LASTEXITCODE -ne 0) {
        Write-Error "SimulationLab run #1 failed with exit code $LASTEXITCODE."
        exit $LASTEXITCODE
    }
    $run1 | ForEach-Object { Write-Output $_ }
    $digest1 = ($run1 | Where-Object { $_ -match "^CanonicalDigest:\s*(\S+)" } | ForEach-Object { $Matches[1] }) | Select-Object -First 1

    Write-Output ""
    Write-Output "=== SimulationLab CLI Determinism Run #2 (seed=$Seed, ticks=$Ticks) ==="
    $run2 = (& dotnet run --project $cliProj --configuration $Configuration --no-build -- --seed $Seed --ticks $Ticks)
    if ($LASTEXITCODE -ne 0) {
        Write-Error "SimulationLab run #2 failed with exit code $LASTEXITCODE."
        exit $LASTEXITCODE
    }
    $run2 | ForEach-Object { Write-Output $_ }
    $digest2 = ($run2 | Where-Object { $_ -match "^CanonicalDigest:\s*(\S+)" } | ForEach-Object { $Matches[1] }) | Select-Object -First 1

    if (-not $digest1 -or -not $digest2 -or $digest1 -ne $digest2) {
        Write-Error "Determinism failure: digest1='$digest1' vs digest2='$digest2'"
        exit 1
    }

    Write-Output ""
    Write-Output "=== SimulationLab CLI Experimental Round-Trip Check ==="
    $rt = (& dotnet run --project $cliProj --configuration $Configuration --no-build -- --seed $Seed --ticks $Ticks --roundtrip-check)
    if ($LASTEXITCODE -ne 0) {
        Write-Error "SimulationLab round-trip check failed with exit code $LASTEXITCODE."
        exit $LASTEXITCODE
    }
    $rt | ForEach-Object { Write-Output $_ }

    Write-Output ""
    Write-Output "CLI_DETERMINISM_DIGEST=$digest1"
    Write-Output "CLI_DETERMINISM_STATUS=PASS"
    exit 0
}
finally {
    Pop-Location
}
