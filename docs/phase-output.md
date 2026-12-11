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

---

## Phase 2: Authentication, admin shell, and client billing

**Finished:** 2026-12-02, on `develop`.

### In short
People can now **sign in**. You (the super-admin) can add businesses, invite their owners, record what they pay,
see who is paid or overdue, and suspend or reactivate them. Owners can manage their branches and invite branch
managers, who see only their own branches. Every admin action is written to an audit log. There are still no
services, staff, or appointments; those start in Phase 3.

### What you can do now
**1. Create your super-admin account (once).** There is no sign-up page for super-admins on purpose.

```
dotnet run --project src/EllieAppointment.Web -- create-super-admin you@example.com "Your Name"
```

It prints a link that works for 3 hours. Start the app, open the link, set a password (12 characters or more),
then sign in at `http://admin.localhost:5000/super/login`. The first time, you scan a QR code with an authenticator
app (Google Authenticator, Microsoft Authenticator, or similar) and save 10 recovery codes.

**2. Find the emails.** Locally nothing is really sent: every email is saved as a page in
`src/EllieAppointment.Web/App_Data/emails/`. Open the newest file in a browser to click its link.

**3. Try the super-admin area** (`/super`):

| Page | What it does |
|---|---|
| Clients | Search and filter clients; **Add client** (name, subdomain, time zone, currency, branch limit, first branch, and optionally the owner to invite) |
| A client's page | Edit settings and grace days; suspend, reactivate, or mark cancelled; the subscription state; record, correct, or void payments with a receipt; add the client's own domain, verify it, make it the main address; see and help its admin accounts (resend an invite, reset a lost authenticator); recent activity |
| Payments | Every client as paid, due soon, in grace days, overdue, suspended, or cancelled; **Export all payments (CSV)** |
| Audit log | The latest 300 admin actions |

**4. Try the owner area** (`/admin`). Add a client with an owner, open the invite email, set the password, and sign
in at `http://admin.localhost:5000/admin/login`. The owner sees **Branches** (add, edit, deactivate, reactivate,
within the branch limit) and **Branch managers** (invite for chosen branches, change their branches, remove). A
branch manager signs in the same way and sees only their branches.

**5. See a suspended site.** Suspend `demo1` on its client page, then open `http://demo1.localhost:5000`: it says
"This site is temporarily unavailable". Reactivate it and the site is back.

### What exists in the app
**Sign-in and accounts.**
- Owners and branch managers sign in at `/admin/login`, the super-admin at `/super/login`, both on the admin address
  only (`admin.localhost`, later `admin.yourapp.com`). Each page signs in only its own kind of account.
- **An authenticator is required.** After the password, the authenticator code (or a one-time recovery code). An
  account without an authenticator can only set one up; until then it has no access to any business's data.
- **Lockout:** 5 wrong passwords or codes lock the account for 15 minutes. Sign-in forms also allow 20 tries a minute
  per address.
- **Passwords:** at least 12 characters, no other rules. "Forgot your password?" emails a link valid for 3 hours and
  gives the same answer whether or not the account exists. Invites are links valid for 7 days. Each link works once.
- **An email belongs to one business**, checked by the app and by the database.
- **Sessions end on their own** within a minute when: the business is suspended or cancelled, the password changes, a
  super-admin resets the authenticator, or the person is removed. This applies to open admin screens too.

**The admin screens** use MudBlazor and stay connected to the server (Interactive Server); the sign-in pages are
plain server-rendered forms. The public site is unchanged.

**Clients and billing.**
- A new client gets a **14-day trial**. The day the trial ends is its **billing day**: every paid month ends on that
  day of a later month (or that month's last day, for the 29th to 31st).
- A **payment** records the amount, currency, months covered, method (bank transfer, GCash, Maya, cash, other),
  reference, date paid, notes, and an optional receipt. **Paid until** is always worked out from all payments that
  are not voided, so a late or early payment never moves the billing day, and voiding or correcting one fixes
  everything after it. Payments are never deleted, only voided with a reason.
- **States:** paid, due soon (7 days before), in grace days (default 7, set per client), overdue. An hourly check
  flags each newly overdue client once and emails the super-admins. **It never suspends anyone**; you decide.
- **Suspended or cancelled:** owners and managers cannot sign in, and every page of the client's site (including
  later private links) shows "temporarily unavailable". Nothing is deleted.

**Receipts and other private files** are stored on the server's disk under `App_Data/files/{client ID}/receipts/`
with random names, never in the public web folder. Only PDF, JPG, and PNG up to 5 MB are accepted, recognized by
their content, not their name. Only the super-admin can download them.

**Branches and managers.**
- The branch limit counts active branches. A business always keeps at least one active branch.
- A branch manager is linked to one or more branches. The rule "a manager sees only their branches" lives in one
  place (`BranchAccess`) that every later branch feature must use.

**Audit log.** Each entry says when, who (their name at the time, or "System" for the hourly check), which client,
and what happened in one sentence. The database lets nobody change or delete an entry.

**Database keys.** Four new kinds of data, each locked like Phase 1's tables:

| Data | Who can read it |
|---|---|
| user accounts | the business's own login sees its own users (read-only); sign-in uses the all-clients login |
| authenticator secrets, recovery codes | the all-clients login only |
| payments, audit log | the all-clients login only (the audit log: add and read, never change) |
| branch manager links | the business's own login, its own rows only |

### How it is checked
481 tests in total (up from 139).
- **Sign-in over HTTP (real pages, real cookies, real authenticator codes):** password plus code, wrong code, recovery
  code works once, lockout, one message for wrong password and unknown email, each area's own accounts, return
  addresses that point elsewhere are ignored, sign-out, forms without their anti-forgery token are refused.
- **Access:** signed-out visitors go to the right sign-in page; owners cannot open the super-admin area and the
  super-admin cannot open a business's area; each owner sees only their business; admin pages do not exist on a
  client's address; managers cannot open owner pages and see only their branches.
- **Sessions ending:** suspending a client and removing a manager both sign them out on the next request.
- **Billing:** trial and billing day (including the time zone at midnight), every state boundary, on time, early,
  late, several months, months with fewer days, void, correction, the overdue flag set once and cleared when paid.
- **Receipts:** PDF/JPG/PNG by content, a renamed program refused, over 5 MB refused, a failed save leaves no file,
  a replaced receipt leaves one file, downloads are attachments with safe names, only the super-admin gets them.
- **CSV:** quoting, and text that looks like a spreadsheet formula is made harmless.
- **Database locks:** each new table refuses the business's own login where it should, the audit log refuses even the
  all-clients login to change or delete, and managers' branch links are invisible across businesses.
- **A real bug found by a test:** making a custom domain the main address failed about half the time, because the
  database checks "one main address per client" row by row. The fix clears the old one first, in one transaction.
- **Manual check:** the `create-super-admin` command, the printed link, and sign-in up to the authenticator setup
  were run against the real app and database, and the app was started to check that it boots without errors.

### Not there yet
- **The interactive buttons have no automated tests.** Clicking "Record payment", "Suspend", "Add branch", and the
  like calls handlers that are tested, but the screens themselves were not clicked through. Please click through
  each page once (see "What you can do now").
- **Deactivating a branch does not check future appointments yet**; there are no appointments until Phase 5.
- **The super-admin cannot invite branch managers** for a business. Super-admin help is resending invites and
  resetting authenticators on the client's page.
- **No real emails** until Resend is set up (see below).
- **Server-only items for Phase 10:** keeping sign-in keys across restarts and servers (today a restart on a server
  would sign everyone out), and reading the visitor's real address behind a proxy (the sign-in rate limit needs it).

### Your to-do (before going live, not needed for local work)
1. **Create a Resend account** (still unticked in the plan). Locally you do not need it.
2. When there is a server (Phase 10), set these environment variables there: `Email__Provider=Resend`,
   `Email__Resend__ApiKey`, `Email__From` (for example `EllieAppointment <no-reply@yourapp.com>`, from a domain
   verified in Resend), and `Hosting__AdminUrl` (for example `https://admin.yourapp.com`). Then run
   `create-super-admin` on the server once.

### Notes for later phases
- Every admin action calls `IAuditLog.RecordAsync` after it succeeds.
- Every branch feature (staff, hours, appointments, reports) asks `BranchAccess` which branches the person may use;
  owner-only features call `BranchAccess.RequireOwnerAsync`. Row-level security separates businesses, not branches.
- Normal failures return `Result`; handlers are registered in `ApplicationServiceCollectionExtensions` in Web.
- New private files go through `IFileStorage`, under the client's folder.
- Phases 5 and 6 add the "future appointments" check to deactivating a branch (in `ClientBranches`).

### Commits
`eeadf8c` decisions recorded · `36fe0ab` email · `e40e898` user accounts with row-level security · `a4eb2ba` sign-in
with required authenticator · `1476af8` super-admin client management · `78a962b` subscriptions and unavailable
sites · `40628e2` payments, receipts, and CSV · `b146685` audit log · `43935d1` branches and branch managers

## Phase 3: Services and staff

**Finished:** 2026-12-07, on `develop`.

### In short
A business can now set up **what customers can book and who does the work**. The owner adds services (duration,
price, buffers) and switches each one on at the branches that offer it. The owner and branch managers add the staff of
their branches, tick the services each person performs, and upload a photo. The services list shows, branch by
branch, whether a service could actually be booked there. Customers do not see any of this yet; the public booking
pages come in Phases 4 and 5. Separately, every Blazor component now keeps its C# in a `.razor.cs` file next to it.

### What you can do now
**1. Restart the app.** The demo businesses get services and staff on start-up, even in a database from Phase 2:
- **demo1 (salon, Makati):** Haircut, Hair color, Manicure, Foot spa; Ana Santos, Bea Cruz, Carlo Reyes.
- **demo2 (dental, Quezon City and Cebu):** Consultation, Teeth cleaning, Tooth extraction, and Braces consultation
  (Quezon City only, no price shown); Dr. Maria Lopez and Dr. Jose Garcia in Quezon City, Dr. Ana Villanueva in Cebu.

**2. As an owner** (`/admin`), the menu now has **Staff** and **Services**:

