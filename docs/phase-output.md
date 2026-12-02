# Phase output

What the app can do after each finished phase: the features you can use, how to try them, what was built under
the hood, how it is tested, and what is deliberately not there yet. The plan for each phase is in
[PLAN.md](PLAN.md); this file records what was actually delivered.

A new section is added at the end of every phase.

---

## Phase 0: Setup and skeleton

**Finished:** 2026-12-02, on `develop`. The code is done. The phase is not ticked in the plan until the first Azure
Pipelines run is green, because the Azure DevOps project does not exist yet.

### In short
An empty but properly structured app that builds, tests, and runs. There are no features for clients or customers
yet; this phase sets up the foundation that every later phase builds on.

### What you can do now
- **Set up a fresh clone with one command.** `pwsh scripts/dev-setup.ps1` installs the repo's .NET tools,
  creates a random local database password (kept in user-secrets, never in the repo), starts PostgreSQL 18 in
  Docker, and applies the database migrations. It is safe to run again.
- **Run the app** with `dotnet run --project src/EllieAppointment.Web` and open `http://localhost:5000`. It shows
  a plain "EllieAppointment" page.
- **Check health** at `http://localhost:5000/health`. It answers `Healthy` (200) when the database is reachable and
  `Unhealthy` (503) when it is not, without revealing any details. Uptime monitors will use this later.
- **Run all tests** with `dotnet test` (Docker must be running, because some tests start a real PostgreSQL).
- **Debug in VS Code** with the "EllieAppointment.Web" launch configuration, which starts the database first.

### What is in place
- **Solution layout.** One runnable app (`EllieAppointment.Web`) and five libraries, each with a clear job:
  - `Domain`: business objects and rules.
  - `Application`: use cases.
  - `Infrastructure`: database, email, and files.
  - `Migrations`: database schema changes.
  - `Api`: HTTP endpoints, hosted inside Web.

  Each project has a matching test project.
- **Database.** PostgreSQL 18 in Docker on port 5433 (5432 is often taken by a local install). EF Core with
  code-first migrations. Tables and columns use snake_case names (`client_id`), so hand-written SQL needs no quoting.
- **Logging.** Serilog: readable text on your machine, one JSON object per line when deployed, so log tools can
  search by field.
- **Build rules.** Nullable reference types, warnings treated as errors everywhere (not only in CI), code style
  checked on build, and central package versions in `Directory.Packages.props`.
- **Pipeline file** (`azure-pipelines.yml`), not yet run. It is set to run on every push to `develop` or
  `main`, and will:
  - scan the whole git history for leaked secrets (gitleaks);
  - fail on NuGet packages with known vulnerabilities;
  - build in Release mode, run all tests, and publish the test results.

### How it is checked
20 tests:
- **Architecture tests.**
  - Each project may depend only on the projects "inside" it. For example, `Domain` cannot use EF Core or
    ASP.NET, and `Api` cannot touch the database directly.
  - No `TODO`, `FIXME`, or `HACK` markers in the code.
- **Health endpoint tests.** Healthy with a database, unhealthy without one, and no error details leak out.
- **Migration tests.** All migrations apply to an empty database, and there is no model change that is missing a
  migration.
- **Home page test.** The page renders on the server.

### Not there yet
- No clients, branches, or any business data.
- The pipeline has never run; deployment stages come in Phase 10.

### Commits
`6132663` solution skeleton · `260e46e` local PostgreSQL and setup script · `44d4d56` database context and first
migration · `1cfd968` Serilog · `0866569` `/health` · `137a953` Azure Pipelines · `df69a01` setup script fix ·
`bd2b22e` status · `24eea73` VS Code launch configuration

---

## Phase 1: Client foundation

**Finished:** 2026-12-02, on `develop`.

### In short
The app now knows **which client (business) each request is for**, and one client's data cannot be seen or changed
by another, whether through a coding mistake or not. Two demo businesses exist on your machine, each on its own
address. There are still no screens to manage anything; those start in Phase 2.

