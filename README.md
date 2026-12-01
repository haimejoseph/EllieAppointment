# EllieAppointment

Multi-tenant appointment scheduling for small businesses: one app and one PostgreSQL database serve many clients.
Rules and decisions are in [CLAUDE.md](CLAUDE.md); the build plan is in [docs/PLAN.md](docs/PLAN.md).

## Run locally

Prerequisites: .NET 11 SDK, Docker Desktop (running), PowerShell 7.

```
pwsh scripts/dev-setup.ps1
dotnet run --project src/EllieAppointment.Web
```

Then open http://localhost:5000.

`dev-setup.ps1` is safe to run again. It keeps a random local database password in the Web project's
user-secrets and in `.env` (git-ignored), and starts PostgreSQL 18 in Docker on `localhost:5433`.

## Everyday commands

```
dotnet build
dotnet test                      # integration tests need Docker running
docker compose up -d db          # start the local database
docker compose down              # stop it (add -v to delete its data)
```
