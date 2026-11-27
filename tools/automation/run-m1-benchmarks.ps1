[CmdletBinding()]
param(
    [int]$PrimaryDurationSec = 60,
    [int]$SecondaryDurationSec = 25,
    [int]$WarmupSec = 5,
    [int]$PrimaryRepeats = 3
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$godotExe = Join-Path $repoRoot ".tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
$gameDir = Join-Path $repoRoot "src\IndustrialEmpire.Game"
$outDir = Join-Path $repoRoot "reports\benchmarks\raw"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

if (-not (Test-Path $godotExe)) {
    Write-Error "Godot 4.7.2 .NET not found at $godotExe"
    exit 1
}

function Invoke-GodotBench {
    param(
        [string]$Id,
        [string]$Renderer,
        [string]$Resolution,
        [string]$Proposal,
        [string]$Quality,
        [int]$DurationSec,
        [switch]$BenchSwitch
    )

    $jsonPath = Join-Path $outDir "$Id.json"
    $args = @(
        "--path", $gameDir,
        "--rendering-method", $Renderer,
        "--resolution", $Resolution,
        "--",
        "--m1-bench",
        "--proposal", $Proposal,
        "--quality", $Quality,
        "--warmup-sec", "$WarmupSec",
        "--duration-sec", "$DurationSec",
        "--out", $jsonPath
    )
    if ($BenchSwitch) { $args += "--bench-switch" }

    Write-Host ">>> [$Id] renderer=$Renderer res=$Resolution prop=$Proposal qual=$Quality dur=${DurationSec}s ..."
    $timeoutSec = $WarmupSec + $DurationSec + 90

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

    $stdoutTask = $proc.StandardOutput.ReadToEndAsync()
    $stderrTask = $proc.StandardError.ReadToEndAsync()

    if (-not $proc.WaitForExit($timeoutSec * 1000)) {
        try { $proc.Kill() } catch {}
        Write-Warning "Benchmark $Id timed out after ${timeoutSec}s (checking if JSON was already written)."
    }

    $stdout = $stdoutTask.Result
    $stderr = $stderrTask.Result

    if (Test-Path $jsonPath) {
        $data = Get-Content $jsonPath -Raw | ConvertFrom-Json
        Write-Host "<<< [$Id] PASS | actualRes=$($data.resolution) avgFPS=$($data.avgFps) medFPS=$($data.medianFps) 1%low=$($data.low1PercentFps) draws=$($data.drawCalls) tris=$($data.primitivesTriangles) RAM=$($data.staticRamMb)MB VRAM=$($data.videoMemMb)MB"
    } else {
        Write-Warning "Benchmark $Id produced no JSON! ExitCode=$($proc.ExitCode)"
        Write-Host $stdout
        Write-Host $stderr
        return $false
    }
    return $true
}

# 1. Renderer Comparison Matrix (1280x720, Medium, Proposal A) — skip if already freshly recorded in this session
foreach ($rend in @("forward_plus", "mobile", "gl_compatibility")) {
    $existing = Join-Path $outDir "renderer_${rend}_720p_med_a.json"
    if (-not (Test-Path $existing)) {
        [void](Invoke-GodotBench -Id "renderer_${rend}_720p_med_a" -Renderer $rend -Resolution "1280x720" -Proposal "a" -Quality "medium" -DurationSec $SecondaryDurationSec)
    } else {
        Write-Host ">>> [renderer_${rend}_720p_med_a] reusing freshly recorded renderer comparison JSON."
    }
}

# 2. Primary Sustained Multi-Resolution Benchmarks (3 x 60s each on winning Forward+ renderer, Proposal A, Medium)
foreach ($res in @("1280x720", "1600x900", "1920x1080")) {
    for ($run = 1; $run -le $PrimaryRepeats; $run++) {
        $doSwitch = ($res -eq "1920x1080" -and $run -eq $PrimaryRepeats)
        [void](Invoke-GodotBench -Id "primary_forward_plus_${res}_med_a_r${run}" -Renderer "forward_plus" -Resolution $res -Proposal "a" -Quality "medium" -DurationSec $PrimaryDurationSec -BenchSwitch:$doSwitch)
    }
}

# 3. Quality Presets (Low / High), Proposal B, and Compatibility 1080p Reference
[void](Invoke-GodotBench -Id "preset_forward_plus_1600x900_low_a"  -Renderer "forward_plus"     -Resolution "1600x900"  -Proposal "a" -Quality "low"    -DurationSec $SecondaryDurationSec)
[void](Invoke-GodotBench -Id "preset_forward_plus_1600x900_high_a" -Renderer "forward_plus"     -Resolution "1600x900"  -Proposal "a" -Quality "high"   -DurationSec $SecondaryDurationSec)
[void](Invoke-GodotBench -Id "proposal_b_forward_plus_1600x900_med"  -Renderer "forward_plus"   -Resolution "1600x900"  -Proposal "b" -Quality "medium" -DurationSec $SecondaryDurationSec)
[void](Invoke-GodotBench -Id "proposal_b_forward_plus_1600x900_high" -Renderer "forward_plus"   -Resolution "1600x900"  -Proposal "b" -Quality "high"   -DurationSec $SecondaryDurationSec)
[void](Invoke-GodotBench -Id "proposal_b_forward_plus_1080p_med"     -Renderer "forward_plus"   -Resolution "1920x1080" -Proposal "b" -Quality "medium" -DurationSec $SecondaryDurationSec)
[void](Invoke-GodotBench -Id "compat_gl_1080p_med_a"                 -Renderer "gl_compatibility" -Resolution "1920x1080" -Proposal "a" -Quality "medium" -DurationSec $SecondaryDurationSec)

Write-Host "M1_BENCHMARK_SUITE=DONE"
exit 0
