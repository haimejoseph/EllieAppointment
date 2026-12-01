# EllieAppointment

Multi-tenant appointment scheduling for small businesses: one app and one PostgreSQL database serve many clients.
Rules and decisions are in [CLAUDE.md](CLAUDE.md); the build plan is in [docs/PLAN.md](docs/PLAN.md).

## Run locally

Prerequisites: .NET 11 SDK, Docker Desktop (running), PowerShell 7.

```
pwsh scripts/dev-setup.ps1
dotnet run --project src/EllieAppointment.Web
```

Then open http://localhost:5000. http://localhost:5000/health answers `Healthy` when the database is reachable.

`dev-setup.ps1` is safe to run again. It restores the repo's .NET tools (`dotnet-ef`), keeps a random local
database password in the Web project's user-secrets and in `.env` (git-ignored), starts PostgreSQL 18 in
Docker on `localhost:5433`, and applies migrations.

## Everyday commands

```
dotnet build
dotnet test                      # integration tests need Docker running
docker compose up -d db          # start the local database
docker compose down              # stop it (add -v to delete its data)

dotnet ef migrations add <Name> --project src/EllieAppointment.Migrations --startup-project src/EllieAppointment.Web
dotnet ef database update --project src/EllieAppointment.Migrations --startup-project src/EllieAppointment.Web
```

Database tables and columns use snake_case names (`client_id`); C# keeps PascalCase (`ClientId`).