| Page | What it does |
|---|---|
| Services | Add, edit, deactivate, and reactivate services. Each row shows its branches as chips: green "2 staff" when customers could book it there, orange "no staff" when nobody at that branch performs it |
| Staff | Add, edit, deactivate, and reactivate staff: branch, name, short bio, the services they perform, and a photo. Filter by branch when there are several |

**3. As a branch manager**, the menu has **Staff** only. A manager sees and changes only their own branches' staff, and
cannot open Services.

**4. As the super-admin**, a client's page has a new **Staff limit** setting (empty means no limit), with the number
of active staff shown under it.

### What exists in the app
**Services.** Name, optional description, duration (1 to 720 minutes), optional price (shown to customers; empty
hides it), and a buffer before and after (0 to 240 minutes: time kept free for preparation or cleaning, which
customers do not see). Price and duration are the same at every branch. Only the owner manages services.

**Switched on per branch.** A service is offered at the branches ticked for it. A new service starts ticked at every
active branch.

**Staff.** Each person belongs to exactly one branch, has a name, an optional bio (up to 1,000 characters), an optional
photo, and the services they perform. Someone working at two branches is entered twice. Staff are not user accounts.
A staff member can be moved to another branch by the owner, or by a manager who manages both branches.

**When can a service be booked at a branch?** Only when all four are true: the service is active, the branch is
active, the service is switched on there, and at least one active staff member of that branch performs it. The
Services page shows the result; Phase 4's slot engine will use the same rule.

**Staff limit.** Optional, per client, set by the super-admin. It counts **active** staff: adding or reactivating
staff beyond it is refused with "Your plan allows N active staff. Contact us to add more." The super-admin cannot set
it below the number already active.

**Photos.** JPG, PNG, or WebP up to 8 MB, recognized by their content. The app turns phone photos upright, cuts the
middle square, resizes it to 512 × 512, and saves it as a new JPEG, so nothing of the original file (such as the
location the phone recorded) is kept. Pictures with more than 40 million pixels are refused before they are opened. Photos are
stored under `App_Data/files/{client ID}/staff/` with random names. They are served at `/media/staff/{id}` only to
the same business: its admin users, and (for Phase 5) its own public site. The old file is deleted when a photo is
replaced or removed.

**One package added:** SkiaSharp (MIT) for the photos, with its Linux files for the Docker image.

**Database.** Four new tables, each locked to its business by row-level security like the earlier ones: `services`,
`branch_services`, `staff`, and `staff_services`, plus `clients.staff_limit`. The links also carry the business ID in
their foreign keys. Think of a staff member's badge that names both the person and the company: the database checks
both, so a link between one business's staff and another business's service or branch is refused even by the
all-clients login.

**Code-behind.** Every `.razor` file now holds only markup and page settings; the C# sits in a `.razor.cs` file next
to it. A test fails if `@code`, `@functions`, or `@inject` appears in a `.razor` file.

### How it is checked
556 tests in total (up from 481 at the end of Phase 2).
- **Rules (domain):** every field limit, the staff limit for new and reactivated staff, bookability in each of its four
  conditions, moving staff, and links added and removed in the same change.
- **Who may do what:** only the owner manages services; managers add, change, move, and photograph staff only at their
  own branches, and see only those staff; nothing works without a signed-in admin.
- **Business isolation (real PostgreSQL):** each new table hides other businesses' rows through the filters, through
  raw SQL, and without a business; inserting for another business is refused; a link to another business's branch,
  service, or staff is refused even by the all-clients login.
- **Photos:** real images in, a square JPEG of the right size out; the middle is kept; a sideways phone photo is turned
  upright; a transparent background becomes white; non-images and too-large pictures are refused; a refused photo
  leaves no file; replacing or removing one deletes the old file.
- **Pages over HTTP:** the owner's Services and Staff pages; a manager's Staff page shows only their branch and
  Services is refused; another business's services and staff never appear; a photo is served to its own business and
  is "not found" for another business, its site, or a signed-out visitor; the super-admin sees the staff limit.
- **Demo data:** counts after seeding, and a Phase 2 database gets the demo services and staff.
- **Manual check:** the migration was applied to the local database and the app started; the demo sites answer and
  demo1 and demo2 have their services and staff.

### Not there yet
- **The dialogs have no automated click-through tests.** Saving, deactivating, and uploading call tested handlers, but
  please click through them once (see `docs/test-cases.md`, Phase 3).
- **3.6 waits for appointments.** Deactivating or moving a staff member does not check future appointments yet,
  because there are none until Phase 5.
- **Customers see nothing yet.** Services, staff, and photos appear on the public site in Phase 5.

### Notes for later phases
- Read and change services and staff through `ICatalogStore` and the `ServiceCatalog` aggregate, not by hand.
- Phase 4's slot engine should take bookability from `ServiceCatalog.IsBookable` / `QualifiedStaff`.
- Phase 5 adds the future-appointments check to `ServiceCatalog.DeactivateStaff` and `MoveStaff` (3.6), next to the
  branch check in `ClientBranches`.
- Staff photo URLs come from `StaffPhotos.Url(id, version)`; the version changes with each photo so browsers do not
  show an old one.

### Commits
`1af578f` code-behind files for every component · `47be005` WebP detection and receipt types · `79b0a75` services,
staff, and the catalog in the domain · `5f073ff` tables with client isolation · `685bc64` services and staff pages,
with photos · `0e66292` super-admin staff limit · `9ceb77d` demo services and staff

---

## Phase 4: Availability and the slot engine

**Finished:** 2026-12-07, on `develop`.

### In short
The app now knows **when each business can take appointments**. Owners and branch managers set each branch's weekly
opening hours, closed days, special hours for a date, and blocked time, plus the branch's appointment rules (notice,
cancellation cutoff, days ahead, slot interval). Each staff member can have their own hours and time off. From all of
that, the new slot engine works out the start times a customer could choose for a service, with one staff member or
"Any available". Customers do not see these times yet: the public appointment pages come in Phase 5. For now, the Hours
page has a **Check free times** box that shows exactly what a customer would be offered.

### What you can do now
**1. Apply the new migration, then restart the app** (see "Your to-do" below). The demo businesses get opening hours on
start-up, even in a database from Phase 3:
- **demo1 (salon, Makati):** Monday to Saturday 09:00-18:00. Carlo Reyes works his own hours, Tuesday to Saturday
  12:00-18:00.
- **demo2 (dental):** Quezon City Monday to Friday 09:00-12:00 and 13:00-17:00 (a lunch break), Saturday 09:00-12:00;
  Cebu Monday to Saturday 08:00-12:00 and 13:00-17:00. Dr. Jose Garcia works Monday, Wednesday, and Friday only.

**2. As an owner or branch manager**, the menu has a new **Hours** page. Pick a branch at the top (owners see every
branch, managers only theirs). The page has six parts:

| Part | What it does |
|---|---|
| Opening hours | The usual week. Several ranges a day for a split shift (09:00-12:00 and 13:00-18:00), "Copy Monday to Tuesday-Friday", and 24:00 for midnight. A branch without hours shows a warning: nobody can book there |
| Appointment rules | Minimum notice (minutes), cancellation cutoff (hours), days ahead, and the slot interval (start times every 5 to 120 minutes) |
| Closed days | One day or a range of days, with an optional reason. The owner can close several or all branches at once (Select all) |
| Special hours | Different hours on one date, such as a short day before a holiday |
| Blocked time | Part of a day (or whole days) when the whole branch takes no appointments, such as a staff meeting |
| Check free times | Choose a service, a staff member or "Any available", and a date: the start times a customer would see. Point at a time to see who is free |

**3. On the Staff page**, each person has an **Hours** button: "Works whenever the branch is open" (the default) or
their own weekly hours, plus their time off (whole days or part of a day).

### What exists in the app
**How a free time is found.** Think of laying transparent sheets on top of each other. The first sheet is the branch's
opening hours; closed days and blocked time are painted over it. Each staff member's own hours cut it down further, and
their time off is painted over that (in Phase 5, so are their appointments). Whatever stays clear is that person's free
time. A start time is offered when the whole appointment, **including the service's buffers**, fits in one clear
stretch, so a 10-minute cleanup buffer never runs past closing time or into the lunch break.

**Rules the engine follows** (decided in this phase; all can be changed later if clients ask):
- **Start times step from midnight** by the slot interval: with 30 minutes, 09:00, 09:30, 10:00, and so on. A branch
  that opens at 09:15 with a 30-minute interval first offers 09:30.
- **Minimum notice** counts from now: with 2 hours, at 10:05 the first time offered today is 12:30. **Days ahead**
  counts from today: with 60, the last bookable date is 60 days after today.
- **Staff without their own hours work whenever the branch is open.** Own hours never go beyond the branch's: someone
  set to 08:00-20:00 at a branch open 09:00-18:00 is offered 09:00-18:00.
- **A closed day wins over special hours** on the same date. Special hours replace the usual hours for that date only.
- **A new branch has no hours** (and the page says so), rather than made-up ones, so nobody books a branch by accident.
- **"Any available"** shows a time when at least one person who performs the service is free. When the appointment is
  made (Phase 5), the person with the fewest appointments that day gets it, and a random one of them on a tie.
- **A staff member who does not perform the service** never appears, and a service that is not bookable at the branch
  (Phase 3's rule) has no times at all.

**Time zones and daylight saving.** Times are stored in UTC and read in the business's time zone (set by the
super-admin; Manila by default). The Philippines has no daylight saving, but the engine handles zones that do: on the
night clocks jump forward, a time that does not exist (02:30) is skipped; on the night they fall back, the repeated hour
is offered once. Opening hours, closed days, and special hours are clock times and dates, so "09:00" stays 09:00 all
year. Blocked time and time off are exact moments, entered on the business's clock.

**Limits.** Up to 6 time ranges a day; one closed-day, blocked-time, or time-off entry covers at most 366 days; reasons
are up to 200 characters; nothing new can start in the past. Days ahead is 1 to 365, minimum notice up to 30 days, and
the cancellation cutoff up to 30 days.

**Who may do what.** The owner sets everything for every branch. A branch manager sets hours, rules, closed days,
special hours, and blocked time for their own branches, and hours and time off for their own branches' staff; closing
another branch is refused with "You can only close your own branches." Every change is in the audit log.

