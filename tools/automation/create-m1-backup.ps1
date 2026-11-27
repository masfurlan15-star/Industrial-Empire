[CmdletBinding()]
param(
    [string]$TagName = "M1_0.2.0"
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$backupDir = Join-Path $repoRoot "backups"
New-Item -ItemType Directory -Force -Path $backupDir | Out-Null

$zipPath = Join-Path $backupDir "IndustrialEmpire_${TagName}_backup.zip"

Push-Location $repoRoot
try {
    # git archive automatically excludes .git, .tools, .godot, bin, obj, builds, backups and any untracked cache!
    & git archive --format=zip --output=$zipPath HEAD
    if ($LASTEXITCODE -ne 0) {
        Write-Error "git archive failed with exit code $LASTEXITCODE."
        exit $LASTEXITCODE
    }

    $sha = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $sizeMb = [math]::Round((Get-Item $zipPath).Length / 1MB, 2)
    Write-Output "BACKUP_PATH=$zipPath"
    Write-Output "BACKUP_SIZE_MB=$sizeMb"
    Write-Output "BACKUP_SHA256=$sha"
    Write-Output "BACKUP_STATUS=PASS"
    exit 0
}
finally {
    Pop-Location
}