### What you can do now
Start the app (`dotnet run --project src/EllieAppointment.Web`) and open:

| Address | What you see |
|---|---|
| `http://demo1.localhost:5000` | **Demo Beauty Salon**: the client's own page (one branch, Makati) |
| `http://demo2.localhost:5000` | **Demo Dental Clinic**: the client's own page (two branches, Quezon City and Cebu) |
| `http://admin.localhost:5000` | The admin address, with a placeholder ("Sign-in is coming soon") |
| `http://localhost:5000` | The product's own page (later the marketing page) |
| `http://anything-else.localhost:5000` | "Not found" (404) |

- No hosts-file edits are needed: browsers send every `*.localhost` address to your own machine.
- `/health` works on every address, including a bare IP address, because load balancers call it that way.
- Uppercase letters and a trailing dot in the address are fine: `DEMO1.localhost` finds the same client.

**Adding a client by hand (for trying things out, local only).** There is no screen for this until Phase 2. Open
the database with `docker compose exec db psql -U postgres -d ellieappointment_local` and run:

```sql
WITH c AS (
  INSERT INTO clients (id, name, slug, time_zone, currency, status, created_utc)
  VALUES (gen_random_uuid(), 'Bella Salon', 'bella', 'Asia/Manila', 'PHP', 'Active', now())
  RETURNING id
), d AS (
  INSERT INTO client_domains (id, client_id, hostname, is_primary, is_verified, created_utc)
  SELECT gen_random_uuid(), id, 'bella.localhost', true, true, now() FROM c
)
INSERT INTO branches (id, client_id, name, slug, is_active, created_utc)
SELECT gen_random_uuid(), id, 'Main', 'main', true, now() FROM c;
```

Then open `http://bella.localhost:5000`. This skips the app's checks, so use lowercase letters, digits, and
hyphens only. The hostname must be verified (`true`), or the site shows "Not found".

### What exists in the app

**Clients, addresses, and branches.**
- **Client** (a paying business):
  - name, and a short unique **slug** (like `bella`) that becomes its default subdomain;
  - **time zone** (default `Asia/Manila`; only real IANA zones are accepted) and **currency** (default `PHP`);
  - **status** (Active, Suspended, Cancelled); stored now, enforced from Phase 2;
  - creation time, in UTC.
- **Client domain:** a web address that shows a client's site. A client can have several, for example
  `bella.yourapp.com` and their own `bellasalon.com`:
  - one address can never belong to two clients;
  - each client has at most one **primary** address;
  - only **verified** addresses are served. The default subdomain is verified when created; the super-admin will
    verify custom domains after checking their DNS (Phase 10).
- **Branch:** a location of a client, with name, slug (unique within the client), address, phone, email, and an
  active flag. Every client has at least one.

**Finding the client for each request.**

| The request's address is... | Result |
|---|---|
| a verified address of a client | that client's pages |
| the admin address (`admin.localhost`, later `admin.yourapp.com`) | the client comes from the signed-in user (sign-in arrives in Phase 2) |
| the product domain (`localhost`, later `yourapp.com`) | the product page |
| anything else | 404 |

The product's own addresses always win, so no client can register `admin.yourapp.com` and take it over.
Interactive screens (Phase 2 onwards) get their client the same way when they open.

**Keeping clients apart: two independent locks.**
1. **In the app.** Every query automatically shows only the current client's rows. Every new row is stamped
   with the current client. Saving fails if there is no current client, if the row is for a different client, or if
   code tries to move an existing row to another client.
2. **In the database (row-level security).** PostgreSQL itself checks every row, even if the app's lock is skipped
   by mistake or a query is written by hand. With no client set, the database shows nothing.

**Three database logins per environment.**

