[CmdletBinding()]
param(
    [int]$WarmupSec = 4,
    [int]$DurationSec = 18
)

$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$godot = Join-Path $repoRoot ".tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
$outDir = Join-Path $repoRoot "reports\benchmarks_m3\integrated_raw"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$runs = @(
    @{ Name = "m3_int_25eq_900p_med";  Eq = 25;  Res = "1600x900"; Qual = "medium" },
    @{ Name = "m3_int_100eq_720p_med"; Eq = 100; Res = "1280x720"; Qual = "medium" },
    @{ Name = "m3_int_500eq_720p_med"; Eq = 500; Res = "1280x720"; Qual = "medium" }
)

Push-Location $repoRoot
try {
    $allOk = $true
    foreach ($r in $runs) {
        $jsonPath = Join-Path $outDir "$($r.Name).json"
        Write-Host "=== Running M3 Integrated Benchmark: $($r.Name) (eq=$($r.Eq), $($r.Res), $($r.Qual)) ==="
        $output = & $godot --path src/IndustrialEmpire.Game --resolution $r.Res -- --m3-bench --m3-equipments $r.Eq --quality $r.Qual --warmup-sec $WarmupSec --duration-sec $DurationSec --out $jsonPath 2>&1
        $output | ForEach-Object { Write-Host $_ }
        $passLine = ($output | Select-String "M3_BENCH_STATUS=PASS")
        if (-not $passLine -or -not (Test-Path $jsonPath)) {
            Write-Host "[FAIL] Benchmark $($r.Name) did not report PASS or missing output JSON."
            $allOk = $false
        }
    }

    if ($allOk) {
        Write-Host "M3_INTEGRATED_BENCH_SUITE=PASS"
        exit 0
    } else {
        Write-Host "M3_INTEGRATED_BENCH_SUITE=FAIL"
        exit 1
    }
}
finally {
    Pop-Location
}
