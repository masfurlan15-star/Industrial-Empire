param(
    [int]$WarmupSec = 3,
    [int]$DurationSec = 18
)

$ErrorActionPreference = 'Stop'
$wsRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$godotExe = Join-Path $wsRoot '.tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe'
$gameDir = Join-Path $wsRoot 'src\IndustrialEmpire.Game'
$outDir = Join-Path $wsRoot 'reports\benchmarks_m4\integrated_raw'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$runs = @(
    @{ Name = 'm4_01_auto_25eq_900p_med';   Eq = 25;   Res = '1600x900'; Qual = 'medium'; Mode = '--m4-bench' },
    @{ Name = 'm4_02_auto_100eq_720p_med';  Eq = 100;  Res = '1280x720'; Qual = 'medium'; Mode = '--m4-bench' },
    @{ Name = 'm4_03_auto_500eq_720p_med';  Eq = 500;  Res = '1280x720'; Qual = 'medium'; Mode = '--m4-bench' },
    @{ Name = 'm4_04_auto_1000eq_720p_low'; Eq = 1000; Res = '1280x720'; Qual = 'low';    Mode = '--m4-bench' }
)

$results = @()
foreach ($r in $runs) {
    $jsonOut = Join-Path $outDir ($r.Name + '.json')
    Write-Host "=== Running $($r.Name) (eq=$($r.Eq), $($r.Res), $($r.Qual)) ==="
    $ErrorActionPreference = 'Continue'
    & $godotExe --path $gameDir --resolution $r.Res -- $r.Mode --m4-equipments $r.Eq --quality $r.Qual --camera-mode sweep --warmup-sec $WarmupSec --duration-sec $DurationSec --out $jsonOut 2>&1 | Out-Host
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($code -ne 0 -or !(Test-Path $jsonOut)) {
        throw "M4 benchmark $($r.Name) failed (exit=$code)."
    }
    $data = Get-Content $jsonOut -Raw | ConvertFrom-Json
    $results += [PSCustomObject]@{
        Run = $r.Name
        Equipments = $data.equipmentCount
        PLCs = $data.controllersCount
        Signals = $data.registeredSignals
        Scans = $data.logicalScansExecuted
        Resolution = $data.resolution
        Quality = $data.qualityPreset
        CompileMs = $data.m3CompileMs
        AvgFPS = $data.avgFps
        Low1PctFPS = $data.low1PercentFps
        P95Ms = $data.p95FrameTimeMs
        DrawCalls = $data.drawCalls
        PhysAutoMs = $data.avgStateDriverMs
        SyncMs = $data.avgVisualSyncMs
        MassOk = $data.massConserved
    }
}

$csvPath = Join-Path $wsRoot 'reports\benchmarks_m4\m4_integrated_benchmarks.csv'
$results | Export-Csv -NoTypeInformation -Encoding UTF8 -Path $csvPath
$results | Format-Table -AutoSize
Write-Host "M4_INTEGRATED_BENCH_CSV=$csvPath"
Write-Host "M4_INTEGRATED_BENCH_STATUS=PASS"
