[CmdletBinding()]
param(
    [int]$PrimaryDurationSec = 60,
    [int]$SecondaryDurationSec = 25,
    [int]$TriageDurationSec = 20,
    [int]$WarmupSec = 5,
    [int]$PrimaryRepeats = 3
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$godotExe = Join-Path $repoRoot ".tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
$gameDir = Join-Path $repoRoot "src\IndustrialEmpire.Game"
$outDir = Join-Path $repoRoot "reports\benchmarks_m1_1\raw"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

# Check read-only thermal telemetry availability (no elevation!)
$thermalInfo = "Unavailable without Windows admin privileges (WMI MSAcpi_ThermalZoneTemperature requires elevation)."
try {
    $t = Get-CimInstance -Namespace root/wmi -ClassName MSAcpi_ThermalZoneTemperature -ErrorAction Stop | Select-Object -First 1
    if ($t) {
        $celsius = [math]::Round(($t.CurrentTemperature / 10.0) - 273.15, 1)
        $thermalInfo = "${celsius} C (WMI MSAcpi_ThermalZoneTemperature)"
    }
} catch {}
$thermalInfo | Out-File -FilePath (Join-Path $repoRoot "reports\benchmarks_m1_1\thermal_probe.txt") -Encoding utf8
Write-Host "Thermal probe: $thermalInfo"

function Invoke-M11Bench {
    param(
        [string]$Id,
        [string]$Renderer,
        [string]$Scenario,
        [string]$RenderMode,
        [string]$Resolution,
        [string]$Quality,
        [string]$CameraMode = "sweep",
        [double]$StateRate = 0.0,
        [int]$DurationSec = 25,
        [switch]$SelectEquip
    )

    $jsonPath = Join-Path $outDir "$Id.json"
    $args = @(
        "--path", $gameDir,
        "--rendering-method", $Renderer,
        "--resolution", $Resolution,
        "--",
        "--m11-bench",
        "--scenario", $Scenario,
        "--render-mode", $RenderMode,
        "--quality", $Quality,
        "--camera-mode", $CameraMode,
        "--state-rate", "$StateRate",
        "--warmup-sec", "$WarmupSec",
        "--duration-sec", "$DurationSec",
        "--out", $jsonPath
    )
    if ($SelectEquip) { $args += "--select-equip" }

    Write-Host ">>> [$Id] rend=$Renderer scen=$Scenario mode=$RenderMode res=$Resolution qual=$Quality cam=$CameraMode st=$StateRate dur=${DurationSec}s"
    $timeoutSec = $WarmupSec + $DurationSec + 100

    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $godotExe
    $psi.Arguments = ($args | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $false

    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    [void]$proc.Start()
    $outTask = $proc.StandardOutput.ReadToEndAsync()
    $errTask = $proc.StandardError.ReadToEndAsync()

    if (-not $proc.WaitForExit($timeoutSec * 1000)) {
        try { $proc.Kill() } catch {}
        Write-Warning "Benchmark $Id timed out after ${timeoutSec}s (safe interruption)."
    }

    [void]$outTask.Result
    [void]$errTask.Result

    if (Test-Path $jsonPath) {
        $d = Get-Content $jsonPath -Raw | ConvertFrom-Json
        Write-Host "<<< [$Id] PASS | avgFPS=$($d.avgFps) med=$($d.medianFps) 1%low=$($d.low1PercentFps) P95=$($d.p95FrameTimeMs)ms draws=$($d.drawCalls) tris=$($d.primitivesTriangles) lod=$($d.lod0Count)/$($d.lod1Count)/$($d.lod2Count)/$($d.lod3Count) sync=$($d.avgVisualSyncMs)ms VRAM=$($d.videoMemMb)MB"
        return $true
    } else {
        Write-Warning "Benchmark $Id produced no JSON (ExitCode=$($proc.ExitCode))."
        return $false
    }
}

# === 1. Mode Comparison on S2 (100 eq, 1280x720, Medium, identical camera & seed) ===
[void](Invoke-M11Bench -Id "triage_s2_tech_nodes_720p_med"    -Renderer "forward_plus" -Scenario "s2" -RenderMode "tech"          -Resolution "1280x720" -Quality "medium" -DurationSec $TriageDurationSec)
[void](Invoke-M11Bench -Id "triage_s2_diorama_nodes_720p_med" -Renderer "forward_plus" -Scenario "s2" -RenderMode "diorama"       -Resolution "1280x720" -Quality "medium" -DurationSec $TriageDurationSec)
[void](Invoke-M11Bench -Id "triage_s2_air_lod_nodes_720p_med" -Renderer "forward_plus" -Scenario "s2" -RenderMode "air_lod"       -Resolution "1280x720" -Quality "medium" -DurationSec $TriageDurationSec)
[void](Invoke-M11Bench -Id "triage_s2_air_instanced_720p_med" -Renderer "forward_plus" -Scenario "s2" -RenderMode "air_instanced" -Resolution "1280x720" -Quality "medium" -DurationSec $TriageDurationSec)

# === 2. Renderer Re-Evaluation at Large Scale (S3 500 eq, 1280x720, Medium) ===
[void](Invoke-M11Bench -Id "rend_s3_forward_plus_720p_med" -Renderer "forward_plus"     -Scenario "s3" -RenderMode "air_instanced" -Resolution "1280x720" -Quality "medium" -DurationSec $SecondaryDurationSec)
[void](Invoke-M11Bench -Id "rend_s3_compat_gl_720p_med"    -Renderer "gl_compatibility" -Scenario "s3" -RenderMode "air_instanced" -Resolution "1280x720" -Quality "medium" -DurationSec $SecondaryDurationSec)

# === 3. Primary Sustained Benchmarks — 3 x 60s each (S1 900p, S2 900p, S3 720p) ===
for ($r = 1; $r -le $PrimaryRepeats; $r++) {
    [void](Invoke-M11Bench -Id "primary_s1_air_900p_med_r${r}" -Renderer "forward_plus" -Scenario "s1" -RenderMode "air_instanced" -Resolution "1600x900" -Quality "medium" -DurationSec $PrimaryDurationSec)
}
for ($r = 1; $r -le $PrimaryRepeats; $r++) {
    [void](Invoke-M11Bench -Id "primary_s2_air_900p_med_r${r}" -Renderer "forward_plus" -Scenario "s2" -RenderMode "air_instanced" -Resolution "1600x900" -Quality "medium" -DurationSec $PrimaryDurationSec)
}
for ($r = 1; $r -le $PrimaryRepeats; $r++) {
    [void](Invoke-M11Bench -Id "primary_s3_air_720p_med_r${r}" -Renderer "forward_plus" -Scenario "s3" -RenderMode "air_instanced" -Resolution "1280x720" -Quality "medium" -DurationSec $PrimaryDurationSec)
}

# === 4. Separated Conditions on S3 (Static Cam vs Sweep+Selection vs 25% State vs 100% State) ===
[void](Invoke-M11Bench -Id "cond_s3_static_720p_med"    -Renderer "forward_plus" -Scenario "s3" -RenderMode "air_instanced" -Resolution "1280x720" -Quality "medium" -CameraMode "static" -StateRate 0.0  -DurationSec $SecondaryDurationSec)
[void](Invoke-M11Bench -Id "cond_s3_selected_720p_med"  -Renderer "forward_plus" -Scenario "s3" -RenderMode "air_instanced" -Resolution "1280x720" -Quality "medium" -CameraMode "sweep"  -StateRate 0.0  -SelectEquip -DurationSec $SecondaryDurationSec)
[void](Invoke-M11Bench -Id "cond_s3_state25_720p_med"   -Renderer "forward_plus" -Scenario "s3" -RenderMode "air_instanced" -Resolution "1280x720" -Quality "medium" -CameraMode "sweep"  -StateRate 0.25 -DurationSec $SecondaryDurationSec)
[void](Invoke-M11Bench -Id "cond_s3_state100_720p_med"  -Renderer "forward_plus" -Scenario "s3" -RenderMode "air_instanced" -Resolution "1280x720" -Quality "medium" -CameraMode "sweep"  -StateRate 1.0  -DurationSec $SecondaryDurationSec)

# === 5. Multi-Resolution & Quality Presets on S3 (900p Low/Med/High & 1080p Med) ===
[void](Invoke-M11Bench -Id "res_s3_air_900p_low"   -Renderer "forward_plus" -Scenario "s3" -RenderMode "air_instanced" -Resolution "1600x900"  -Quality "low"    -DurationSec $SecondaryDurationSec)
[void](Invoke-M11Bench -Id "res_s3_air_900p_med"   -Renderer "forward_plus" -Scenario "s3" -RenderMode "air_instanced" -Resolution "1600x900"  -Quality "medium" -DurationSec $SecondaryDurationSec)
[void](Invoke-M11Bench -Id "res_s3_air_900p_high"  -Renderer "forward_plus" -Scenario "s3" -RenderMode "air_instanced" -Resolution "1600x900"  -Quality "high"   -DurationSec $SecondaryDurationSec)
[void](Invoke-M11Bench -Id "res_s3_air_1080p_med"  -Renderer "forward_plus" -Scenario "s3" -RenderMode "air_instanced" -Resolution "1920x1080" -Quality "medium" -DurationSec $SecondaryDurationSec)

# === 6. High-Scale & Exploratory Stress Scenarios (S4 = 1,000 eq & S5 = 2,500 eq) ===
[void](Invoke-M11Bench -Id "scale_s4_1000eq_fp_720p_med"     -Renderer "forward_plus"     -Scenario "s4" -RenderMode "air_instanced" -Resolution "1280x720" -Quality "medium" -StateRate 0.25 -DurationSec $SecondaryDurationSec)
[void](Invoke-M11Bench -Id "scale_s4_1000eq_fp_900p_low"     -Renderer "forward_plus"     -Scenario "s4" -RenderMode "air_instanced" -Resolution "1600x900" -Quality "low"    -StateRate 0.25 -DurationSec $SecondaryDurationSec)
[void](Invoke-M11Bench -Id "scale_s4_1000eq_compat_720p_med" -Renderer "gl_compatibility" -Scenario "s4" -RenderMode "air_instanced" -Resolution "1280x720" -Quality "medium" -StateRate 0.25 -DurationSec $SecondaryDurationSec)
[void](Invoke-M11Bench -Id "scale_s5_2500eq_fp_720p_low"     -Renderer "forward_plus"     -Scenario "s5" -RenderMode "air_instanced" -Resolution "1280x720" -Quality "low"    -StateRate 0.25 -DurationSec $TriageDurationSec)
[void](Invoke-M11Bench -Id "scale_s5_2500eq_compat_720p_low" -Renderer "gl_compatibility" -Scenario "s5" -RenderMode "air_instanced" -Resolution "1280x720" -Quality "low"    -StateRate 0.25 -DurationSec $TriageDurationSec)

Write-Host "M11_BENCHMARK_SUITE=DONE"
exit 0