**Database.** Six new tables, each locked to its business by row-level security: `branch_hours`, `staff_hours`,
`special_hours`, `branch_closures`, `branch_blocked_times`, and `staff_time_off`. `branches` has four new `rules_*`
columns (existing branches get the default rules), and `staff` has `has_own_hours`. Like Phase 3's links, each row
carries the business ID in its foreign key, so one business's hours can never point at another's branch or staff.
Old entries are kept as history: the app only reads closed days and special hours from yesterday on, and blocked time
and time off that have not ended.

**No packages added.**

### How it is checked
693 tests in total (up from 556 at the end of Phase 3).
- **The slot engine (domain), 96 tests:** a normal day, split shifts, closed days, special hours, part-day blocked
  time, staff time off, staff hours outside the branch's, two branches with different hours, a service longer than a
  gap, buffers before and after, minimum notice, days ahead, slot intervals, shifts through midnight, several days at
  once, "Any available" with one, several, and no free staff, and the assignment rule (fewest appointments, then a
  fixed random pick in tests). The slot finder (Application) leaves out anyone who does not perform the service.
- **Time zones:** Manila, plus New York's daylight-saving nights (8 March and 1 November 2026): skipped and repeated
  times, days that are 23 or 25 hours long, and opening hours that stay on the local clock across the change.
- **A random check:** 300 random weeks of hours, time off, and existing appointments; more than 10,000 offered times
  are checked to never overlap an appointment (with buffers), fall outside the hours, or break the rules.
- **Who may do what:** the owner on every branch; managers only on their own branches and staff, including closing
  several branches at once; nothing works for another business.
- **Business isolation (real PostgreSQL):** each new table hides other businesses' rows through the filters, raw SQL,
  and without a business; inserting for another business is refused; a link to another business's branch or staff is
  refused even by the all-clients login; the database refuses impossible values (a range that ends before it starts,
  a day number out of range, invalid rules).
- **Saving and loading:** hours, rules, closed days, special hours, blocked time, and time off survive a save; past
  entries are left alone.
- **Pages over HTTP:** the owner opens any branch's hours; a manager sees only theirs, even when the address names
  another branch; another business's hours never appear.
- **Demo data:** hour counts after seeding, and a Phase 3 database gets the demo hours.

### Not there yet
- **No appointments yet**, so the engine's "busy" list is always empty and "Check free times" says so. Phase 5 feeds
  appointments and code holds into it.
- **The cancellation cutoff is stored but not used** until customers can cancel (6.5).
- **Blocked time and time off do not check existing appointments** yet; Phase 6 refuses them over appointments, as the
  plan says.
- **The dialogs have no automated click-through tests.** They call tested handlers, but please click through them once
  (see `docs/test-cases.md`, Phase 4).
- **Not tried in the running app by Claude:** the migration was not applied to your local database (migrations are
  reviewed first), so the pages were checked through the automated HTTP tests only.

### Your to-do
1. Read the migration `src/EllieAppointment.Migrations/Migrations/20261207093716_AddSchedules.cs`.
2. Apply it: `pwsh scripts/dev-setup.ps1` (safe to repeat), or
   `dotnet ef database update --project src/EllieAppointment.Migrations --startup-project src/EllieAppointment.Web`.
3. Restart the app; the demo businesses get their hours.

### Notes for later phases
- Read and change hours through `IScheduleStore` and the `ClientSchedule` aggregate, not by hand. Find times through
  `SlotFinder`, which checks bookability and qualified staff first.
- **Phase 5:** pass each staff member's appointments and unexpired code holds, **with their buffers**, as
  `StaffCalendar.Busy` (built in `SlotFinder`); pick the person for "Any available" with `IStaffAssigner`, using
  appointment counts on the slot's date in the client's time zone. The database exclusion constraint must use the same
  "appointment plus buffers" range. Also block deactivating a branch or staff member with future appointments (3.6).
- **Phase 6:** refuse blocked time and time off over existing appointments (in the schedule handlers, before
  `ClientSchedule.BlockTime` / `AddTimeOff`), and use `CancellationCutoffHours` for 6.5.
- `SlotFinder.MaxDays` (62) limits one search; the public calendar should ask for a month at a time.

### Commits
`1c34add` slot engine with time zone handling and staff assignment · `4fb192e` schedule tables with client isolation ·
`ac44ca2` schedule handlers with branch access, and the slot finder · `b2b113d` admin pages for hours, closed days,
blocked time, rules, and staff time off · `4288548` demo hours

---

## Phase 5: Public guest appointment flow and double-booking protection

**Finished:** 2026-12-08, on `develop`.

### In short
Customers can now **make an appointment on a business's own website**, without an account. Each client's address
opens a home page (hero, about, services, branches, and a contact form). "Make an appointment" leads through branch,
service, person (or "Any available"), and a calendar that shows only free times, then a short form. The customer gets
a 6-digit code by email; the time is held for 10 minutes while they type it in, and the right code confirms the
appointment at once. They get a confirmation email with a private link, and the branch's managers (or the owner) get
an alert. **Two people can never get the same person at the same time**: the database itself refuses it.

### What you can do now
**1. Apply the two new migrations, then restart the app** (see "Your to-do" below). Your local database still lacks
Phase 4's `AddSchedules` as well as Phase 5's `AddAppointments`.

**2. Open a demo business's site:** `http://demo1.localhost:5000` (salon, one branch) or `http://demo2.localhost:5000`
(dental, two branches). Locally, codes and confirmations are saved as pages in
`src/EllieAppointment.Web/App_Data/emails/` (as in Phase 2); open the newest file to read the code or click the link.

| Page | Address | What it does |
|---|---|---|
| Home | `/` | Hero with "Make an appointment", about, services with prices, branches with address and phone, and "Send us a message" |
| Branch | `/appointment` | The branch list; skipped straight to the branch when there is only one |
| Service | `/appointment/{branch}` | The branch's bookable services. This is also the **direct link for a branch** to put on social media or a flyer |
| Person | `.../{service}` | "Any available", then each person who performs the service at that branch, with photo and bio |
| Time | `.../{person}` | A month calendar: only dates with free times are links; pick one to see its start times. Arrows move between months, up to the branch's "days ahead" |
| Details | `.../details?time=...` | Name, email, mobile number (required), notes, the privacy notice, and "Send me a code" |
| Code | `/confirm/{id}` | Enter the code; "send a new code" if it did not arrive |
| Your appointment | `/my-appointment/{private token}` | What, when, with whom, where, and how to contact the branch. The link from the confirmation email |

**3. Try a race:** open the same time's details page in two browsers, send the first, then the second. The second
says "Sorry, that time was just taken" and offers other times.

### What exists in the app
**The double-booking guard.** Think of a staff member's day as a ruler: every appointment (with its buffers) is a
strip of tape on it. PostgreSQL refuses to stick a new strip anywhere it would overlap another strip on the same
person's ruler, whoever tries: the website, a future admin screen, or a bug. That is an *exclusion constraint* on
`staff_id` plus the time range (appointment and buffers), covering Unverified (held), Confirmed, Completed, and
NoShow. Cancelled and Expired strips are peeled off. The database cannot look at a clock, so before each new hold the
app marks holds whose 10 minutes ran out as Expired. Requests for the same person also queue for a moment (a lock per
staff member), because two racing inserts could otherwise deadlock instead of one cleanly losing.

**Nothing from the browser is trusted.** Every address part (branch, service, person) must belong to this business
and fit together, or the page is "Not found". When the form is sent, the server works out the free times again and
refuses a time that is not one of them (past, outside hours, too soon, too far ahead, or taken).

**"Any available"** tries the free people in the assignment order from Phase 4 (fewest appointments that day, then a
random pick). If someone takes the first person a moment earlier, it moves on to the next free person instead of
failing.

**Codes and private links.**
- The code is 6 digits, stored only as a hash (a one-way fingerprint), so even the database cannot show it.
- 5 wrong tries release the time. A new code can be sent at most 3 times per request, a minute apart, and the old code
  stops working.
- One email address can start 5 requests an hour, so nobody can flood someone else's inbox.
- The private link is a long random token, also stored only as a hash. It works for 7 days after the appointment ends,
  and only on that business's site. Pages with personal details or private links are not cached and do not pass
  their address to other sites.
- The code page shows nothing personal (only a masked email), because anyone with its address can open it.

**Customers** are created only when the code proves the email address, one per email per business. **Inquiries:**
when someone fills in the form but the time was taken before it could be held, their details are kept as an
"appointment request" inquiry; contact-form messages are kept as "contact message" inquiries, with their branch. Both
are for the follow-up list in Phase 6.

**Spam protection.** A hidden "honeypot" field that people never see (bots fill in everything): appointment requests
are refused, and contact messages pretend to be sent but nothing is kept or emailed. Every form post on a business's
site counts against a limit of 10 per minute per IP address (sign-in keeps its own 20); over the limit, a short "Too
many tries" page. Both limits are settings (`RateLimits:SiteFormPostsPerMinute`, `RateLimits:SignInPostsPerMinute`).
The privacy notice (Data Privacy Act of 2012) must be ticked on both forms.

**Who gets emails.** The customer: the code, then the confirmation with the private link (replies go to the branch's
email). The alert "New appointment" and contact messages go to the branch's managers, or the owner when the branch
has none (replies go to the customer). Emails are sent straight away; the retrying outbox comes in Phase 7.

**Settings** (`Appointments` section): `HoldMinutes` (10) and `MaxRequestsPerEmailPerHour` (5).

**Pages.** Static pages with plain links and forms, no script, so they are fast and work on any phone. Mobile first:
one column, 48-pixel touch targets, and wider layouts from 720 pixels. The look is a neutral placeholder built on
design tokens (CSS variables in `wwwroot/site.css`), ready for Phase 8's designs. The pages answer only on a business's
site, never on the admin or product address.

**Phase 3's leftover (3.6).** A staff member or branch with upcoming appointments can no longer be deactivated, and a
staff member with upcoming appointments cannot be moved to another branch. Phase 6 adds the screens to reschedule or
cancel them first.

