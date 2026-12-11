#Requires -Version 7.2
<#
.SYNOPSIS
Backs up the local environment, or proves a local backup restores, with the same scripts the servers use.

.DESCRIPTION
Runs scripts/backup/*.sh in a postgres:18-alpine container on the docker compose network, against
ellieappointment_local, the Web project's App_Data/files (uploads) and App_Data/keys (Data Protection keys).
Backups go to backups/ in the repository (git-ignored). See docs/backups.md.

.PARAMETER Action
Backup (the default) makes a new backup. Check restores the newest backup, or -Backup, into a scratch database and
temporary folders, compares it, and removes the copy.

.PARAMETER Backup
For Check: the backup folder's name under backups/, for example ellieappointment_local-20261211T140808Z.

.EXAMPLE
pwsh scripts/backup-local.ps1
pwsh scripts/backup-local.ps1 -Action Check
#>
param(
    [ValidateSet('Backup', 'Check')]
    [string] $Action = 'Backup',
    [string] $Backup
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$repo = Split-Path -Parent $PSScriptRoot
$database = 'ellieappointment_local'
$appData = Join-Path $repo 'src/EllieAppointment.Web/App_Data'
$backups = Join-Path $repo 'backups'

$envFile = Join-Path $repo '.env'
if (-not (Test-Path $envFile)) { throw 'No .env file: run scripts/dev-setup.ps1 first.' }
$password = (Get-Content $envFile | Where-Object { $_ -match '^POSTGRES_PASSWORD=' }) -replace '^POSTGRES_PASSWORD=', ''

# Before the first upload the app has not made the folder yet; locally an empty one is the truth.
New-Item -ItemType Directory -Force (Join-Path $appData 'files'), (Join-Path $appData 'keys'), $backups | Out-Null

Push-Location $repo
try {
    docker compose up --detach --wait db | Out-Null
}
finally {
    Pop-Location
}

$command = switch ($Action) {
    'Backup' { @('sh', '/scripts/backup.sh') }
    'Check' {
        if (-not $Backup) {
            $Backup = Get-ChildItem $backups -Directory -Filter "$database-*" | Sort-Object Name | Select-Object -Last 1 -ExpandProperty Name
            if (-not $Backup) { throw "No backups in $backups yet: run this script without -Action first." }
        }
        @('sh', '/scripts/restore-check.sh', "/backups/$Backup")
    }
}

docker run --rm --network ellieappointment_default `
    --env PGHOST=db --env PGUSER=postgres --env "PGPASSWORD=$password" --env "PGDATABASE=$database" `
    --env STORAGE_DIR=/data/files --env KEYS_DIR=/data/keys --env BACKUP_DIR=/backups `
    --volume "$(Join-Path $repo 'scripts/backup'):/scripts:ro" `
    --volume "$(Join-Path $appData 'files'):/data/files:ro" `
    --volume "$(Join-Path $appData 'keys'):/data/keys:ro" `
    --volume "${backups}:/backups" `
    postgres:18-alpine @command
