#Requires -Version 7.2
<#
.SYNOPSIS
Prepares this clone for local development: tools, local database, migrations. Safe to run again.

.DESCRIPTION
The local database password lives in the Web project's user-secrets, so every clone on this machine
shares it with the Docker volume. The first run creates a random one. It is copied into .env
(git-ignored) for docker compose. Nothing password-like goes into the repository (CLAUDE.md hard rule 6).
#>

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$connectionStringKey = 'ConnectionStrings:App'
$webProject = 'src/EllieAppointment.Web'

function Get-UserSecret([string] $key) {
    $output = (dotnet user-secrets list --project $webProject --json) -join "`n"
    $json = [regex]::Match($output, '(?s)//BEGIN\s*(.*?)\s*//END').Groups[1].Value
    if (-not $json) { return $null }
    return ($json | ConvertFrom-Json -AsHashtable)[$key]
}

Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    dotnet tool restore
    dotnet restore

    $connectionString = Get-UserSecret $connectionStringKey
    if ($connectionString) {
        $password = [regex]::Match($connectionString, '(?i)(?:^|;)\s*Password\s*=\s*([^;]+)').Groups[1].Value
        if (-not $password) {
            throw "User-secret '$connectionStringKey' has no Password. Fix it with 'dotnet user-secrets set' or remove it and run this script again."
        }
        Write-Host 'Using the local database password from user-secrets.'
    }
    else {
        $password = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)).ToLowerInvariant()
        $connectionString = "Host=localhost;Port=5433;Database=ellieappointment;Username=postgres;Password=$password"
        dotnet user-secrets set $connectionStringKey $connectionString --project $webProject | Out-Null
        Write-Host 'Created a local database password and stored the connection string in user-secrets.'
    }

    [IO.File]::WriteAllText((Join-Path (Get-Location) '.env'), "POSTGRES_PASSWORD=$password`n")

    docker compose up --detach --wait db

    dotnet ef database update --project src/EllieAppointment.Migrations --startup-project $webProject

    Write-Host "`nReady. Start the app with: dotnet run --project $webProject"
}
finally {
    Pop-Location
}