**Database.** Four new tables, each locked to its business by row-level security: `appointments`,
`appointment_services` (one row per appointment in v1), `customers`, and `inquiries`. Foreign keys carry the business
ID, as in Phases 3 and 4. The migration turns on PostgreSQL's built-in `btree_gist` extension, which the exclusion
constraint needs.

**No packages added.**

### How it is checked
801 tests in total (up from 693 at the end of Phase 4).
- **Domain:** holding, codes (right, wrong, too many, too late, resend limits), the private token, status changes,
  customers and inquiries, and the 3.6 deactivation checks.
- **Application:** the whole request with fakes: holding and the code email, the held time leaving the free times,
  confirmation and alerts (managers, else the owner), wrong and late codes, resending, "Any available" skipping a
  taken person, a taken time kept as an inquiry, tampered branch/service/staff/time refused, input checks, honeypot,
  the per-email limit; the contact form's branch choice and recipients.
- **Real PostgreSQL:** parallel holds for the same person and time give exactly one success; the same time with two
  people gives two; buffers cannot overlap but may touch; an expired hold frees the time; cancelled appointments free
  it; the constraint applies to any writer; parallel "Any available" requests never double-book; parallel wrong codes
  keep the attempt limit; business isolation for every new table.
- **Pages over HTTP (the whole app):** the full flow from the branch step to the private page and the emails, without
  script; wrong code then the right one; a resend too soon; a held time leaving one person's times but not another's;
  a time taken while the form was open; tampered addresses and times (404 or "no longer free"); another business's
  links; pages missing on the admin and product addresses; several branches; honeypot; the per-IP limit; a suspended
  business refusing a form opened earlier; the home page and contact form (branch manager gets it, owner does not;
  privacy consent required).

### Not there yet
- **Cancelling or rescheduling from the private link** is Phase 6 (6.5). The page says how to contact the branch.
- **Optional Cloudflare Turnstile** (5.7) is not added. The honeypot and limits cover the basics. Turnstile needs a
  Cloudflare account and keys, so add it if spam gets through after launch.
- **Real emails:** emails go out through `IEmailSender` (Resend, or the local fake). Sending to real customers needs
  your product domain verified in Resend (see "Your to-do").
- **Posts** on the home page come with the module in Phase 8b, and the client's own text and design in Phase 8.
- **Not tried in the running app by Claude**, for the same reason as Phase 4: the migrations are yours to review and
  apply first. The automated HTTP tests run the whole app on a freshly migrated database.

### Your to-do
1. Read the migrations `20261207093716_AddSchedules.cs` (Phase 4) and `20261207102859_AddAppointments.cs` in
   `src/EllieAppointment.Migrations/Migrations/`.
2. Apply them: `pwsh scripts/dev-setup.ps1` (safe to repeat), or
   `dotnet ef database update --project src/EllieAppointment.Migrations --startup-project src/EllieAppointment.Web`.
3. Restart the app and go through the Phase 5 tests in `docs/test-cases.md`, including the phone view (P5-PHN-01).
   The real-phone test (P5-PHN-02) needs a real address, so it waits for the dev deploy in Phase 10.
