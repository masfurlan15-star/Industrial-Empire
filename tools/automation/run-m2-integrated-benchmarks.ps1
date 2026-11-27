[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$godotExe = Join-Path $repoRoot ".tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
$gameDir = Join-Path $repoRoot "src\IndustrialEmpire.Game"
$rawDir = Join-Path $repoRoot "reports\benchmarks_m2\integrated_raw"
New-Item -ItemType Directory -Force -Path $rawDir | Out-Null

$runs = @(
    @{ Id = "m2_int_h04_900p_med";    Scen = "h04"; Res = "1600x900"; Qual = "medium"; Dur = 20 },
    @{ Id = "m2_int_h12_900p_med";    Scen = "h12"; Res = "1600x900"; Qual = "medium"; Dur = 20 },
    @{ Id = "m2_int_s1_25eq_900p_med"; Scen = "s1"; Res = "1600x900"; Qual = "medium"; Dur = 30 },
    @{ Id = "m2_int_s2_100eq_720p_med"; Scen = "s2"; Res = "1280x720"; Qual = "medium"; Dur = 30 },
    @{ Id = "m2_int_s3_500eq_720p_med"; Scen = "s3"; Res = "1280x720"; Qual = "medium"; Dur = 30 },
    @{ Id = "m2_int_s3_500eq_900p_low"; Scen = "s3"; Res = "1600x900"; Qual = "low";    Dur = 30 }
)

Push-Location $repoRoot
try {
    foreach ($r in $runs) {
        $outJson = Join-Path $rawDir "$($r.Id).json"
        Write-Host ">>> [$($r.Id)] scen=$($r.Scen) res=$($r.Res) qual=$($r.Qual) dur=$($r.Dur)s"

        $prev = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        $output = & $godotExe --path $gameDir --rendering-method forward_plus --resolution $r.Res -- --m2-bench --scenario $r.Scen --quality $r.Qual --camera-mode sweep --warmup-sec 4 --duration-sec $r.Dur --out $outJson 2>&1
        $exitCode = $LASTEXITCODE
        $ErrorActionPreference = $prev

        if ($exitCode -ne 0 -or -not (Test-Path $outJson)) {
            Write-Error "M2 integrated benchmark failed for $($r.Id) (exit=$exitCode): $output"
            exit 1
        }

        $d = Get-Content $outJson -Raw | ConvertFrom-Json
        Write-Host "<<< [$($r.Id)] PASS | avgFPS=$($d.avgFps) med=$($d.medianFps) 1%low=$($d.low1PercentFps) P95=$($d.p95FrameTimeMs)ms draws=$($d.drawCalls) physTick=$($d.avgStateDriverMs)ms sync=$($d.avgVisualSyncMs)ms massOk=$($d.massConserved) VRAM=$($d.videoMemMb)MB"
    }

    Write-Host "M2_INTEGRATED_BENCH_SUITE=PASS"
    exit 0
}
finally {
    Pop-Location
}
