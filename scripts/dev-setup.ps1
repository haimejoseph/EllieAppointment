#Requires -Version 7.2
<#
.SYNOPSIS
Prepares this clone for local development: tools, local database, migrations, database logins. Safe to run again.

.DESCRIPTION
The local database is ellieappointment_local. Like every environment it has three logins:
  postgres                        owns the tables; only migrations use it (ConnectionStrings:Migrations)
  ellieappointment_local_app      the app; row-level security limits it to one client (ConnectionStrings:App)
  ellieappointment_local_system   system access across clients (ConnectionStrings:System)
The migrations create the two app roles without a login; this script gives them one.

Passwords live in the Web project's user-secrets, so every clone on this machine shares them with the Docker
volume. The first run creates random ones. The postgres password is copied into .env (git-ignored) for
docker compose. Nothing password-like goes into the repository (CLAUDE.md hard rule 6).
#>

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$webProject = 'src/EllieAppointment.Web'
$database = 'ellieappointment_local'
$appRole = "${database}_app"
$systemRole = "${database}_system"

$migrationsKey = 'ConnectionStrings:Migrations'
$appKey = 'ConnectionStrings:App'
$systemKey = 'ConnectionStrings:System'

function Get-UserSecrets {
    $output = (dotnet user-secrets list --project $webProject --json) -join "`n"
    $json = [regex]::Match($output, '(?s)//BEGIN\s*(.*?)\s*//END').Groups[1].Value
    if (-not $json) { return @{} }
    return $json | ConvertFrom-Json -AsHashtable
}

function Get-ConnectionPart([string] $connectionString, [string] $name) {
    if (-not $connectionString) { return $null }
    return [regex]::Match($connectionString, "(?i)(?:^|;)\s*$name\s*=\s*([^;]+)").Groups[1].Value
}

function New-Password {
    return [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)).ToLowerInvariant()
}

# Keeps the password of an existing secret for the same user, so running the script again changes nothing.
function Get-PasswordFor([string] $connectionString, [string] $user) {
    if ((Get-ConnectionPart $connectionString 'Username') -eq $user) {
        $password = Get-ConnectionPart $connectionString 'Password'
        if ($password) { return $password }
    }
    return New-Password
}

function New-ConnectionString([string] $user, [string] $password) {
    return "Host=localhost;Port=5433;Database=$database;Username=$user;Password=$password"
}

Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    dotnet tool restore
    dotnet restore

    $secrets = Get-UserSecrets

    # Before Phase 1 the app connected as postgres through ConnectionStrings:App; that password still opens the volume.
    $ownerSource = $secrets[$migrationsKey] ?? $secrets[$appKey]
    $ownerPassword = Get-PasswordFor $ownerSource 'postgres'
    $appPassword = Get-PasswordFor $secrets[$appKey] $appRole
    $systemPassword = Get-PasswordFor $secrets[$systemKey] $systemRole

    dotnet user-secrets set $migrationsKey (New-ConnectionString 'postgres' $ownerPassword) --project $webProject | Out-Null
    dotnet user-secrets set $appKey (New-ConnectionString $appRole $appPassword) --project $webProject | Out-Null
    dotnet user-secrets set $systemKey (New-ConnectionString $systemRole $systemPassword) --project $webProject | Out-Null
    Write-Host 'Database connection strings are in user-secrets.'

    [IO.File]::WriteAllText((Join-Path (Get-Location) '.env'), "POSTGRES_PASSWORD=$ownerPassword`n")

    docker compose up --detach --wait db

    # dotnet ef connects with ConnectionStrings:Migrations and creates the database if it is missing.
    dotnet ef database update --project src/EllieAppointment.Migrations --startup-project $webProject

    # Passwords are hex, so they need no escaping inside the SQL string.
    $sql = "ALTER ROLE `"$appRole`" LOGIN PASSWORD '$appPassword'; ALTER ROLE `"$systemRole`" LOGIN PASSWORD '$systemPassword';"
    docker compose exec -T db psql --quiet -U postgres -d $database -v ON_ERROR_STOP=1 -c $sql | Out-Null
    Write-Host "Logins enabled for $appRole and $systemRole."

    Write-Host "`nReady. Start the app with: dotnet run --project $webProject"
}
finally {
    Pop-Location
}