4. Before real customers: buy the product domain and verify it in Resend (from the plan's "Before you start").

### Notes for later phases
- Make and change appointments only through `IAppointmentStore` (`AddHoldAsync`, `UpdateAsync`, `EnterCodeAsync`).
  `AddHoldAsync` marks expired holds, takes the per-staff lock, and reports a lost race as `HoldOutcome.SlotTaken`
  instead of an error. `UpdateAsync` locks the appointment row but does not catch the constraint yet, so Phase 6's
  manual appointments, reschedule, and reassign must add the same lock and turn the refusal into a result.
- Free times count appointments and unexpired holds as busy through `SlotFinder`; check a chosen time with
  `SlotFinder.ChooseAsync` before saving.
- **Phase 6:** a reschedule or reassign is a change of the time range, so it needs its own concurrency test. Use the
  `appointment_request` and `contact_message` inquiries and the Unverified/Expired/Cancelled/NoShow appointments for
  the follow-up report. 6.5 uses `Branch.Rules.CancellationCutoffHours`.
- **Phase 7:** move the code, confirmation, alert, and contact emails (`AppointmentEmails`, `ContactHandler`) into the
  outbox, with codes first. The background job can also mark stale holds Expired (the store already does it before
  each insert).
- **Phase 9:** the public forms are the main spam target; revisit Turnstile and the limits with real traffic. Phase
  10's forwarded headers matter here too, because the limits use the client IP.

### Commits
`f82a147` appointments, customers, and inquiries in the domain · `1288709` appointment tables with the
double-booking constraint · `db4c207` hold, code, and confirm appointments in the Application layer · `eed3499` rate
limits on client sites · `8a9500a` public appointment pages · `2b8f2eb` client home page with the contact form ·
`d28f450` suspended-site test

---

## Phase 6: Appointment management, follow-up report, and customers (admin)

**Finished:** 2026-12-08, on `develop`.

### In short
Owners and branch managers can now **run the day from the admin area**: a calendar and a list of appointments, adding
walk-in and phone appointments, changing the time or the person, cancelling (with suggested new times for the
customer), and marking appointments completed or missed. There is a customer list with each person's history, and a
**follow-up list** of people who did not get or keep an appointment, with notes and a CSV download. Customers can
**cancel or move their own appointment** from the private link until the branch's cutoff. Blocked time, closed days,
and time off can no longer be saved over appointments. Old unfinished requests are deleted after 12 months, and the
super-admin can download all of one client's data.

### What you can do now
**1. Restart the app.** The new migration `AddAppointmentManagement` is already applied to your local database.

**2. In the admin area** (`http://admin.localhost:5000`, as an owner or a branch manager), four new menu items:

| Page | Address | What it does |
|---|---|---|
| Calendar | `/admin/calendar` | One branch, **Day** (a column per staff member) or **Week** (a column per day, with a staff filter). White is open, grey is closed. Click an appointment to see it and act on it. `?date=2026-12-08&view=week` opens a given day or week |
| Appointments | `/admin/appointments` | A list with filters: branch, staff, status, dates, a customer search, and "Upcoming only". Click a row for the details |
| Customers | `/admin/customers` | Everyone who confirmed an appointment (or was added by the business), searchable, with their history |
| Follow-ups | `/admin/follow-ups` | Not verified, cancelled, no-show, "time was taken", and contact messages, with filters and **Export CSV** |

**The appointment window** (from the calendar, list, or customer history) shows the details and, depending on the
status:
- **Change time or staff:** any active person at the branch who performs the service, at a time in their working
  hours that is free. Free times for the chosen date are shown as shortcuts, but any minute can be typed.
- **Cancel appointment:** with "Suggest new times in the email" ticked, the customer gets up to 5 free times (the
  first free time on each day over the next two weeks) and a link to choose a new time.
- **Completed** and **No-show:** once the appointment has started; they can be switched back and forth to correct a
  mistake.

**New appointment** (on the calendar and the list) is for walk-ins and phone calls: it is confirmed at once, without a
code. The customer's **email is required** (for the record, the customer list, and the private link), as is the mobile
number. The time must be **inside working hours**: branch and staff hours, closed days, blocked time, time off, and
other appointments all count, but the customer rules do not (no minimum notice, no "days ahead" limit, any minute, and
earlier today is fine). The customer gets the usual confirmation email with their private link.

**3. On a business's site,** the private link page now says until when the appointment can be changed online, with
**Change the time** (a calendar of the same person's free times, then "Change to this time") and **Cancel the
appointment** (after a "Yes, cancel it" step). After the cutoff (the branch's "cancellation cutoff" from the Hours
page) it says to contact the branch instead.

**4. Blocked time over appointments.** On Hours (blocked time, closed days) and a staff member's hours (time off),
saving over an appointment is refused. The window lists the appointments in the way, each with **Change** and
**Cancel**; once they are cleared, save again. A customer cancelled this way is emailed free times outside the
blocked period.

**5. Deactivating someone with upcoming appointments** (Staff or Branches) is still refused, and the message now has
**See upcoming appointments**, which opens the list filtered to that person or branch.

**6. As super-admin,** a client's page has **Export data**: a zip with `branches.csv`, `customers.csv`, and
`appointments.csv`.

### What exists in the app
**Changing a time is guarded like making one.** Think of the per-person queue from Phase 5 as a single ticket
counter for each staff member: a change of time or person first takes that person's ticket, then locks the
appointment, then saves. The database's double-booking rule still has the last word: if another request won the
time a moment earlier, the change is refused with "Sorry, that time was just taken" and the appointment keeps its old
time. A move keeps the length and buffers it was booked with, even if the service's length changed since.

**Who sees what.** Every screen and action checks the branch: a branch manager sees and changes only their branches'
appointments, customers, and follow-ups (the CSV too). Customers appear for a manager only if they have an
appointment at one of the manager's branches, and only those appointments show.

**Emails** (sent straight away; the outbox is Phase 7):
- Customer: confirmation for a manual appointment; "Changed" when the business or the customer moves it; "Cancelled"
  when the business cancels (with or without suggested times) or the customer cancels.
- Branch managers (or the owner when the branch has none): an alert when a customer moves or cancels online.
- The confirmation's link now reads "See, change, or cancel your appointment".

**The audit log** records every admin action (added, changed, cancelled, completed, no-show, follow-up recorded, CSV
exported, client data exported). The summaries never contain customer names or contact details: "Haircut on 8 Dec
2026 10:00 with Ana at Makati".

**Follow-up list.** An appointment request whose code was never entered joins the list once its hold has run out.
Cancelled and no-show appointments are on it too, plus the inquiries from Phase 5. Completed and confirmed
appointments are not. The date filter is the date the request or message **came in** (default: the last 30 days).
For each entry the business records "contacted", an outcome (made an appointment, not interested, no reply, other),
and notes (up to 1,000 characters, only for the team). The CSV has the same filters, starts with a byte-order mark
so Excel reads names like "Peña" correctly, and defuses cells that look like formulas.

**Retention.** A background job (every six hours) deletes appointment requests that never got their code (Unverified
or Expired) and inquiries older than `Retention:UnfinishedRequestMonths` (12). Confirmed, completed, cancelled, and
missed appointments are history and stay. It works across all clients, so it uses system access (listed in
`SystemDataAccessTests`, with the super-admin export). The overdue check and the purge now share one small
`PeriodicJob` base; `Jobs:Enabled = false` still turns both off.

**Database.** One migration, `AddAppointmentManagement`: who cancelled an appointment (`cancelled_by`, customer or
business; existing cancelled rows became "business"), and the follow-up columns (`follow_up_contacted`,
`follow_up_outcome`, `follow_up_notes`, `follow_up_updated_utc`) on `appointments` and `inquiries`. Check constraints
keep "cancelled by" filled exactly when an appointment is cancelled, and the outcome to the known values.

**Public pages.** The month calendar of free times is now one shared piece (`SlotCalendar`) used by both the
appointment flow and "Change the time". Still no script.

**No packages added.** The zip uses .NET's built-in `System.IO.Compression`.

### How it is checked
886 tests in total (up from 801 at the end of Phase 5).
- **Domain:** cancelling (business and customer, the cutoff), moving (same time refused, booked length kept),
  completed and no-show (only once started, correctable), follow-up notes, and the slot engine's "who is free at
  exactly this minute".
- **Application:** manual appointments (email and mobile required, working hours, other appointments, earlier today,
  "Anyone free", branch managers limited to their branches), moving and reassigning, cancelling with suggested times,
  marking, the calendar and list filters, customers and history per branch, the customer's own cancel and move (the
  cutoff, the customer rules, the booked length, a lost race keeping the old time and sending nothing), blocked time,
  closed days, and time off over appointments (holds count until they expire; managers see only their branches),
  the follow-up list, its notes, and CSV, the retention cut-off, and the client export.
- **Real PostgreSQL:** manual appointments and customer linking (also two at once for a new customer); parallel moves
  to the same time give exactly one success; a reassign racing a hold; cancel freeing the time; follow-up notes; the
  list queries per branch; the purge deleting only old unfinished requests and inquiries of every client; the export
  reading one client only.
- **Pages over HTTP:** the calendar, list, customers, and follow-ups for the owner and for a manager (only their
  branches); the follow-up CSV (signed-in admins only, branch-limited); the customer's change and cancel through the
  private link, with the emails; unknown links; the super-admin's export (owners are refused).

### Not there yet
- **Automatic "Completed"** a day after an appointment ends is the Phase 7 background work; for now staff mark it.
- **Emails** go out straight away, without retries, until the Phase 7 outbox.
- **Calendar extras:** no drag and drop, and clicking an empty time does not start a new appointment (use "New
  appointment").
- **A small race with blocked time:** the check for appointments runs just before the blocked time is saved, not in
  the same database transaction as new appointments. A customer confirming in that same moment can still land in
  the new blocked time; it then shows on the calendar for the business to handle.
- **The privacy notice** says "12 months" as fixed text. If you change `Retention:UnfinishedRequestMonths`, change the
  notice too.
- **Not tried in the running app by Claude**, because your app was running and holding the build output. The
  automated HTTP tests run the whole app on a freshly migrated database.

### Your to-do
1. Read the migration `20261208073334_AddAppointmentManagement.cs` in `src/EllieAppointment.Migrations/Migrations/`
   (already applied to your local database).
2. Restart the app and go through the Phase 6 tests in `docs/test-cases.md`.

### Notes for later phases
- **Changes of time** go only through `IAppointmentStore.ChangeTimeAsync` (staff turn, then row lock, then the
  constraint turned into `IAppointmentStore.TimeTaken`). Business-made appointments go through `AddBookedAsync`.
  Check a business time with `SlotFinder.FreeStaffAtAsync` (working hours, no customer rules) and a customer time with
  `SlotFinder.ChooseAsync` (customer rules; pass `OwnBooking` when moving their own appointment).
- **Phase 7:** move the new emails (`AppointmentEmails.CancelledByBusiness`, `CancelledByCustomer`,
  `CancellationAlert`, `Moved`, `MovedAlert`, and the manual confirmation) into the outbox. The auto-completion job
  can be another `PeriodicJob` and use `Appointment.MarkCompleted` through `IAppointmentStore.UpdateAsync`.
- **Phase 8:** the designs must style the new public pieces: `SlotCalendar`, `.site-actions`,
  `.site-button-secondary`, and `.site-button-danger` in `wwwroot/site.css`.
- **Phase 9:** the follow-up CSV and the client export hold personal data; both are audited and served only after the
  right policy. Consider a download limit, and reading the privacy notice's months from `RetentionSettings`.

### Commits
`9e01270` cancel, move, and mark appointments, and follow-up notes, in the domain · `2d1932d` book, move, and list
appointments through the store · `f495a0d` admin appointment handler · `2c31d78` admin calendar, list, and
appointment windows · `7501e0c` customer list with history · `0cf563c` customers cancel or move through the private
link · `62ac25c` blocked time, closed days, and time off refused over appointments · `1b32b91` follow-up list and CSV
· `6f69f93` retention purge · `9946493` super-admin client export

---

## Phase 7: Notifications and background worker

**Finished:** 2026-12-08, on `develop`.

### In short
Every email now goes into an **outbox** first and is sent by a background worker a moment later, so a Resend outage
delays emails instead of losing them. Appointment codes and password or invite links jump the queue. Customers now
get a **reminder** a day before their appointment (with a link to change or cancel it), and a short email when a
request ran out because the code was never entered. Appointments are marked **Completed** by themselves a day after
they end. Customer emails show the **business's name** as the sender. The super-admin is **warned at 80 emails** in
a day and can see the day's count on the super-admin home page.

### What you can do now
**1. Restart the app.** Two new migrations, `AddEmailOutbox` and `AddAppointmentNotices`, are already applied to your
local database.

**2. Emails look the same, and still land in `App_Data/emails/`**, but each file appears a moment after the action
rather than during it. Customer emails now come from `"Bella Salon" <no-reply@...>` (the product's address with the
business's name), with replies going to the branch. Alerts to the business still come from EllieAppointment, with
replies going to the customer.

**3. Reminders.** A customer with a confirmed appointment gets "Reminder: Haircut on ..." 24 hours before it
(`Reminders:HoursBefore`), with the branch name and address and a "See, change, or cancel your appointment" link.
Some rules:
- One reminder per appointment time. If the appointment moves, the new time gets its own reminder.
- An appointment made or moved less than 24 hours ahead gets no reminder: the confirmation or "Changed" email has
  just told the customer.
- A **suspended** business's reminders have no link (its site shows the "unavailable" page) and say to call or
  email the branch instead. A **cancelled** business sends none.

**4. "Not completed" emails.** When someone asks for a time but never enters the code, they get one email about 10 to
15 minutes later: the time was released and nothing is booked, with a "Choose a time again" link to the same service
at the same branch. Nobody gets it after typing a wrong code 5 times (the page already said so), and someone who
tried again only hears about their latest request. Only for active businesses.

**5. Automatic "Completed".** A confirmed appointment is marked Completed a day after it ends. Staff can still change
it to No-show (or back) from the appointment window. An appointment someone marks at the same moment keeps their mark.

**6. Super-admin.** The home page (`/super`) has an **Emails** box: sent today (UTC), waiting to be sent (retries
included), and failed in the last 7 days. When the day's count reaches 80 (`Email:DailyWarningAt`), each super-admin
gets one "Email warning" email that day.

To try reminders and the warning without waiting a day, see the start of Phase 7 in `docs/test-cases.md`
(`Reminders__HoursBefore = 1`, `Email__DailyWarningAt = 5`).

### What exists in the app
**The outbox, in plain words.** Think of a post office tray. The app drops each letter in the tray (the
`email_outbox` table) and carries on; a clerk (the background worker) posts them. The clerk is woken the moment a
letter lands, so codes still arrive in seconds, and otherwise checks the tray every 30 seconds. If the post office
(Resend) is closed, the letter goes back in the tray with a note to try again in 1 minute, then 5, 15, an hour, and
so on up to 12 hours, 8 tries in all. A letter Resend refuses for good (a bad address, for example) is not retried.
A letter that would arrive too late to be any use is not sent: a code after its 10-minute hold, a reminder after
the appointment, a password link after it expires.

**No double sending.** Each email's outbox ID goes to Resend as an "idempotency key": if the app stops right after
Resend accepted an email but before it noted that, the retry is recognized by Resend and not delivered again. The
tray also locks each letter while it is being posted, so two copies of the app never post the same one.

**Codes first.** Appointment codes, invite links, password links, and the daily warning go ahead of everything else
whenever there is a queue.

**Nothing readable is kept.** A waiting email holds a working code or private link, so the outbox is reachable only
through system access (the app's own database role has no rights on it at all), and once an email is sent, refused,
or too late, its recipient, subject, and bodies are wiped; a database check refuses a finished row with content.
What stays is what kind of email it was, for which client, and what happened. Those records are deleted after
30 days by the retention job.

**Reminders and "not completed" emails** are worked out every 5 minutes by a new background job
(`AppointmentUpkeepJob`). For all clients at once it expires holds whose 10 minutes ran out and marks past
appointments completed; then, for each client with something to send, it works **as that client** (the same
one-client data access as the client's own site), so row-level security still applies. Each reminder or notice is
written on the appointment before its email is queued, so a restart never sends a second one (at worst, a crash at
that exact moment loses one).

**A second private link.** The confirmation's link cannot be re-sent: only its fingerprint (hash) is stored. So the
reminder carries a new link of its own to the same page; both work until a week after the appointment.

**Where everything goes:** every part of the app now queues through `IEmailOutbox`. An architecture test makes sure
only the outbox's worker talks to the email provider (`IEmailSender`).

**Settings** (all optional): `Email:DailyWarningAt` (80), `Reminders:HoursBefore` (24). `Jobs:Enabled = false` still
turns off all background work, the email worker included.

**Database.** `AddEmailOutbox`: the `email_outbox` table, system access only. `AddAppointmentNotices`:
`reminder_sent_utc`, `reminder_token_hash`, and `expiry_notice_sent_utc` on `appointments`, with indexes for the
background searches. Existing confirmed appointments in the next 24 hours get their reminder after the update.

**No packages added.** The worker uses .NET's own `BackgroundService` and channels.

### How it is checked
942 tests in total (up from 886 at the end of Phase 6).
- **Domain:** the outbox email's life (sent, retried with growing waits, given up after 8 tries, refused, too late,
  content wiped, codes first); when a reminder is due (lead time, once, not after a recent confirmation or move, a new
  one after a move, only confirmed); when a "not completed" notice is due.
- **Application:** queueing for the current client and waking the worker; sending codes first with the idempotency
  key; a failed email sent on a later run; a provider error that throws not stopping the queue; emails too late not
  sent; the warning once per UTC day to each super-admin; the summary; the code email's kind, deadline, and sender
  name; reminders (the branch's name and address, a working link, once, after a move, suspended without a link,
  cancelled none); "not completed" notices (once, with the booking link, only the latest request, not for a
  suspended business); old outbox records deleted after 30 days.
- **Real PostgreSQL:** the outbox order; four workers sending 20 emails with none sent twice; a crash mid-send leaving
  the email for the next try; cleanup; the check refusing content on a finished email; the app role refused the
  outbox; the reminder and notice searches (one client only, the reminder link found, the time window); the
  cross-client upkeep (expired holds, past appointments completed, a no-show kept, cancelled clients left out).
- **Resend:** the idempotency header and the sender name in From; 409 treated as "try again".
- **Pages over HTTP:** all earlier email tests now run through the real outbox table and worker; the job's run for
  one client (reminder with a link that opens the appointment, no second reminder, no link when suspended); the
  super-admin home's email box.

### Not there yet
- **A real inbox.** Locally everything is a file. Delivery, spam placement, and replies (P7-01 to P7-03) need the
  product domain verified in Resend, so they wait for the dev deploy.
- **Hard daily limit.** The app warns at 80 but does not stop sending at 100: Resend refuses the rest of the day, the
  emails wait and retry, and codes that cannot go out within their 10 minutes are dropped. If that happens often,
  consider a paid Resend plan, or ask for a reserve kept for codes.
- **The day is UTC** (midnight UTC is 8 in the morning in Manila), to match Resend's own count.
- **Account emails** (invites, password links, authenticator resets) have no business name as sender: they are the
  product's own.
- **Not tried in the running app by Claude**, because your app was running and holding the build output. The
  automated HTTP tests run the whole app on a freshly migrated database.

### Your to-do
1. Read the migrations `..._AddEmailOutbox.cs` and `..._AddAppointmentNotices.cs` in
   `src/EllieAppointment.Migrations/Migrations/` (already applied to your local database).
2. Restart the app and go through the Phase 7 tests in `docs/test-cases.md`.
3. Before the real-inbox tests: buy the product domain and verify it in Resend (from the plan's "Before you start").

### Notes for later phases
- **Send email only with `IEmailOutbox.QueueAsync`**, choosing an `EmailKind` (it sets the priority) and a
  `sendBefore` when the email goes stale. Customer emails pass the business name as `senderName`.
- **New background work:** another `PeriodicJob`. Work that must act as one client creates a scope and calls
  `ClientContext.Initialize(HostResolution.ForClient(...), new ClaimsPrincipal())`, as `AppointmentUpkeepJob` does.
- **Phase 8:** the reminder and "not completed" emails link to the public pages (`/my-appointment/...`,
  `/appointment/{branch}/{service}`); keep those addresses when building the designs.
- **Phase 9:** the outbox and the background job are worth a look in the security review (system access users are
  listed in `SystemDataAccessTests`).
- **Phase 10:** with more than one app instance, each wakes only its own worker; the others pick emails up within
  30 seconds. Persisting Data Protection keys is unrelated to the outbox (it stores no encrypted content).

### Commits
`07c2b0f` email outbox with retries, codes first, and a daily warning · `1cd273e` every email through the outbox,
with the business as sender name · `c1f06e8` reminders, request-expired notices, and automatic completion ·
`67d92c5` email status on the super-admin home page, and outbox cleanup

---

## Phase 8: Three designs and client branding

**Finished:** 2026-12-08, on `develop`.

### In short
Every client's public site now uses one of **three designs**, Fresh, Bold, or Elegant, with the client's own
**colors, logo, pictures, text, and contact details**. The super-admin picks the design when adding a client and
changes everything later in a **design editor with a live preview**: edits show in the preview straight away, and the
live site changes only on "Save and publish". Colors that would make the text unreadable are refused; brand colors
that are merely faint are kept and the site adjusts around them. Clients cannot change their own design. The demo
data now has **three businesses, one on each design**.

### What you can do now
**1. Restart the app.** The migration `AddClientThemes` is already applied to your local database. On start the demo
data adds `demo3` and gives each demo business its design.

**2. See the three designs:**

| Address | Business | Design |
|---|---|---|
| `http://demo1.localhost:5000` | Demo Beauty Salon, one branch | **Elegant:** serif headings, a split hero with an arched picture, centered sections, dotted lines to the prices |
| `http://demo2.localhost:5000` | Demo Dental Clinic, two branches | **Fresh:** light and rounded, a soft tinted hero, services as cards |
| `http://demo3.localhost:5000` | Demo Barber Shop, one branch | **Bold:** dark bands, a full-width hero picture, uppercase headings, square corners |

Each covers the home page and the appointment pages (choosing a time, the code, the private "my appointment" page).
They share the same page parts; only the stylesheet differs. The demo sites have no pictures, because the repo has
no stock photos: upload some in the editor to see the hero and about pictures.

**3. Edit a client's site.** Super-admin > Clients > a client > "Edit the website design". On the left:
- **Design:** the three choices. Switching keeps the colors, pictures, and text.
- **Colors:** main color, background, and text, each with a color picker or a hex code, and a button to go back to
  the design's own colors.
- **Pictures:** logo (shown instead of the business name; a transparent PNG works best), hero, and about. JPG, PNG,
  or WebP up to 8 MB. Large pictures are made smaller; small ones are never stretched.
- **Text:** hero heading and line, about heading and text. Empty parts show sensible defaults (the business name,
  "About us", and so on). Plain text only; line breaks are kept.
- **Contact details:** phone, email, Facebook and Instagram (`https://` links only). Each branch still shows its
  own address and phone.

On the right, the client's real home page (their own services and branches) with the draft applied, at desktop or
phone width. "Undo changes" goes back to what is saved.

**4. Pick the design when adding a client.** Clients > Add client has a Design choice (Fresh by default).

### What exists in the app
**Colors, in plain words.** Think of a house painter given three paint colors by the owner. The owner can choose any
main color they like, but if the wall and the writing on it are too close in shade, the painter says no: nobody could
read it. For everything else, the painter mixes: a pale yellow front door gets a darker yellow outline so you can
still see it, the writing on the door is black instead of white, and links are painted a darker shade of the main
color. So the only color rule the super-admin meets is "text on background must reach 4.5:1" (the usual web
accessibility level); the site works out the rest (`ThemePalette`). A test tries 2,000 random color choices and
checks every text in the site stays readable.

**Designs.** One stylesheet (`site.css`) holds all three. The page says which design it wants
(`data-layout="bold"`), and each design sets its own fonts, corner shapes, spacing, heading style, and home page
layout. The colors come from a small per-client stylesheet, `/theme/theme.css`, which sets the color variables
everything else uses. Fonts are the ones already on the visitor's device (Georgia for Elegant's headings), so the
sites load fast and nothing is fetched from font services.

**Caching.** The client's stylesheet and pictures (`/theme/logo`, `/theme/hero`, `/theme/about`) are answered only
on the client's own site and carry the time of the last save in their address, so browsers keep them for a year
and fetch new ones right after a save. There is no server-side cache of designs.

**The preview.** A draft lives only in the app's memory, for 30 minutes after the last change, under a key holding
the client's ID and a random token. The preview is a super-admin-only address
(`/super/clients/{id}/preview/{token}`), never stored by the browser, that draws the client's home page and a sample
appointment step from the draft. Links and buttons in it do nothing. Nothing reaches the live site or the database
until "Save and publish".

**Pictures** are checked by their content (not their name), resized with SkiaSharp (logo up to 800 x 300 as PNG,
hero up to 2400 x 1600 and about up to 1600 x 1600 as JPEG, with photo details such as location removed), and stored
under `{clientId}/branding/` with random names only when saved. The picture a save replaces is deleted afterwards; if
the save fails, the new file is deleted instead.

**Database.** `AddClientThemes`: the `client_themes` table, one row per client, with checks on the design and the
color format. The app's own role can only read it (and only its own client's row, through row-level security);
saving goes through the super-admin's system access. A client without a row shows the Fresh design with its default
colors, so existing clients needed no data change.

**Audit.** Every save is recorded as "Saved the site design: Bold, colors #f5b700, #ffffff, #141414, new hero
picture." Adding a client records its design.

**No packages added.**

### How it is checked
1,008 tests in total (up from 942 at the end of Phase 7).
- **Domain:** hex colors and contrast; the defaults of each design are readable; 2,000 random palettes all give
  readable text, links, and buttons; switching design keeps colors, text, and pictures; text and link limits
  (`https` only); a replaced picture's file is handed back for deleting.
- **Application:** the editor's checks and messages; saving the design, colors, text, contacts, and pictures; files
  stored per client, the replaced one deleted, the new one deleted when saving fails; upload checks (wrong type, fake
  extension, too big, unreadable picture); a new client gets the chosen design; the site loads its look.
- **Real PostgreSQL:** each client reads only its own design; the app role cannot add or change one; a failed save
  changes nothing; pictures resized and never enlarged, PNG keeping
  transparency; the three demo businesses with their designs, and older local databases catching up.
- **Pages over HTTP:** the theme stylesheet and pictures for the site's own client only, cached until the next
  save, nothing on the admin address; the editor reachable from the client page; the preview showing the draft with
  the client's real services while the live site stays as it was; a draft answering only for its own client and
  token, and gone once ended; owners and signed-out visitors kept out of the editor and the preview.

### Not there yet
- **A look in a real browser by Claude.** The designs were drawn and approved first, and the pages are checked
  over HTTP, but Claude did not open the running app (yours was running). The phone and desktop checks are in
  `docs/test-cases.md` (P8-DEM).
- **Posts pages** (Phase 8b) do not exist yet, so the designs cover the home page and appointment pages only.
- **Emails** keep the plain product look: no client logo or colors.
- **Business name** is the client's name from the client page; the design editor has no separate display name.
  Ask if a client needs a different name on the site.
- **The stylesheet address** is `/theme/theme.css` (the plan said `/theme.css`), so all theme files sit under one
  folder.
- **Pictures on Linux** (the Docker image) are resized by the same SkiaSharp library as staff photos, but only tried
  on Windows so far.

### Your to-do
1. Read the migration `..._AddClientThemes.cs` in `src/EllieAppointment.Migrations/Migrations/` (already applied to
   your local database).
2. Restart the app and go through the Phase 8 tests in `docs/test-cases.md`, starting with the three demo sites on
   your phone and desktop.
3. Tell Claude what to change in any design. A change to a design is a stylesheet change for all clients on it.

### Notes for later phases
- **New public pages** go inside `<SiteFrame Site="...">` and use the `--site-color-*` and design variables from
  `site.css`, never fixed colors, so all three designs and every client's colors apply. Check the page in each
  design.
- **Phase 8b:** style the posts list and post page for each design, and decide whether the design preview should show
  a sample post.
- **Phase 9:** the preview addresses and picture uploads are worth a look in the security review. The site uses no
  inline scripts; the admin editor uses inline styles (as MudBlazor does), which a strict CSP must allow.
- **Phase 10:** the theme files are cached per host, so a CDN in front of the app must keep the host in its cache
  key. Back up the storage folder: it now holds branding pictures as well as staff photos and receipts.

### Commits
`01cd743` client theme with three designs, brand colors, and a contrast check · `57bf8f2` client themes table,
read-only for the app role · `bf7828a` three site designs and a per-client theme stylesheet · `a3cbc7a` branding
handler with checked picture uploads · `c62ea13` super-admin design editor with a live preview · `00b0598` three
demo clients, one on each design

## Phase 8b: Client posts

**Finished:** 2026-12-09, on `develop`.

### In short
A business can now publish **posts** (news, offers, tips) with **pictures** on its own site, from its admin area.
Posts are an **optional module**: the super-admin switches it on per client and can give a client more picture
space. The owner writes a post, adds pictures, sees a **preview in the site's own design**, and publishes it. Visitors
see the latest three posts on the home page, a **Posts** page with all of them, and a page per post, in all three
designs. Search engines get a description, a sitemap, and a picture for shared links. The demo businesses each have
two posts and a draft.

### What you can do now
**1. Restart the app.** The migration `AddPosts` is already applied to your local database. On start the demo data
switches Posts on for `demo1`, `demo2`, and `demo3` and adds two published posts and a draft to each.

**2. See posts on the demo sites.** `http://demo1.localhost:5000` (Elegant), `demo2` (Fresh), and `demo3` (Bold)
each show a "Latest posts" section and a "Posts" link in the header. Open a post to see the subheading, list, bold
and italic text. The demo posts have no pictures, because the repo has no stock photos.

**3. Switch Posts on for a client.** Super-admin > Clients > a client > **Modules**: the "Posts" switch and
"Space for post pictures (MB)". Leave the space empty for the default, 200 MB; the card shows how much is used.
Switching off hides the posts at once (the site answers "Not found") but keeps them; switching on again brings them
back.

**4. Write a post as the owner.** Sign in as the business owner: **Posts** is in the menu. "New post", then a title
and the text, then "Save draft". Then:
- **Pictures:** "Add pictures" (several at once). JPG, PNG, or WebP, up to 2 MB each, at most 10 per post. The first
  picture is the cover (shown big at the top and on the post's card); "Make cover" picks another, "No cover" none.
  Arrows change the order, and each picture has a description for people who cannot see it.
- **Preview:** next to the editor, the saved post in the business's own design, at desktop or phone width.
- **Publish** puts it on the site, dated today. **Unpublish** takes it off and keeps it as a draft. **Delete** removes
  it and its pictures for good.
- The address (`/posts/your-title`) follows the title until the post is first published, then stays the same, so
  links people shared keep working.

**Formatting, in plain words.** The owner types plain text, a bit like a text message with a few extra tricks: a
blank line starts a new paragraph, `## ` at the start of a line makes a subheading, lines starting with `- ` make a
list, `**bold**` and `*italic*` for emphasis, and `[our menu](https://...)` for a link (a web address on its own
becomes a link too). The "Formatting" panel under the text explains this. Anything else, including HTML tags, shows
up as the plain characters typed.

### What exists in the app
**Text safety.** Think of a typesetter who reads the owner's text and sets it with their own letters: whatever the
owner types, the typesetter only knows how to make paragraphs, subheadings, lists, bold, italic, and links, so a
`<script>` tag comes out as the printed characters `<script>`, never as code. That is how posts work: `PostText`
reads the text into paragraphs, headings, and lists, and Razor components draw them, so no HTML from the owner ever
reaches the page and no Markdown or sanitizer package was needed. Links work only for `http` and `https` addresses
(a `javascript:` link stays plain text), and carry `rel="nofollow noopener noreferrer"`. Titles are at most 150
characters, text 20,000, picture descriptions 200.

**Pictures** are checked by their content (not their name), must be at most 2 MB as uploaded, and are made into two
JPEGs with SkiaSharp: a web size (up to 1600 pixels) and a thumbnail (up to 600), with photo details such as location
removed. They are stored under `{clientId}/posts/` with random names. Both files count against the client's space;
a picture that would go over it is refused with a message saying how much is used. Uploads are limited to 20 a
minute per business. Removing a picture or deleting a post deletes the files.

**Public pages** (no script, like the rest of the site): `/posts` with 9 posts a page and "Newer posts" / "Older
posts" links, and `/posts/{address}`. Each page has a title, a description (the start of the text), a canonical
address, and the tags social sites read (title, description, cover picture). `/sitemap.xml` lists the home page,
the appointment page, and every published post; `/robots.txt` points to it and keeps search engines away from the
private appointment links. Pictures are served at `/media/posts/{id}/web` and `/thumb`, only for the site's own
published posts, and kept by browsers for a day. Drafts, other businesses' posts, and every post while the module is
off are "Not found".

**Admin pages.** Posts (the list, with the picture space used) and the editor, for the owner only, like services.
Branch managers do not see them. The preview is its own page on the admin address, drawn with the business's
stylesheet and pictures, never stored by the browser.

**A fix to earlier pages.** Blazor shows only one block of extra page-head tags, and the site's stylesheet block was
hiding the page's own: the home page lost its description, and the private appointment pages their "do not index"
tag. Pages now hand their head tags to the site frame, which writes both. Tests check it.

**Database.** `AddPosts`: the `posts` and `post_images` tables, both with row-level security per client, a unique
address per client, and pictures linked to their post's client in the database (another client's picture cannot be
attached). Two new client columns: `posts_enabled` and `post_storage_megabytes`. Saving a post checks it was not
changed in another window in the meantime.

**Settings** (`appsettings.json`, section `Posts`): `MaxImagesPerPost` (10), `StorageMegabytes` (200),
`UploadsPerMinute` (20). The 2 MB limit is fixed, as the plan says.

**Audit.** Switching the module ("Posts on, picture space 500 MB."), writing, saving, publishing, unpublishing,
deleting, and every picture change are recorded with the post's title.

**No packages added.**

### How it is checked
1,088 tests in total (up from 1,008 at the end of Phase 8).
- **Domain:** the text format, including hostile input (HTML, scripts, `javascript:` and `data:` links, unclosed
  bold); excerpts cut at a word; addresses from titles (symbols, numbering when taken, length); publishing,
  unpublishing, the fixed address once published; pictures: limit, cover, order, descriptions; the module switch and
  space limits.
- **Application:** owner only, module off refuses everything and keeps the posts; picture checks (over 2 MB, exactly
  2 MB, wrong type, fake extension, HTML renamed `.jpg`, unreadable picture, too many pictures, no space left); files
  stored per client and deleted when a save fails, a picture is removed, or a post is deleted; the upload limit per
  business; another client's post never found; the preview and dates on the business's clock; the public lists,
  paging, and the home page's latest posts.
- **Real PostgreSQL:** each client reads only its own posts and pictures; the database refuses a picture with another
  client's post; two saves at the same time do not overwrite each other; the space used; the demo posts, and older
  local databases catching up.
- **Pages over HTTP:** a published post on the home page, the Posts page, and its own page with its head tags; HTML in
  a post shown as text; drafts, another business's posts, and everything while the module is off "Not found"; paging;
  the sitemap and robots file; pictures per client; the owner's list, editor, and preview (also of a draft); branch
  managers and other businesses kept out; head tags on the home and private appointment pages.

### Not there yet
- **A look in a real browser by Claude.** The posts pages were styled for the three designs and are checked over
  HTTP, but Claude did not open the running app (yours was running). The checks are in `docs/test-cases.md` (P8b).
- **Picture space under racing uploads.** Two uploads at the same moment both check the space before either is
  saved, so the limit can be passed by one picture. The space is a fair-use limit, not a hard one; fine for now.
- **Unpublished pictures** may stay in a visitor's browser (or a CDN later) for up to a day after unpublishing; the
  post page itself disappears at once.
- **The super-admin export** (the zip from Phase 6) does not include posts.
- **No spam check** on posts (only the owner writes them) and no scheduled publishing.
- **The design preview** (super-admin) shows the client's real published posts on the home page, but no sample post
  when the client has none.

### Your to-do
1. Read the migration `..._AddPosts.cs` in `src/EllieAppointment.Migrations/Migrations/` (already applied to your
   local database).
2. Restart the app and go through the Phase 8b tests in `docs/test-cases.md`.
3. Tell Claude if the post cards or post page should look different in any design.

### Notes for later phases
- **Phase 9:** the security review should include the picture upload (content check, size, limit), the preview
  addresses, and the text format's link rules. `robots.txt` and `sitemap.xml` answer on client sites only.
- **Phase 10:** post pictures are cached a day per host, so a CDN must keep the host in its cache key. Back up the
  storage folder: it now holds post pictures too. The sitemap uses the client's own address, so custom domains will
  appear there once added.

### Commits
`caeb790` posts and post pictures in the domain, with a small text format · `972250a` posts tables with client
isolation, and the posts module per client · `65bfbde` super-admin switch for the posts module and its picture space
· `dbd9c93` posts handler with picture checks, picture space, and an upload limit · `ae65270` keep each site page's
own head tags next to the theme stylesheet · `432356a` public posts pages in all three designs, with picture serving
and a sitemap · `bda706f` owner's posts pages with pictures and a preview in the site's design · `db9d531` demo
clients have the posts module with two posts and a draft

## Phase 9: Hardening and quality

**Finished:** 2026-12-11, on `develop` (ticked once you have signed `docs/hardening-checklist.md`).

### In short
Nothing new for customers to click, but the app is now **safe enough to put real businesses on it**. Browsers get
strict security rules, sign-ins survive restarts, every address is checked to need the right permission, and logs
name the client without holding private details. Errors and missing pages are friendly. For the **Data Privacy Act**,
every client site has a privacy policy and terms of use, an owner can hand a customer their data or erase it, and the
super-admin can erase a cancelled client's data after 90 days. The busiest queries have indexes and the slot engine
was tested under load. **Backups** of the database, uploaded files, and keys can be made and restored, and that is
tested on every test run. Search engines now get a proper description of each branch, and the site works better with
a keyboard. The checklist for your review is `docs/hardening-checklist.md`.

### What you can do now
**1. Restart the app.** The migrations `AddCustomerErasure`, `AddClientDataErasure`, and `AddPerformanceIndexes` are
already applied to your local database.

**2. Review the checklist.** `docs/hardening-checklist.md` lists every protection with where to see it, and the
open items with who closes them. Sign it at the top when you are happy with it; that is Phase 9's definition of done.

**3. Privacy pages.** Every client site has `/privacy` and `/terms`, linked in the footer, with the business's own
name and contact details filled in. The drafts for the lawyer are in `docs/legal/`.

**4. A customer's data request.** As an owner: Customers > open a customer > **Download data** (everything held about
them, as a file) or **Erase details** (asks first). Erasing keeps the appointments without the name, email, and
mobile, so calendars and counts stay right, and deletes their messages and their customer record.

**5. Erasing a cancelled client.** The super-admin home lists cancelled clients whose 90 days have passed. On the
client's page, **Erase data** asks you to type the client's name. It deletes customers, appointments, staff,
services, branches, posts, branding, domains, accounts, and their files; it keeps the client's name, payments with
receipts, and the audit log. It cannot be undone.

**6. Make a backup and prove it restores.** With Docker running:
```
pwsh scripts/backup-local.ps1                # a backup of your local database, files, and keys in backups/
pwsh scripts/backup-local.ps1 -Action Check  # restores the newest one into a scratch copy, checks it, removes it
```
The `backups/` folder is git-ignored: it holds personal data and keys.

**7. Look at the search data.** Open a demo site, view the page source (Ctrl+U), and find
`application/ld+json`: one `LocalBusiness` per branch with its address, phone, email, and opening hours. Google's
Rich Results Test can read it once the site is online.

**8. Try the keyboard.** On a client site, press Tab once: "Skip to content" appears at the top left. Every link and
button shows a clear ring when reached with Tab.

### What exists in the app
**Browser rules (9.1).** Think of the security headers as a house rulebook handed to the browser with every page:
"only run scripts that came from this house and carry today's stamp", "never show this house inside someone else's
window", "always use the locked door (HTTPS) for a year". Concretely: a content security policy with a new random
stamp (nonce) for each request, frames only from the app itself, form posts only to the app, HSTS for a year (not for
subdomains, because a client's own domain may have other subdomains), and one cookie policy (HttpOnly, SameSite=Lax,
Secure outside Development). A test checks that every endpoint needs a permission or is on a reviewed public list, so
a new page cannot be open by accident.

**Keys that survive restarts.** The keys that sign sign-in cookies and emailed invite and reset links are kept on disk
(`DataProtection:KeysPath`, default `App_Data/keys`). Before, a restart signed everyone out and broke links already
emailed.

**Logs and errors (9.3).** Every log line carries the client ID, and private-link tokens are cut out of logged
addresses. Customer names, emails, and mobile numbers are not logged. A missing page shows "Page not found" in the
client's own design on a client site; an error shows a plain apology with no technical details; the admin areas catch
a crash in one part of the page without losing the whole screen.

**Privacy (9.2).** See items 3 to 5 above. Both requests and the erasure are in the audit log without the customer's
details. A cancelled client's data is kept 90 days (`Client.DataKeptAfterCancelledDays`), as the policy and contract
drafts say.

**Speed (9.4).** New indexes for the per-email request limit, the background jobs (running holds, appointments to
complete, unfinished requests), and the follow-ups list, with tests that PostgreSQL actually uses them. The slot
engine and the times page were tested with a busy month and many staff. Each client's sitemap and robots.txt are kept
for a minute, per client, and dropped as soon as anything changes for that client. Pages are not cached: each carries
the visitor's own form token, and the load test shows rendering each one is fast enough.

**Backups (9.5).** Four small scripts in `scripts/backup/`, run in the same `postgres:18-alpine` image on any server:
`backup.sh` (database, uploaded files, and keys in one dated folder with checksums), `prune.sh` (keeps 14 daily and
12 monthly), `restore.sh` (into a new database and empty folders, never overwriting, refusing a damaged backup), and
`restore-check.sh` (restores a scratch copy, compares it, removes it). A restore must also recreate the database's
two app roles, because the row-level security rules name them; the script does that. `docs/backups.md` is the
runbook, including the step-by-step restore after losing a server.

**Search engines and accessibility (9.6).** The home page's description is the start of the client's own hero text
(else "Make an appointment with ... online."), with a canonical address and the tags social sites read, using the hero
picture (or the logo). Each active branch is described as a schema.org `LocalBusiness`. The client's text in it is
escaped so it cannot break out of the data block. The details step is kept out of search results, like the code and
private-link pages. Every site page has a skip link and a visible keyboard focus ring in the link color, which the
palette already keeps readable on every surface.

**Small things.** The `.gitignore` rule `Backup*/` from the Visual Studio template now applies only to the repository
root (it was hiding `scripts/backup/`). The site cache lets concurrent requests share one render again; turning that
off earlier was based on a wrong diagnosis.

**No packages added.**

### How it is checked
1,164 tests in total (up from 1,088 at the end of Phase 8b).
- **Security:** the headers and cookie rules on pages, errors, and early refusals; every endpoint's permission; the
  keys kept across app restarts; client ID on log lines and no tokens in them.
- **Privacy:** downloading and erasing a customer (owner only, other clients' customers never reachable, appointments
  kept without details); erasing a cancelled client only after 90 days and only when cancelled, files deleted, payments
  and receipts kept; the policy pages on client sites only.
- **Speed:** the queries use their indexes; the times page under load; the sitemap cached per client and cleared by an
  admin change for that client only.
- **Backups (real PostgreSQL):** a database with the real migrations, two clients, appointments, files, and keys is
  backed up and restored; every table's row count, the row-level security rules, grants, constraints (including the
  double-booking one), indexes, files, and keys match, and the app login on the restored copy still sees one client
  only. A restore refuses an existing database, a non-empty folder, and a damaged backup; pruning keeps the right ones.
- **Search and accessibility:** the `LocalBusiness` data per branch (address, contact, hours, a business name with
  `</script>` in it); the home page's head tags; the details step's "do not index"; every public page has a language,
  a title, one main heading, the skip link, picture text, and unique element IDs.

### Not there yet
- **Backups are not scheduled.** There is no server yet: the daily backup, the weekly restore check, the encrypted
  copy off the server, and failure alerts are set up in Phase 10 (`docs/backups.md`, "Schedule").
- **A restore onto a new server** has not been done; only local and automated restores. Do one before the first real
  client.
- **The lawyer review** of `docs/legal/` is yours to arrange before the first real client.
- **The pipeline checks** (gitleaks, vulnerable packages) run only once the Azure DevOps project exists.
- **Admin areas** rely on MudBlazor's accessibility; they were not checked page by page.
- **No CAPTCHA** (Turnstile) on public forms; the honeypot, rate limits, and per-email limit are the spam protection.
- **A look in a real browser by Claude** at the skip link and focus ring was not done (your app was running). The
  checks are in `docs/test-cases.md` (P9).

### Your to-do
1. Read the three migrations in `src/EllieAppointment.Migrations/Migrations/` (already applied locally).
2. Review and sign `docs/hardening-checklist.md`.
3. Restart the app and go through the Phase 9 tests in `docs/test-cases.md`.
4. Send `docs/legal/` to a lawyer before the first real client.

### Notes for later phases
- **Phase 10:** add forwarded headers behind the proxy (rate limits must see the visitor's IP); keep `App_Data/keys`
  and the storage folder on Docker volumes; schedule `backup.sh` daily and `restore-check.sh` weekly with an encrypted
  off-site copy and alerts; do one full restore onto a fresh server; check HSTS once HTTPS is live; choose error
  tracking and uptime checks (10.6). A CDN must keep the host in its cache key.

### Commits
`3814682` browser security headers with a per-request script nonce, one cookie policy, and a year of HSTS · `0a8d560`
keep Data Protection keys on disk so restarts keep sign-ins and emailed links working · `3aa0596` every endpoint
requires a policy or is on the reviewed public list · `f638f63` client ID on log lines and no private-link tokens in
logs · `0814c7c` request summary lines go to the app's own logger · `87a945a` friendly error and not-found pages, and
an error boundary in the admin areas · `afc5354` the owner can download or erase a customer's data · `30747a0` the
super-admin can erase a cancelled client's data after 90 days · `8646a8e` privacy policy and terms of use on every
client site · `800d572` client contract, privacy policy, and terms drafts for lawyer review · `fc1d87a` indexes for
the per-email request limit, background jobs, and follow-ups · `f623c08` slot engine and times page under load ·
`a642457` cache each client's sitemap and robots.txt · `df60479` an admin change reliably clears the cached sitemap ·
`16824a4` concurrent requests for a cached site answer share one render · `e99cf94` backup and restore scripts,
tested on every run · `2b51f9a` schema.org LocalBusiness per branch, a canonical address, and shared-link tags ·
`5e7c7d9` a skip link and a visible keyboard focus ring
