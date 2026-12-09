# EllieAppointment

Multi-tenant appointment scheduling SaaS. **One deployed app and one PostgreSQL database serve many small businesses.**
Each client (a paying business) gets its own address (a default subdomain, later its own domain), its own data, and its own branding on one of 3 standard designs.
Customers (the clients' end users) make an appointment for a service with a staff member and a time slot, without creating an account. The business manages everything from an admin area. The product owner manages clients, subscriptions, and payments from a super-admin area.

> Niche: general (any small or medium appointment business, with one or more branches). Screens say "Appointment". English only.
> Full build plan: `docs/PLAN.md`. Read it before starting a new phase.

## Vocabulary
- **Client**: a paying business using the product. Property `ClientId` (database column `client_id`).
- **Branch**: a location of a client, with its own address, hours, closed days, blocked time, and staff. Every client has at least one.
- **Customer**: a person making an appointment with a client. Never log in in v1.
- **Appointment**: the reserved time slot. Used in code, database, and screens (not "Booking").
- **Staff**: a person who belongs to one branch, performs services, and has their own calendar. Not a user account in v1.
- **Owner**: the client's main admin user. **Branch manager**: an admin user limited to one or more branches. **Super-admin**: the product owner.

## Tech stack
- .NET 11, C#, ASP.NET Core, Blazor.
- Blazor render modes: **Static SSR** for the public appointment site and public posts (fast, SEO) with small interactive pieces where needed; **Interactive Server** for the client admin and super-admin.
- UI library: **MudBlazor** (MIT) for admin areas only. The public site uses custom CSS with design tokens (MudBlazor does not support static rendering).
- Data: EF Core (code first) + PostgreSQL. Shared database with `ClientId` on every client-owned table. Use `IDbContextFactory` in interactive components. Database tables and columns are snake_case (`client_id`) through EFCore.NamingConventions, so raw SQL needs no quoting; C# stays PascalCase.
- Multi-tenancy: public pages resolve the client from the request host through a Domains table (a client can have several hostnames). Owners and branch managers sign in at one central admin address and the client comes from the signed-in user; super-admin is on the same address. EF Core global query filters, plus PostgreSQL row-level security from Phase 1 (non-owner app role `{database}_app`, a separate system login `{database}_system` for controlled access by jobs, sign-in, and super-admin, separate migration role, client set on each connection). Databases are named `ellieappointment_{env}` (`_local`, `_dev`, `_prod`).
- Auth: ASP.NET Core Identity (client users, one business per email) + a separate super-admin area. TOTP 2FA required for owners, branch managers, and super-admin.
- Background work: `BackgroundService` in the web app (email outbox, reminders, auto-completion, cleanup).
- Email: Resend (free tier) behind `IEmailSender`, with a local fake for development. Basic sending from Phase 2, outbox from Phase 7. Stay on the free tier for now (100 a day): warn the super-admin at 80 emails in a day and send codes first. SMS is NOT in v1 (see Good to have in the plan).
- Images: SkiaSharp (MIT), from Phase 3.
- Files: `IFileStorage` abstraction, local disk first.
- Tests: xUnit, AwesomeAssertions (**not FluentAssertions**: v8+ is paid), NSubstitute, Testcontainers (real PostgreSQL), NetArchTest for architecture rules.
- Source control and CI/CD: Azure Repos + Azure Pipelines. Deploy with Docker. Hosting is decided in Phase 10 (leaning DigitalOcean Singapore).

## Product rules
- **No AI inside the app.** No runtime AI service or model, no AI-generated text. AI is a development aid only.
- **No paid libraries or apps.** No MediatR, MassTransit, AutoMapper, or FluentAssertions v8+. Ask before adding any package and check its licence.
- **Manual mapping** between domain objects, database entities, and API contracts. No mapping library.
- **Subscription billing is manual in v1.** Clients pay the owner directly, monthly from the day their 14-day trial ends (the last day of the month when that day does not exist). Price tiers depend on branch count; the super-admin sets a branch limit per client. The super-admin records payments (with a receipt attachment). Client status (Active, Suspended, Cancelled) controls access. `PaidUntil` plus grace days only flags a client as overdue; the super-admin decides whether to suspend. Suspended or cancelled: owners and branch managers cannot sign in and public pages show a friendly unavailable message. Never delete data for non-payment. Suspended clients' reminders continue without a cancel link; cancelled clients' reminders stop.
- **Three standard designs.** The super-admin picks one for each client and can switch it later, and sets the client's logo, colors, images, text, and contact details, with preview before saving. No custom CSS, per-client fonts or spacing, draft/publish, or design history. Clients do not edit their own design. The client contract covers branding approval and a handful of included revisions.
- **Optional modules per client**, switched on in super-admin (for example Posts).
- **Customers are guests.** No login. An emailed one-time code is verified first (slot held 10 minutes), then the appointment is confirmed instantly; there is no owner approval. A private tokenized link cancels or reschedules. Mobile number required, no SMS check.
- **v1 limits.** One customer per staff per slot, one service per appointment (tables ready for more).
- **Branches.** Customers choose a branch first (skipped when there is only one). Services belong to the client and are switched on per branch, with the same price and duration. One time zone per client. Staff belong to one branch, so a person entered at two branches counts as two people. Theme, posts, subscription, and payments are per client.
- **Branch managers** handle their branches' appointments, staff, hours, appointment rules, blocked time, and follow-ups. The owner manages services, prices, branches, and accounts, and creates or removes managers (super-admin can help). "New appointment" emails go to the branch's managers, or to the owner if the branch has none.
- **Blocked time** cannot be saved over existing appointments; the owner or branch manager reschedules or cancels them first, and the email suggests new times.
- **Appointment rules** are set per branch by the owner or that branch's manager. The owner can apply a closed day to all branches.
- **Client home page.** One page: hero, about, services, branches, contacts, an appointment button, and Posts when switched on.
- **Contact form.** The visitor picks a branch; the inquiry joins follow-ups and is emailed to the branch's managers, else the owner. Same spam protection, privacy notice, and 12-month retention as unfinished requests.
- **Past appointments** are marked Completed automatically a day after they end; staff can correct them.

## Architecture rules
- **Modular monolith.** One runnable app (`EllieAppointment.Web`). No microservices, no separate API host in v1.
- Solution `EllieAppointment.sln` at the repo root, with `src/` and `tests/`:
  - `src/EllieAppointment.Domain`: entities, value objects, the slot engine. No framework dependencies.
  - `src/EllieAppointment.Application`: use cases (plain handler classes), validation, interfaces (`IEmailSender`, `IClock`, `IFileStorage`, ...).
  - `src/EllieAppointment.Infrastructure`: EF Core `DbContext`, email, storage, background jobs.
  - `src/EllieAppointment.Migrations`: EF Core migrations.
  - `src/EllieAppointment.Api`: a class library with endpoints and request/response contracts, hosted inside Web through `app.MapEllieApi()`. It can become its own host with a small host project later. API-key auth is in the backlog.
  - `src/EllieAppointment.Web`: the single runnable Blazor app, middleware, theming.
  - `tests/EllieAppointment.{Domain,Application,Infrastructure,Api,Web,Architecture}.Tests`.
- Handlers must not use `HttpContext` or UI types. Request and response types are explicit records. Normal failures return result objects, not exceptions. Validation lives in Application.
- The current client comes from `IClientContext` (resolved from the host on public pages and from the signed-in user in the admin area).
- Branch access is enforced in the Application layer: a branch manager reads and changes only their own branches' data, including customers and reports. Row-level security separates clients, not branches, so every branch-scoped use case needs an access test.
- Business logic lives in Domain/Application, never in Blazor components or endpoints.
- Use `IClock` / `TimeProvider` everywhere. Never call `DateTime.Now` or `DateTime.UtcNow` directly.
- Architecture tests (NetArchTest) enforce the project dependency direction.

## Hard rules (do not break)
1. **Client isolation.** Every client-owned entity has `ClientId`. Global query filters are mandatory, and row-level security backs them up. Any new entity gets an isolation test.
2. **Time.** Store all instants in UTC. Each client has an IANA time zone. Convert only at the edges.
3. **No double-booking.** Enforced in the database (a PostgreSQL exclusion constraint per staff member on `staff_id` + time range including buffers, covering unexpired code holds), not only in app code. Every change to appointment logic needs a concurrency test.
4. **Caches** must include the client ID in the key.
5. **File storage** is namespaced per client: `/{clientId}/...`. Uploads: check content type by content, enforce size limits, random file names, store outside the web root.
6. **Secrets** never go in the repo. User-secrets locally, environment variables or a vault in production. Run gitleaks.
7. Validate all input server-side. Parameterized queries only.
8. Don't log customer personal data in plain logs.
9. Receipts and other private files are served only through authorized endpoints.
10. Raw HTML from clients or customers is never accepted or rendered.

## Security checklist (track in Phase 9, apply from Phase 1)
Identity with lockout, TOTP 2FA for admins, anti-forgery, CSP and HSTS, rate limiting, persisted Data Protection keys, hashed tokens for private links and hashed one-time codes with attempt limits, `dotnet list package --vulnerable` in CI, audit log of admin actions, OWASP ASVS as the review guide, Philippine Data Privacy Act notice where personal data is collected.

## Commands
```
pwsh scripts/dev-setup.ps1       # once per clone, safe to repeat: tools, database logins, database, migrations
dotnet build
dotnet test                      # integration tests need Docker running
dotnet run --project src/EllieAppointment.Web
docker compose up -d db          # local PostgreSQL on localhost:5433
dotnet ef migrations add <Name> --project src/EllieAppointment.Migrations --startup-project src/EllieAppointment.Web
dotnet ef database update --project src/EllieAppointment.Migrations --startup-project src/EllieAppointment.Web
```
Local clients: use `*.localhost` (for example `demo1.localhost:5000`), and `admin.localhost` for the admin area. No hosts-file edits needed.

## Conventions
- C# nullable reference types on. Warnings as errors in CI.
- Small, focused classes, SOLID, prefer explicit over clever. Use current C# features where they make code clearer.
- Naming: `PascalCase` types and methods, `_camelCase` private fields, `Async` suffix on async methods.
- **Razor code-behind.** A component's `.razor` file holds markup and page directives only (`@page`, `@layout`, `@attribute`, `@rendermode`, `@inherits`, and the `@using` lines the markup needs). All C# goes in a `.razor.cs` partial class next to it: fields, parameters, services as `[Inject]` properties, lifecycle methods, and handlers. Short lambdas in markup that only pass arguments are fine. A component with no markup is a plain C# class. `RazorCodeBehindTests` fails on `@code`, `@functions`, or `@inject` in a `.razor` file.
- Migrations: one per feature slice. **Claude applies every migration it creates to the local database** (`dotnet ef database update`, which also applies any earlier pending ones) before saying the work is done; the developer never runs them by hand and reviews them in the diff. Never edit a committed migration: add a new one. A migration that is applied locally but not yet committed may be redone: roll the local database back to the previous migration, remove it, and add it again. The dev and production databases get migrations only through the pipeline.

### Comments
- No obvious comments. Never restate what a readable line already says (no `// first name` above `FirstName`).
- Put a short XML doc or summary at the top of a class or method **only when it adds information**: purpose, invariants, why it exists, non-obvious behavior, concurrency or time zone assumptions.
- Inside a method, comment only the non-obvious *why*. No commented-out code and no TODO noise.
- The aim is that a future reader (human or AI) gets the intent and constraints quickly.

### Git, branches, commits
- Branches: `develop` (deploys to dev) and `main` (deploys to prod). No pull requests: sole developer. Push to `develop`; promote with `git merge --ff-only` into `main`.
- **Distinct commits per logical change.** Group changes that belong together (code plus its tests) into one commit. Each commit builds and passes tests. Do not make one giant commit per phase. Use conventional messages (`feat:`, `fix:`, `test:`, `refactor:`, `chore:`, `docs:`).
- Azure Pipelines: build and test on every push. Deploy-dev only from `develop`, deploy-prod only from `main`, both gated on passing tests. Optional approval check on prod. Run migrations in the pipeline before the new app version starts.

## How we work (Claude + developer)
1. Start each session by reading this file, `docs/PLAN.md`, and the Status section below.
2. Work on **one phase at a time**, in larger steps where risk is low and small ones for client isolation, booking logic, and other risky parts. Propose the approach before large changes.
3. Write tests first (or alongside) for domain logic. Run `dotnet build` and `dotnet test` before saying a task is done.
4. After each slice: summarize what changed, what was tested, and what is not covered.
5. Ask before adding a NuGet package, changing the schema in a breaking way, or changing a hard rule.
6. Update the Status section and tick the checklist in `docs/PLAN.md` when a slice is done.
7. **After finishing a phase, add its section to `docs/phase-output.md`**, written for the developer in plain language: what the app can do now and how to try it, what exists under the hood, how it is tested, what is not there yet, notes for later phases, and the phase's commits. Follow the format of the existing sections.
8. If the developer must do something (create an account, set a secret, deploy), say so explicitly with steps.
9. Don't change `CLAUDE.md` rules or `docs/PLAN.md` scope without the developer saying so.
10. In planning discussions, update `CLAUDE.md`, `docs/PLAN.md`, and `docs/EllieAppointment-Build-Plan.docx` after the developer answers questions, without asking first. Don't treat anything merely mentioned in discussion as wanted in the plan unless the developer explicitly says so; if unsure, ask whether to add it.

## Out of scope for v1
Online deposits and payments, automated subscription billing, SMS, Google Calendar sync, staff logins, customer accounts, client self-service design, group appointments, API-key sign-in, public API for third parties, mobile app. See `docs/PLAN.md` backlog.

## Open decisions
See the "Open decisions" section in `docs/PLAN.md`. Do not assume an answer for those without asking.

## Status
- [ ] Phase 0: Setup. Code, tests, and pipeline file done 2026-12-02 on `develop`; not ticked until the first Azure Pipelines run is green (the Azure DevOps project does not exist yet).
- [x] Phase 1: Client foundation, done 2026-12-02 on `develop`.
- [x] Phase 2: Authentication, admin shell, and client billing, done 2026-12-02 on `develop`.
- [x] Phase 3: Services and staff, done 2026-12-07 on `develop`.
- [x] Phase 4: Availability and the slot engine, done 2026-12-07 on `develop`.
- [x] Phase 5: Public guest appointment flow, done 2026-12-08 on `develop`.
- [x] Phase 6: Appointment management, follow-up, and customers, done 2026-12-08 on `develop`.
- [x] Phase 7: Notifications and background worker, done 2026-12-08 on `develop`.
- [x] Phase 8: Three designs and client branding, done 2026-12-08 on `develop`.
- [x] Phase 8b: Client posts, done 2026-12-09 on `develop`.
- Current phase: 9 (next)
- Last updated: 2026-12-09
- Notes / decisions: planning decisions settled 2026-11-30, including multiple branches, branch managers, home page, and contact form (see `docs/PLAN.md`). Subscription price and hosting are still open.
- 2026-12-02: database names are snake_case (EFCore.NamingConventions). `dotnet test` runs xUnit v3 on Microsoft.Testing.Platform (`global.json`), which fails a test project that runs zero tests (exit code 8). The local database uses port 5433.
- 2026-12-02 (Phase 1): three connection strings: `Migrations` (owner, `dotnet ef` only), `App` (`{database}_app`), `System` (`{database}_system`). Migrations create the two roles without a login; setup gives them passwords. Every new table's migration calls `migrationBuilder.EnableClientIsolation("table")` (a test fails otherwise), and every client-owned entity derives from `ClientOwnedEntity`. One-client data goes through `IDbContextFactory<AppDbContext>` (scoped); cross-client work through `ISystemDbContextFactory`, whose users are listed in `SystemDataAccessTests`. The root domain shows the product page. Demo clients `demo1`/`demo2` are seeded at startup in Development only (`DemoData:Seed`). The app refuses to start if `App` or `System` uses a role that can get around row-level security. Phase 2 must put `UseClientResolution()` after authentication and issue the `ellie:client_id` claim.
- 2026-12-02 (Phase 2): normal failures return `Domain.Result` (`Result.Success`, `Result.Failure(...)`, `Result.Of(value)`). Application handlers are registered in Web (`AddApplicationHandlers`), because Application has no DI package. Every admin action calls `IAuditLog.RecordAsync` after it succeeds; the audit table is append-only. Branch-scoped use cases ask `BranchAccess` (owner: all branches, manager: assigned ones); owner-only handlers call `BranchAccess.RequireOwnerAsync`. Identity, super-admin stores, payments, and the audit log use system access (listed in `SystemDataAccessTests`); a client's own screens use `IDbContextFactory<AppDbContext>`. A table without a client column, or one the app role must not read, uses `EnableSystemOnlyAccess`. Private files go through `IFileStorage` (`Storage:Root`). Invite links need `Hosting:AdminUrl`. Background jobs stop with `Jobs:Enabled = false`. Billing decisions: trial ends 14 days after start and is the billing day; overdue only flags, the super-admin suspends. Phase 10 must persist Data Protection keys and add forwarded headers (the sign-in rate limit uses the client IP). Phases 5 and 6 must block deactivating a branch with future appointments (`ClientBranches`).
- 2026-12-07 (Phase 3): one client's services, staff, and their links load and save together as the `ServiceCatalog` aggregate through `ICatalogStore.UpdateAsync` (like `ClientBranches`); it enforces the optional staff limit (`Client.StaffLimit`, set by the super-admin) and decides bookability (service active, switched on at the branch, branch active, and an active staff member of that branch performs it). Link tables use composite foreign keys `(client_id, ...)` to alternate keys `(client_id, id)`, so the database refuses cross-client links; the same key means EF Core refuses changing `ClientId` on a branch, service, or staff row. Services are owner-only; staff follow `BranchAccess`. Staff photos: SkiaSharp (plus `SkiaSharp.NativeAssets.Linux.NoDependencies` for Docker) makes a 512 px square JPEG with metadata dropped, stored through `IFileStorage` under `{clientId}/staff/`, served at `/media/staff/{id}` for the current client only (the admin user's client, or the site's host). `FileTypes` detects WebP; receipts list their allowed types explicitly. Not done in Phase 3 (no appointments yet): 3.6, blocking deactivating or moving a staff member with future appointments; Phase 5 must add it to `ServiceCatalog.DeactivateStaff` and `MoveStaff`, like the branch check.
- 2026-12-07 (Phase 4): one client's hours, rules, closed days, special hours, blocked time, and staff time off load and save together as the `ClientSchedule` aggregate through `IScheduleStore.UpdateAsync`; it loads only entries that have not ended (dated ones from yesterday on). `SlotCalculator` (Domain) is pure and works in UTC instants; `SlotFinder` (Application) checks bookability and qualified staff and builds its input. Decisions: buffers are working time (appointment plus buffers must fit in one free stretch, and Phase 5's exclusion constraint must use the same range); start times step by the slot interval from local midnight; staff without own hours work whenever the branch is open, and own hours are cut to the branch's; a closed day wins over special hours; new branches have no hours; a skipped DST time moves forward by the jump and a repeated time means the first one, so the repeated hour is offered once. Closed days and special hours are dates; blocked time and time off are UTC instants entered on the client's clock. Phase 5 must fill `StaffCalendar.Busy` with appointments and unexpired code holds (with buffers), use `IStaffAssigner` for "Any available", and add the 3.6 future-appointment checks. Phase 6 must refuse blocked time and time off over appointments and use `CancellationCutoffHours` (6.5).
- 2026-12-08 (Phase 5): appointments are written only through `IAppointmentStore` (`AddHoldAsync`, `UpdateAsync`, `EnterCodeAsync`): it marks expired holds Expired before each insert (the exclusion constraint cannot see the clock), takes a per-staff advisory lock (racing inserts otherwise deadlock), and `AddHoldAsync` returns `HoldOutcome.SlotTaken` for a lost race. `UpdateAsync` locks the row but does not catch the constraint, so a Phase 6 change of time must turn the refusal into a result the same way. The constraint (`btree_gist`) covers Unverified, Confirmed, Completed, and NoShow over `blocked_start_utc`/`blocked_end_utc` (appointment plus buffers). Codes are 6 digits hashed with the appointment ID: 5 wrong tries release the time, at most 3 sends a minute apart, 5 requests per email an hour (`Appointments:HoldMinutes`, `Appointments:MaxRequestsPerEmailPerHour`). Manage tokens are random, stored hashed, valid until 7 days after the appointment ends, and work only on their client's site. Customers are created only when the code proves the email. A time lost before holding, and contact-form messages, are kept as inquiries (`InquiryKind`). Public pages are static (no script) under `/appointment`, `/confirm`, `/my-appointment` (`SiteAreas`), answer only on a client's site, and load the site once per request through `CurrentSite`; the client home page is `ClientHome`. `RateLimits` limits client-site form posts per IP (`RateLimits:SiteFormPostsPerMinute`, 10) next to sign-in. 3.6 is done: staff and branches with upcoming appointments cannot be deactivated or moved. Cloudflare Turnstile (optional in 5.7) is not added. Phase 6: reschedule and reassign must go through the store and need concurrency tests; 6.5 uses the branch's `CancellationCutoffHours`. Phase 7: move `AppointmentEmails` and `ContactHandler` emails into the outbox, codes first.
- 2026-12-08 (Phase 6): decisions: a manual appointment needs the customer's email and mobile; times the business enters or moves must be inside working hours, without the customer rules (any minute, earlier today included). Business-made appointments go through `IAppointmentStore.AddBookedAsync`, every change of time or staff through `ChangeTimeAsync` (staff turn, then row lock; a refusal becomes `IAppointmentStore.TimeTaken`), checked first with `SlotFinder.FreeStaffAtAsync` (business) or `ChooseAsync` with `OwnBooking` (customer moving their own). Customers change or cancel online until the branch's `CancellationCutoffHours`, same staff member only. `AppointmentConflicts` refuses blocked time, closed days, and time off over confirmed appointments and unexpired holds (checked just before saving, not in one transaction with inserts). Audit summaries name the service, time, staff, and branch, never the customer. Follow-ups filter on the date received; the CSV and the super-admin zip export are audited. `RetentionJob` (a `PeriodicJob`, every 6 hours) deletes Unverified/Expired appointments and inquiries older than `Retention:UnfinishedRequestMonths` (12) through system access; the privacy notice's "12 months" is fixed text. Phase 7: move the new emails into the outbox and add auto-completion as a `PeriodicJob`.
- 2026-12-08 (Phase 7): every email is queued with `IEmailOutbox.QueueAsync(message, EmailKind, ..., sendBefore)`; only `OutboxDispatcher` uses `IEmailSender` (architecture test). The `email_outbox` table is system-only (`OutboxStore`), content is wiped when an email finishes (check constraint), the outbox ID is Resend's idempotency key, retries wait 1 minute to 12 hours (8 tries), and finished rows go after 30 days (`RetentionJob`). `EmailOutboxJob` wakes on `OutboxSignal` and polls every 30 seconds; HTTP tests send inline (`InlineOutboxSignal`). Codes, account links, and the daily warning go first; the super-admins are warned once per UTC day at `Email:DailyWarningAt` (80). Customer emails pass the business name as `senderName` (From stays the product's address). `AppointmentUpkeepJob` (every 5 minutes) expires holds and completes appointments a day after they end across clients (`AppointmentUpkeepStore`, system access), then runs `AppointmentNoticesHandler` per client in a scope initialized as that client: reminders `Reminders:HoursBefore` (24) before, skipped when confirmed or moved inside that period, with their own link (`reminder_token_hash`), none for cancelled clients and no link for suspended ones; and a "not completed" email when a hold runs out without the code (latest request per email, active clients). Each is recorded on the appointment before queueing (at most once).
- 2026-12-08 (Phase 8): a client's look is the `ClientTheme` (one row per client in `client_themes`, read-only for the app role; saved only by the super-admin through `ClientAdministrationStore`); a client without a row shows `ClientTheme.Default` (Fresh). Designs are `SiteDesign` Fresh, Bold, Elegant, chosen by `data-layout` on `.site` in `wwwroot/site.css`; system fonts only. Only text on background below 4.5:1 is refused; `ThemePalette` derives links, button text, edges, and soft colors so faint brand colors stay usable (a test checks 2,000 random palettes). Colors reach the page as `--site-color-*` variables from `/theme/theme.css` (not `/theme.css`), pictures from `/theme/{logo|hero|about}`, client host only, versioned by `UpdatedUtc` and cached a year. The business name on the site is `Client.Name`. Every public page goes inside `SiteFrame` and uses the CSS variables, never fixed colors. Pictures are checked by content, resized (`IImageProcessor.FitWithin`: logo PNG 800x300, hero JPEG 2400x1600, about JPEG 1600x1600, 8 MB max), and stored under `{clientId}/branding/` only on save. Preview drafts live in `BrandingPreviews` (memory cache, key with the client ID and a random token, 30 minutes sliding) and render at `/super/clients/{id}/preview/{token}` (SuperAdmin policy, `no-store`) in a scope initialized as the client. Demo data: demo1 Elegant, demo2 Fresh (two branches), demo3 Bold. Phase 8b: style posts in all three designs.
- 2026-12-09 (Phase 8b): posts are owner-only (like services) and refused while `Client.PostsEnabled` is off (`PostsHandler`); the super-admin sets the module and an optional picture space (`Client.PostStorageMegabytes`, else `Posts:StorageMegabytes`, 200) on the client page. Post text is our own small format (`PostText`: paragraphs, `## `, `- `/`* ` lists, `**bold**`, `*italic*`, `[text](https://...)` and bare links), parsed into blocks and rendered by Razor components (`PostBody`, `PostInlines`), never as HTML; links are http(s) only, with `rel="nofollow noopener noreferrer"`. A slug follows the title until the post is first published, then stays. `posts.updated_utc` is a concurrency token. Pictures: JPG, PNG, or WebP checked by content, at most 2 MB as uploaded, `Posts:MaxImagesPerPost` (10), re-encoded as JPEG (web 1600, thumb 600) under `{clientId}/posts/` and counted against the space; `UploadThrottle` limits uploads per client (`Posts:UploadsPerMinute`, 20), because uploads arrive over the circuit, not as HTTP posts. The first picture is the cover. Public pages `/posts` (9 a page) and `/posts/{slug}`; pictures at `/media/posts/{id}/{web|thumb}` (published only on the site, cached a day; drafts too on the admin address for the owner's own client); `/sitemap.xml` and `/robots.txt` on client sites. Blazor shows only the last `HeadContent`, so site pages pass their head tags through `SiteFrame`'s `Head` slot. The owner's preview is `/admin/posts/{id}/preview` (Owner policy, `no-store`), with the site's stylesheet and pictures at `/admin/posts/look/...`. Demo clients have the module on with two posts and a draft.
