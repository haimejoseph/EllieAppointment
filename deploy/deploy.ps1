#Requires -Version 7.2
<#
.SYNOPSIS
Puts one version on the household test server: backs up the database, updates it, replaces the app, checks health.

.DESCRIPTION
Run by the pipeline on the test server. Needs APP_IMAGE, MIGRATOR_IMAGE, DB_OWNER_PASSWORD, DB_APP_PASSWORD, and
DB_SYSTEM_PASSWORD in the environment. The passwords must be letters and digits only. A failure before the last step
leaves the previous app running.
#>

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

foreach ($name in 'DB_OWNER_PASSWORD', 'DB_APP_PASSWORD', 'DB_SYSTEM_PASSWORD') {
    if ([Environment]::GetEnvironmentVariable($name) -notmatch '^[A-Za-z0-9]{16,}$') {
        throw "$name must be set to at least 16 letters and digits."
    }
}

$compose = @('compose', '--file', (Join-Path $PSScriptRoot 'docker-compose.test.yml'))

docker @compose up --detach --wait db

$exists = docker @compose exec -T db psql -U postgres -tAc "SELECT 1 FROM pg_database WHERE datname = 'ellieappointment_dev'"
if ($exists -eq '1') {
    $backups = Join-Path $HOME 'ellie-test-backups'
    New-Item -ItemType Directory -Force $backups | Out-Null
    $file = "$(Get-Date -Format 'yyyyMMdd-HHmmss').dump"

    # Written inside the container and copied out: PowerShell pipes can corrupt binary output.
    docker @compose exec -T db pg_dump -U postgres -Fc -f /tmp/before-deploy.dump ellieappointment_dev
    docker @compose cp db:/tmp/before-deploy.dump (Join-Path $backups $file)
    Get-ChildItem $backups -Filter *.dump | Sort-Object Name -Descending | Select-Object -Skip 10 | Remove-Item
}

docker @compose run --rm migrate
docker @compose run --rm roles
docker @compose up --detach app inbox

foreach ($attempt in 1..30) {
    try {
        Invoke-WebRequest 'http://127.0.0.1:5000/health' -TimeoutSec 5 | Out-Null
        Write-Host 'The app is healthy.'
        return
    }
    catch {
        Start-Sleep -Seconds 2
    }
}

docker @compose logs --tail 50 app
throw 'The app did not answer its health check.'