| Login | Used by | Can do |
|---|---|---|
| owner (`postgres` locally) | migrations only | change the schema |
| `ellieappointment_local_app` | the running app, for one client's work | read and write only the current client's rows; read-only for client records and addresses |
| `ellieappointment_local_system` | a few named places that need all clients (finding the client for an address, the demo seed, later sign-in, super-admin, and background jobs) | read and write every client's rows |

- Databases are named per environment, `ellieappointment_local`, `ellieappointment_dev`, and
  `ellieappointment_prod`, each with its own logins, so dev can never open prod's data.
- The app **refuses to start** if its logins could get around the database lock: a superuser, a table owner, a
  login allowed to bypass row-level security, or one that can create tables or roles.
- `dev-setup.ps1` now creates all three logins and moved your existing setup over from the single `postgres`
  login automatically.

**Demo data.** `demo1` and `demo2` are created at app start in Development only (`DemoData:Seed` in
`appsettings.Development.json`). They are never part of a migration, so demo data cannot reach production.

### How it is checked
139 tests in total (up from 20).
- **Domain rules (53 tests).** Valid and invalid addresses, including international names; slug rules; client time
  zone, currency, and name checks; a row cannot move to another client.
- **Address resolution (25 tests).**
  - Client, admin, product, and unknown addresses each give the right result.
  - On a client's address, the address decides the client, even if someone from another business is signed in.
  - On the admin address, only a properly signed-in user's client counts.
- **App-level isolation (10 tests).** Each client sees only its own data. Saving without a client, or for another
  client, fails. Two requests at the same time each keep their own client.
- **Database-level isolation (16 tests, connecting as the real app login).**
  - Hand-written SQL and skipped filters still see only the current client.
  - Inserting or moving a row to another client is refused by the database.
  - Changing or deleting another client's rows affects nothing.
  - A reused pooled connection never keeps the previous client.
  - The app login cannot change clients, addresses, migration history, or the schema.
- **Proof that these tests catch problems.**
  - With the database lock switched off, 14 of them failed.
  - With the step that tells the database the current client removed, 8 failed, and the app showed nothing
    rather than everything.
- **Schema guard.** A test fails if any table lacks the database lock, so every future table must add it.
- **System access guard.** An architecture test lists every class allowed to use the all-clients login; adding one
  is a deliberate, reviewed change.
- **Whole-app tests over HTTP (7 tests).** Two clients each see only their own name. Unknown and unverified
  addresses get 404. The admin page and `/health` work as expected.
- **Manual check.** All five addresses in the table above were opened against the running app.

### Not there yet
- **No screens to manage anything.** Adding clients, sign-in, admin, and billing are Phase 2.
- **Suspended and cancelled clients are still served.** Status is stored but not enforced until Phase 2.
- **The admin address has no sign-in yet.** Choosing the client from the signed-in user is built and tested with
  test users only.
- **Interactive screens** get their client when they open. This is tested on its own, but there are no
  interactive screens yet to see it end to end.
- **No caching of address lookups.** Every request to a client's site (including images and styles) asks the
  database which client the address belongs to. This is fine at this size; caching is planned for Phase 9.
- **Client pages show only the business name.** Services, staff, the home page, and appointments come in
  Phases 3 to 5.

### Notes for later phases
- Every new table's migration must call `migrationBuilder.EnableClientIsolation("table")`; a test fails otherwise.
- Every client-owned entity derives from `ClientOwnedEntity`.
- One client's data goes through `IDbContextFactory<AppDbContext>`; all-clients work goes through
  `ISystemDbContextFactory`, and its users are listed in `SystemDataAccessTests`.
- Phase 2 must place `UseClientResolution()` after authentication and issue the `ellie:client_id` claim at sign-in.
- On the server (Phase 10), the login that runs migrations needs permission to create roles (`CREATEROLE`).

### Commits
`12bcb2e` client, domain, and branch model with address resolution · `3e79047` app-level filters and system access ·
`5ee6551` PostgreSQL row-level security · `225d9c6` client from the request address and signed-in user · `4b4acd8`
demo clients · `a024fbd` decisions and status
