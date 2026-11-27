[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path

function Resolve-GodotDotNetExe {
    if ($env:GODOT_DOTNET_EXE -and (Test-Path $env:GODOT_DOTNET_EXE)) {
        return $env:GODOT_DOTNET_EXE
    }

    $localCandidate = Join-Path $repoRoot ".tools\godot-dotnet\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
    if (Test-Path $localCandidate) {
        return $localCandidate
    }

    return $null
}

Write-Output "=== Industrial Empire — Environment Check (M0) ==="
Write-Output "Timestamp : $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz')"
Write-Output "Workspace : $repoRoot"

$missingRequired = @()

foreach ($tool in @("git", "dotnet", "python")) {
    $cmd = Get-Command $tool -ErrorAction SilentlyContinue
    if (-not $cmd) {
        Write-Output "[FAIL] Required tool '$tool' not found in PATH."
        $missingRequired += $tool
    } else {
        $ver = switch ($tool) {
            "git"    { (& git --version) -join " " }
            "dotnet" { (& dotnet --version) -join " " }
            "python" { (& python --version) -join " " }
        }
        Write-Output "[OK]   $tool => $ver ($($cmd.Source))"
    }
}

$godotExe = Resolve-GodotDotNetExe
if (-not $godotExe) {
    Write-Output "[FAIL] Godot 4 .NET executable not found (.tools/godot-dotnet or GODOT_DOTNET_EXE)."
    $missingRequired += "godot-dotnet"
} else {
    $godotVer = (& $godotExe --version) -join " "
    Write-Output "[OK]   godot-dotnet => $godotVer ($godotExe)"
}

$blender = Get-Command blender -ErrorAction SilentlyContinue
if ($blender) {
    $bVer = (& blender --version | Select-Object -First 1)
    Write-Output "[OK]   blender => $bVer ($($blender.Source))"
} else {
    Write-Output "[INFO] blender => Not installed (not required for M0; needed for M1 procedural art pilot)."
}

$monoTemplates = Join-Path $env:APPDATA "Godot\export_templates\4.7.2.stable.mono"
if (Test-Path $monoTemplates) {
    Write-Output "[OK]   godot-export-templates => Found at $monoTemplates"
} else {
    Write-Output "[INFO] godot-export-templates => 4.7.2.stable.mono not installed (Windows export remains BLOCKED until templates are installed)."
}

if ($missingRequired.Count -gt 0) {
    Write-Error "Missing required M0 prerequisites: $($missingRequired -join ', ')"
    exit 1
}

Write-Output "ENV_CHECK_STATUS=PASS"
exit 0
