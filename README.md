# EllieAppointment

Multi-tenant appointment scheduling for small businesses: one app and one PostgreSQL database serve many clients.
Rules and decisions are in [CLAUDE.md](CLAUDE.md); the build plan is in [docs/PLAN.md](docs/PLAN.md); what each
finished phase delivered is in [docs/phase-output.md](docs/phase-output.md).

## Run locally

Prerequisites: .NET 11 SDK, Docker Desktop (running), PowerShell 7.

```
pwsh scripts/dev-setup.ps1
dotnet run --project src/EllieAppointment.Web
```

Then open http://localhost:5000. http://localhost:5000/health answers `Healthy` when the database is reachable.

`dev-setup.ps1` is safe to run again. It restores the repo's .NET tools (`dotnet-ef`), starts PostgreSQL 18 in
Docker on `localhost:5433`, applies migrations to the `ellieappointment_local` database, and enables its logins.
Random local passwords are kept in the Web project's user-secrets (and the `postgres` one in `.env`, git-ignored).

## Database logins

Every environment's database (`ellieappointment_local`, `ellieappointment_dev`, `ellieappointment_prod`) has three logins:

| Connection string | Login | Used by |
|---|---|---|
| `Migrations` | the table owner (`postgres` locally) | `dotnet ef` and migration runs only |
| `App` | `{database}_app` | the running app; PostgreSQL row-level security limits it to the current client |
| `System` | `{database}_system` | the few places that work across clients (`ISystemDbContextFactory`) |

The migrations create the `_app` and `_system` roles without a login; setup (locally `dev-setup.ps1`) gives them
passwords. The app refuses to start if `App` or `System` uses a role that could get around row-level security.
Every new table needs `migrationBuilder.EnableClientIsolation("table")` in its migration; a test checks this.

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
