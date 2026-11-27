[CmdletBinding()]
param(
    [UInt64]$Seed = 20261127,
    [int]$Ticks = 120,
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug"
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$logsDir = Join-Path $repoRoot "reports\logs"
New-Item -ItemType Directory -Force -Path $logsDir | Out-Null

$swTotal = [System.Diagnostics.Stopwatch]::StartNew()
$results = @()

function Invoke-Step {
    param(
        [string]$Name,
        [string]$LogFile,
        [string]$ScriptPath,
        [string[]]$ScriptArgs = @()
    )

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $logPath = Join-Path $logsDir $LogFile
    Write-Host ">>> Running: $Name ..."

    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $allArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $ScriptPath) + $ScriptArgs
        $output = & powershell @allArgs 2>&1
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $prevPref
    }
    $sw.Stop()

    $lines = @($output | ForEach-Object { "$_" })
    $lines | Out-File -FilePath $logPath -Encoding utf8
    $status = if ($exitCode -eq 0) { "PASS" } else { "FAIL" }
    Write-Host "<<< $Name : $status ($([math]::Round($sw.Elapsed.TotalSeconds, 2))s) -> reports/logs/$LogFile"

    return [PSCustomObject]@{
        Step = $Name
        Status = $status
        ExitCode = $exitCode
        DurationSec = [math]::Round($sw.Elapsed.TotalSeconds, 2)
        LogPath = "reports/logs/$LogFile"
        Output = $lines
    }
}

$r1 = Invoke-Step -Name "Environment Check" -LogFile "env_check.log" -ScriptPath (Join-Path $PSScriptRoot "check-env.ps1")
$results += $r1
if ($r1.ExitCode -ne 0) { exit $r1.ExitCode }

$r2 = Invoke-Step -Name "Build (.NET Core/App/CLI/Tests + Godot Game)" -LogFile "dotnet_build.log" -ScriptPath (Join-Path $PSScriptRoot "build.ps1") -ScriptArgs @("-Configuration", $Configuration)
$results += $r2
if ($r2.ExitCode -ne 0) { exit $r2.ExitCode }

$r3 = Invoke-Step -Name "Tests (xUnit + Asset Registry)" -LogFile "dotnet_test.log" -ScriptPath (Join-Path $PSScriptRoot "test.ps1") -ScriptArgs @("-Configuration", $Configuration, "-NoBuild")
$results += $r3
if ($r3.ExitCode -ne 0) { exit $r3.ExitCode }

$r4 = Invoke-Step -Name "SimulationLab CLI Determinism & Round-Trip" -LogFile "cli_determinism.log" -ScriptPath (Join-Path $PSScriptRoot "run-cli.ps1") -ScriptArgs @("-Seed", "$Seed", "-Ticks", "$Ticks", "-Configuration", $Configuration)
$results += $r4
if ($r4.ExitCode -ne 0) { exit $r4.ExitCode }

$cliDigest = ($r4.Output | Where-Object { $_ -match "^CLI_DETERMINISM_DIGEST=(\S+)" } | ForEach-Object { $Matches[1] }) | Select-Object -First 1

$r5 = Invoke-Step -Name "Godot 4 .NET Headless Integration Smoke" -LogFile "godot_smoke.log" -ScriptPath (Join-Path $PSScriptRoot "smoke-godot.ps1") -ScriptArgs @("-Seed", "$Seed", "-Ticks", "$Ticks", "-ExpectedDigest", "$cliDigest")
$results += $r5
if ($r5.ExitCode -ne 0) { exit $r5.ExitCode }

$swTotal.Stop()
Write-Output ""
Write-Output "=== M0 VERIFICATION SUMMARY (Total: $([math]::Round($swTotal.Elapsed.TotalSeconds, 2))s) ==="
$results | Select-Object Step, Status, DurationSec, LogPath | Format-Table -AutoSize
Write-Output "Shared CLI/Godot Canonical Digest: $cliDigest"
Write-Output "M0_VERIFY_ALL=PASS"
exit 0
