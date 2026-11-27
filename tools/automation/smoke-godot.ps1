[CmdletBinding()]
param(
    [UInt64]$Seed = 20261127,
    [int]$Ticks = 120,
    [string]$ExpectedDigest = ""
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
Push-Location $repoRoot

try {
    $godotExe = if ($env:GODOT_DOTNET_EXE -and (Test-Path $env:GODOT_DOTNET_EXE)) {
        $env:GODOT_DOTNET_EXE
    } else {
        Join-Path $repoRoot ".tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
    }

    if (-not (Test-Path $godotExe)) {
        Write-Error "Godot 4 .NET executable not found at '$godotExe'. Set GODOT_DOTNET_EXE or install portable Godot 4.7.2 .NET."
        exit 1
    }

    $gameDir = Join-Path $repoRoot "src\IndustrialEmpire.Game"

    Write-Output "=== [1/2] Godot 4 .NET Project Headless Import ==="
    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $importOutput = (& $godotExe --headless --path $gameDir --import --quit 2>&1) | ForEach-Object { "$_" }
        $importExit = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $prevPref
    }
    $importOutput | ForEach-Object { Write-Output $_ }
    if ($importExit -ne 0) {
        Write-Error "Godot headless import failed with exit code $importExit."
        exit $importExit
    }

    Write-Output "=== [2/2] Godot 4 .NET Headless Game -> Application -> Core Smoke ==="
    $smokeArgs = @("--headless", "--path", $gameDir, "--", "--smoke", "--seed", "$Seed", "--ticks", "$Ticks")
    if (-not [string]::IsNullOrWhiteSpace($ExpectedDigest)) {
        $smokeArgs += @("--expected-digest", $ExpectedDigest)
    }

    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = (& $godotExe @smokeArgs 2>&1) | ForEach-Object { "$_" }
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $prevPref
    }
    $output | ForEach-Object { Write-Output $_ }

    if ($exitCode -ne 0) {
        Write-Error "Godot headless smoke failed with exit code $exitCode."
        exit $exitCode
    }

    $hasPass = $output | Where-Object { $_ -match "GODOT_SMOKE_STATUS=PASS" }
    if (-not $hasPass) {
        Write-Error "Godot headless smoke exited 0 but did not emit GODOT_SMOKE_STATUS=PASS."
        exit 1
    }

    exit 0
}
finally {
    Pop-Location
}
