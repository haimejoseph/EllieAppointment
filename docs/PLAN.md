# EllieAppointment: Technical Build Plan

A step-by-step plan for building a multi-tenant appointment scheduling app with Claude.
Each phase is a vertical slice: build it, test it, commit it, then move on.

**Principle:** build the risky logic first (client isolation, availability, double-booking), the pretty parts later.
**Rule:** a phase is only "done" when its Definition of Done is met and the tests pass.

---

## Vocabulary
- **Client**: a paying business. Property `ClientId`, database column `client_id` (renamed from the earlier "Tenant").
- **Branch**: a location of a client, with its own address, hours, and staff. Column `BranchId`.
- **Appointment**: a time slot a customer reserves with a staff member for a service. Used in code, database, and screens.
- **Customer**: an end user who makes appointments with a client. No login.
- **Staff**: a person who belongs to one branch, performs services, and has their own calendar.
- **Owner**: the client's main admin user. **Branch manager**: an admin user limited to one or more branches. **Super-admin**: you, the product owner.

## Scope decisions
- **One app, one database.** A single deployment serves all clients. Client-owned tables carry `ClientId`. A client's address (subdomain or custom domain) only tells the app which client the request is for.
- **No AI inside the app.** No runtime AI service or model, no AI-generated text. All behavior is deterministic code. AI is only a development aid.
- **No paid libraries or apps.** Avoid MediatR, MassTransit, AutoMapper, and FluentAssertions v8+. Check the licence of every package. Manual object mapping.
- **Subscription product, billed manually in v1.** Clients pay you directly (bank transfer, GCash, etc.). You record payments in the super-admin area. Access is controlled by status; `PaidUntil` plus grace days only flags a client as overdue, and you decide whether to suspend. New clients get a 14-day free trial, set through `PaidUntil`. Billing is monthly from the day the trial ends (the last day of the month when that day does not exist). Price tiers depend on branch count, with a branch limit per client set by you; the tiers and amounts are not decided yet. Automated billing later: a provider webhook (HitPay, PayMongo, or Xendit) that only updates `PaidUntil`.
- **Suspended and cancelled clients.** Owners and branch managers cannot sign in, and the public site (including private manage links) shows a friendly unavailable message. Data is never deleted for non-payment; a cancelled client's data is kept until you delete it. Reminders for existing appointments continue for suspended clients, without a cancel link, and stop for cancelled clients.
- **Three standard designs, owner-managed.** Every client uses one of 3 designs, picked by you in super-admin and switchable later. Per client you set the logo, colors, images, text, and contact details, with preview before saving. No custom CSS, per-client fonts or spacing, draft/publish, or design history. The client contract covers branding approval and a set number of included revisions.
- **Optional modules per client.** Client posts (Phase 8b) is switched on per client in super-admin.
- **Guest appointments.** Customers need no account. They enter an emailed one-time code before the appointment is created. The slot is held for 10 minutes while the code is pending. The confirmation email carries a private link to cancel or reschedule. A mobile number is required and stored, with no SMS check.
- **Instant confirmation.** There is no owner approval step. Open time is available; owners and branch managers block unavailable time.
- **v1 limits.** One customer per staff member per slot, one service per appointment (tables ready for more).
- **Multiple branches.** A client has one or more branches, each with its own address, opening hours, closed days, blocked time, and staff. Customers choose a branch first (skipped when there is only one); a direct link per branch preselects it. Staff belong to one branch, so a person entered at two branches counts as two people. Services are shared across the client and switched on per branch, with the same price and duration. One time zone per client. Theme, posts, subscription, and payments stay per client.
- **Branch managers.** A manager looks after one or more branches: their appointments, staff, hours, appointment rules, blocked time, and follow-ups, and sees only their customers and reports. The owner manages services, prices, branches, and accounts, and creates or removes managers (super-admin can help). A manager email belongs to one business.
- **General niche, English only.** Screens say "Appointment". Defaults are `Asia/Manila` and PHP, stored per client.
- **Staff calendars.** Each branch has its own staff, with the services each one performs. Customers pick a staff member or "Any available."
- **Client home page.** One page: hero, about, services, branches, contacts, a "Make an appointment" button, and Posts when switched on.
- **Contact form.** On the home page. The visitor picks a branch; the inquiry joins follow-ups and is emailed to that branch's managers, else the owner.
- **Past appointments** are marked Completed automatically a day after they end; staff can correct them.
- **Client's own domain.** A client can use `user1dentist.com` instead of `name.yourapp.com`. Same single deployment. Resolved through a Domains table.
- **Email in v1, SMS later** (see Good to have).

## Technical decisions
- **Stack:** .NET 11, Blazor, EF Core code first, PostgreSQL. Confirm package versions in Phase 0.
- **Database naming:** snake_case tables and columns (`client_id`, `staff_id`) through EFCore.NamingConventions (Apache-2.0), so the raw SQL for row-level security and exclusion constraints needs no quoting. C# keeps PascalCase (`ClientId`).
- **Render modes:** Static SSR for the public site (fast, SEO); Interactive Server for client admin and super-admin. Use `IDbContextFactory` in interactive components.
- **UI:** MudBlazor (MIT) for admin only. The public site uses custom CSS with design tokens.
- **Solution layout** (`EllieAppointment.sln`, `src/` and `tests/`): `Domain`, `Application`, `Infrastructure`, `Migrations`, `Api` (class library hosted inside Web via `app.MapEllieApi()`), `Web` (the one runnable app). Test projects: `Domain.Tests`, `Application.Tests`, `Infrastructure.Tests` (Testcontainers), `Api.Tests`, `Web.Tests`, `Architecture.Tests` (NetArchTest).
- **Why an Api library inside Web:** one deployment and simple hosting now. It can become a separate host with a small host project when other apps need it (calendar sync, SMS webhook, partner integrations). API-key sign-in is in the backlog; v1 has only the health endpoint and endpoints the app's own pages need.
- **Isolation:** EF Core global query filters, plus PostgreSQL row-level security from Phase 1. The app uses two database logins that neither own the tables nor bypass row-level security: `{database}_app`, limited to the current client, and `{database}_system`, a separate login that sees every client. Only explicit system access uses the system login (finding the client for a hostname, sign-in, super-admin, background jobs), and an architecture test lists where. Migrations use the owner role. The current client is set on each database connection (and reset safely with pooling).
- **Addresses:** public pages find the client from the request host. The product domain itself shows the product page (the marketing page in 10.7). Owners and branch managers sign in at one central address (`admin.yourapp.com`, `/admin`), where the client comes from the signed-in user. Super-admin (`/super`) is on the same central address. One owner email belongs to one business.
- **Sign-in:** authenticator-app 2FA is required for owners, branch managers, and super-admin.
- **Email:** Resend (free tier: 100 per day, 3,000 per month at time of writing) behind `IEmailSender`, with a local fake for development. Allow about 4 emails per appointment. Stay on the free tier for now: warn the super-admin at 80 emails in a day and send codes ahead of other emails. Once the daily limit is used up, customers cannot receive codes. Ask before moving to a paid plan.
- **Images:** SkiaSharp (MIT), added in Phase 3.
- **Phase 2 packages:** Microsoft.AspNetCore.Identity.EntityFrameworkCore (MIT), MudBlazor (MIT), QRCoder (MIT, the QR code for authenticator setup). Resend is called over plain HTTP, without its SDK.
- **Environments:** the dev environment runs on the production server as a separate app and database. Databases are named `ellieappointment_{env}` (`ellieappointment_local`, `ellieappointment_dev`, `ellieappointment_prod`), each with its own logins, so one environment cannot open another's data.
- **Handlers:** plain classes, no HttpContext or UI types, result objects for normal failures, validation in Application.
- **Test libraries:** xUnit, AwesomeAssertions, NSubstitute, Testcontainers.
- **Comments:** no obvious comments; XML docs only where they add information; comments explain why; no commented-out code.
- **Razor components:** markup in the `.razor` file, all C# in a `.razor.cs` code-behind partial class (services through `[Inject]`). An architecture test enforces it.
- **Git and CI/CD:** Azure Repos and Azure Pipelines (free tier: 5 users, 1,800 build minutes per month). Branches `develop` (dev environment) and `main` (production). No pull requests. Distinct commits per logical change, each building and passing tests, conventional messages. Push to `develop`, then `git merge --ff-only` into `main`.
- **Migrations:** one per feature slice. Claude applies each migration it creates to the local database (together with any earlier pending ones) before reporting the work as done, so the developer never runs migrations by hand; the developer reviews them in the diff. Committed migrations are never edited. The dev and production databases are migrated only by the pipeline.
- **Pipeline stages:** build and test on every push; deploy-dev only on `develop`; deploy-prod only on `main`; both gated on tests; optional approval on prod; migrations run before the new version starts.
- **Hosting:** decided in Phase 10 and independent of development. Run in Docker so providers are swappable. Notes so far: Hostinger shared and cloud plans cannot run it (its VPS with Ubuntu can); Contabo is cheapest but has poor reviews; DigitalOcean Singapore is the leading option (about $24 for a 4 GB droplet, managed PostgreSQL from about $15, backups 20-30% of the droplet price); AWS Lightsail is similar; Oracle free tier is unsuitable for production.

## How each working session goes

1. Open the project in Claude. Claude reads `CLAUDE.md` and this plan.
2. State the work: "We're on Phase 4."
3. Claude proposes an approach in a few lines. You approve or adjust.
4. Claude writes tests and code, runs `dotnet build` and `dotnet test`, and reports.
5. You review the diff and try it in the browser.
6. Distinct commits per logical change. Claude updates the Status section in `CLAUDE.md` and ticks the checklist here.

Tips:
- Work one phase at a time, in larger steps where risk is low and small ones for client isolation and appointment logic.
- Ask Claude to explain tradeoffs before big decisions (schema, packages).
- For domain logic (availability, time zones), insist on tests first.
- You review and supervise, since you know what good code looks like.

---

## Open decisions
- **Subscription price and tiers** (amounts and branch counts): decide before onboarding the first client.
- **Hosting provider:** decide in Phase 10.

---

## Before you start (your tasks, not Claude's)
- [ ] Create a Resend account before Phase 2.
- [ ] Buy the product domain before Phase 5. Emailing real customers needs a verified sending domain (check current Resend requirements).
- [x] Install: .NET 11 SDK, Docker Desktop, Git, an IDE (Visual Studio, Rider, or VS Code).
- [ ] Create the Azure DevOps project and a private Azure Repos repository.

---

## Phase 0: Setup and skeleton
**Goal:** an empty but properly structured solution that builds, tests, and runs in the pipeline.

- 0.1 Create `EllieAppointment.sln` with the projects from `CLAUDE.md` (Domain, Application, Infrastructure, Migrations, Api, Web, and the test projects).
- 0.2 `docker-compose.yml` with PostgreSQL for local development.
- 0.3 EF Core `AppDbContext`, connection string via user-secrets, first empty migration.
- 0.4 Logging (Serilog), health check endpoint, `.editorconfig`, nullable on, warnings as errors, comment rules in the analyzer settings where possible.
- 0.5 Azure Pipelines: build and test on every push. Branches `develop` and `main`.
- 0.6 Architecture tests (NetArchTest) enforcing the project dependency direction. `app.MapEllieApi()` wired with one health endpoint.

**Test as we go:** `dotnet build` and `dotnet test` pass, the app runs, `/health` returns OK, the pipeline is green.
**Definition of done:** a fresh clone starts with three commands.

## Phase 1: Client foundation (the most important phase)
**Goal:** the app knows which client each request belongs to, and data can never leak between clients.

- 1.1 `Client` entity (Id, Name, TimeZone, Currency, status fields placeholder, created date).
- 1.2 `ClientDomain` table: hostname to client, many hostnames per client, a verified flag, a primary flag. The default `slug.yourapp.com` is one row.
- 1.3 Client resolution middleware from the host for public pages (`demo1.localhost` resolves to client `demo1`). The central admin address (`admin.localhost` locally) is recognized and is not tied to a host client. Any other unknown host returns a 404 page.
- 1.4 `IClientContext` available through DI: set from the host on public pages and from the signed-in user in the admin area, including Interactive Server circuits.
- 1.5 Base entity with `ClientId`, EF Core **global query filters**, and automatic `ClientId` assignment on save.
- 1.6 PostgreSQL row-level security: policies on every client-owned table, separate app and migration roles, the client set on each database connection, and controlled access for background jobs, sign-in, and super-admin.
- 1.7 `Branch` entity (client, name, URL slug, address, contact details, active flag). Every client has at least one branch.
- 1.8 Seed two demo clients (`demo1` with one branch, `demo2` with two), in Development only and never through migrations.

**Test as we go:**
- Unit tests for host parsing and resolution.
- Integration tests (real Postgres through Testcontainers, connecting with the app role): data saved under client A is invisible to client B, even with filters bypassed (RLS); saving without a client fails; a reused pooled connection does not keep the previous client; `Branch` has its own isolation test.
- Manual: open `demo1.localhost` and `demo2.localhost` and see different client names.
**Definition of done:** isolation tests exist and pass. This suite grows with every new entity.

## Phase 2: Authentication, admin shell, and client billing
**Goal:** business owners and branch managers can log in to their admin area; you can manage clients, subscription status, and payments.

- 2.0 Basic email sending: `IEmailSender` with a Resend implementation and a local fake. The outbox and retries come in Phase 7.
- 2.1 ASP.NET Core Identity, users scoped to one client; an email belongs to one business. Roles: `Owner` and `BranchManager`, with a manager-to-branch link (one or more branches). Staff logins come later.
- 2.2 Admin area layout (MudBlazor, Interactive Server) at `/admin` on the central admin address, login, logout, password reset flow. Required TOTP 2FA for owners and branch managers, with recovery codes and a super-admin reset.
- 2.3 Authorization: a user of client A cannot access client B, even with a valid login; a branch manager cannot access other branches or owner-only pages.
- 2.4 Super-admin area (`/super` on the central address, separate login, required 2FA): create a client, set its subdomain, suspend or reactivate it. There is no super-admin sign-up page: the first super-admin is created with a command (`create-super-admin <email>`), locally and on the server.
- 2.4a Manage clients page: list with search and status, client detail page, add and edit client, invite the owner account, suspend, reactivate, or mark Cancelled, and manage subdomain and extra domains, and set the branch limit. The design picker is added in Phase 8.
- 2.5 Client subscription state: status (Active, Suspended, Cancelled), `PaidUntil`, grace days. A suspended or cancelled client's owner and branch managers cannot sign in (open sessions are ended), and the public pages show a friendly "temporarily unavailable" message. Data is never deleted for non-payment. A daily job flags clients as overdue once `PaidUntil` plus the grace days (default 7, set per client) has passed; it never suspends, the super-admin does. A new client gets a 14-day trial through `PaidUntil`, and monthly periods run from the day the trial ends.
- 2.6 Payment records: client, amount, currency, period covered, method, reference number, paid date, notes, recorded by/at, receipt attachment. Recording a payment extends `PaidUntil`. Voiding or correcting recalculates it.
- 2.7 Super-admin payments page: all clients with paid / due soon / overdue / suspended status, filters, per-client history, add-payment form with receipt upload, CSV export.
- 2.8 Receipt attachments through an `IFileStorage` abstraction (local disk first). Allowed types PDF, JPG, PNG, a size limit, random stored names, outside the web root, served only to the super-admin through an authorized endpoint, stored per client.
- 2.9 Audit log of admin and super-admin actions.
- 2.10 Branch management (owner): add, edit, and deactivate branches; creating a client creates its first branch. Adding a branch beyond the client's limit is blocked. Deactivation is blocked while the branch has future appointments (flow in Phase 6).
- 2.11 Branch manager accounts: the owner invites by email, assigns branches, and removes access (open sessions end). Super-admin can help.

**Test as we go:** login and cross-client access denied; branch managers limited to their branches; the branch limit is enforced; `PaidUntil` calculation (on time, early, late, multiple months, void and correction); suspension and grace rules; a suspended client is blocked and a reactivated one works again; only the super-admin reaches payments and receipts; upload validation rejects wrong types and oversized files.
**Definition of done:** two clients with separate owners; you can record a payment with a receipt, see who is paid or overdue, and suspend or reactivate a client.

## Phase 3: Services and staff
**Goal:** the owner defines what customers can reserve and who performs it.

- 3.1 `Service` entity: name, description, duration (minutes), price (display only), buffer before/after, active flag.
- 3.2 Admin CRUD for services with validation (duration > 0, name required).
- 3.2a `BranchService`: the owner switches each service on or off per branch; price and duration are the same everywhere.
- 3.3 `Staff` entity: branch (exactly one), name, photo, optional bio, active flag. Staff are not user accounts in v1. Photos go through `IFileStorage` and are resized with SkiaSharp.
- 3.4 Staff management page: add, edit, deactivate staff, and tick which services each staff member performs (`StaffService` link). Branch managers do this for their own branches.
- 3.5 Optional limit on the number of staff per client (usable as a pricing lever).
- 3.6 Deactivating a staff member with future appointments is blocked until those appointments are reassigned or cancelled (flow built fully in Phase 6). Moving a staff member to another branch follows the same rule.
- 3.7 No niche-specific fields in v1 (general niche).

**Test as we go:** validation unit tests, isolation tests for `Service`, `BranchService`, `Staff`, and `StaffService`; branch manager access tests; a service that is off at a branch or has no qualified active staff there is not bookable.
**Definition of done:** an owner can create services and staff and link them; customers don't see them yet.

## Phase 4: Availability and the slot engine (the hard domain logic)
**Goal:** given a branch, a service, an optional staff member, and a date range, return the free time slots. Pure logic, no UI first.

- 4.1 Branch weekly hours (per day, multiple ranges per day).
- 4.2 Per-staff weekly hours and time off, including part-day unavailable blocks. A staff member is only available when both the branch and their own hours allow it.
- 4.3 Exceptions per branch: days off, holidays, special hours for a date, and part-day unavailable blocks for the whole branch. The owner can apply a closed day to all branches at once.
- 4.4 Per-branch appointment-rule settings, edited by the owner or that branch's manager, with defaults: minimum notice 2 hours, cancellation cutoff 24 hours, 60 days ahead, 30-minute slot interval. Buffers are set per service and default to 0.
- 4.5 `SlotCalculator` in `EllieAppointment.Domain`: combines branch hours, staff hours and time off, exceptions, existing appointments, service duration, and buffers.
- 4.6 Staff selection: for a specific staff member, that person's slots. For "Any available," a slot is shown if at least one qualified staff member of that branch is free. An `IStaffAssigner` picks the qualified free staff member with the fewest appointments that day, with a random tiebreak (injectable random source for tests).
- 4.7 Time zone handling: client time zone for rules, UTC for storage, DST edge cases.
- 4.8 Admin UI for branch hours, staff hours, time off, days off, and appointment rules (owners for all branches, managers for their own).

**Test as we go (heavy unit testing, this is where bugs live):**
- Normal day, split shifts, day off, partial exception, staff time off, staff outside branch hours, two branches with different hours.
- Service longer than a gap, buffers, minimum notice, maximum days ahead.
- "Any" with one, several, and no free staff; assignment rule behavior; a staff member who cannot do the service never appears.
- Time zone and DST boundaries, midnight crossings, `Asia/Manila` plus one DST zone as a sanity check.
- Property-style tests: no returned slot overlaps an existing appointment for the same staff member.
**Definition of done:** the slot engine has a large, readable test suite and the admin can set hours.

## Phase 5: Public guest appointment flow and double-booking protection
**Goal:** a customer opens the client's site, picks a branch, a service, a staff member (or "Any"), and a slot, and makes an appointment without an account.

- 5.1 `Appointment`, `AppointmentService` (one row per appointment in v1), and `Customer` entities. Statuses: Unverified, Confirmed, Cancelled, Expired, Completed, NoShow. Each appointment has a branch and a staff member.
- 5.2 Public pages (Static SSR with small interactive parts): branch choice (skipped with one branch; a direct branch link preselects it), the services offered there, staff choice ("Any available" or a person), date and slot picker showing only free slots, details form (name, email, required mobile number, notes), code entry, confirmation page.
- 5.3 **Concurrency guard:** a PostgreSQL exclusion constraint on `staff_id` + `tstzrange` of the blocked time (appointment plus its buffers), for statuses that hold the slot (Unverified, Confirmed, Completed, NoShow). Expired holds are marked Expired before a new insert, because the constraint cannot check the current time. The loser sees a friendly "slot just taken, pick another."
- 5.4 Server-side revalidation: never trust the slot or staff the browser sent.
- 5.5 Email code (OTP): submitting the form holds the slot for 10 minutes (configurable) and emails a code. Codes are stored hashed, expire with the hold, and have attempt and resend limits. Private manage links use random tokens stored hashed, with expiry.
- 5.6 Instant confirmation: a correct code makes the appointment Confirmed, sends the customer a confirmation with the manage link, and alerts the branch's managers (the owner if the branch has none).
- 5.7 Abuse protection: rate limiting (including code requests), honeypot field, optional Cloudflare Turnstile.
- 5.8 Inquiries: contact details submitted are saved as an inquiry, with its branch, even if the appointment is not completed, with a consent notice (Philippine Data Privacy Act).
- 5.9 Mobile-first layout.
- 5.10 Client home page (Static SSR): hero, about, services, branches, contacts, a "Make an appointment" button, and a Posts section when that module is on (Phase 8b). Uses placeholder branding until Phase 8.
- 5.11 Contact form on the home page: name, contact details, message, and branch. Saved as an inquiry and emailed to the branch's managers, else the owner, with rate limiting, honeypot, and the privacy notice.

**Test as we go:**
- Integration test: two parallel requests for the same slot and staff gives exactly one success; the same slot for two different staff members both succeed; buffers cannot overlap.
- "Any" assignment under parallel requests never double-books a person.
- Wrong, expired, and over-limit codes are rejected; expired holds free the slot.
- Tampered requests (wrong branch or service, unqualified staff, past time, outside hours) are rejected; token links cannot be guessed or reused across clients.
- Contact form: the inquiry reaches the right branch and recipients, and spam limits apply.
- Manual test on a real phone.
**Definition of done:** a full appointment works end to end and double-booking is impossible.

## Phase 6: Appointment management, follow-up report, and customers (admin)
**Goal:** owners and branch managers run the business day to day and know who to follow up with.

- 6.1 Admin calendar (day and week), with a view per staff member, and an appointments list with filters, including by branch. Managers see only their branches.
- 6.2 Actions: cancel, reschedule, reassign staff (within the branch), mark completed or no-show, add a manual appointment (walk-ins, phone calls; Confirmed without a code). A manual appointment needs the customer's email (for the record, the customer list, and the private link) and mobile number. Times the business enters or moves must be inside working hours (branch and staff hours, closed days, blocked time, time off, and other appointments), but the customer rules (minimum notice, days ahead, start-time step) do not apply, so any minute from today on works.
- 6.3 Deactivation flows: reassign, reschedule, or cancel future appointments before deactivating or moving a staff member, or closing a branch.
- 6.4 Customer list with appointment history.
- 6.5 Customer self-service: cancel or reschedule through the private link, respecting the cancellation cutoff.
- 6.6 **Follow-up report:** people who did not complete an appointment (Unverified, Expired, Cancelled, NoShow, plus saved inquiries, including contact-form messages), with contact info, what they asked for, a "contacted" flag, outcome, and notes. Filters (including branch), and CSV export. Follow-up is manual in v1 (no automatic messages).
- 6.7 Data retention: unfinished requests and inquiries are purged after 12 months (configurable) by a purge job. Completed appointment history is kept while the client is active.
- 6.8 Blocked time over existing appointments: the save stops and lists them. The owner or branch manager reschedules or cancels each one, and the customer's email includes suggested new times from the slot engine. Then the block can be saved.
- 6.9 Super-admin CSV export of a client's branches, customers, and appointments (for a departing or suspended client).

**Test as we go:** status transition rules (unit), reschedule respects availability and the concurrency guard, reassign respects the staff's service and availability, a block over appointments cannot be saved, report includes the right statuses and excludes completed ones, retention purge, branch managers cannot see or change other branches, export is super-admin only and contains one client's data.
**Definition of done:** the owner can run a week of fake appointments without touching the database and export a follow-up list.

## Phase 7: Notifications and background worker
**Goal:** emails go out reliably and reminders fire on time.

- 7.1 Complete the email setup started in Phase 2: all sending goes through the outbox.
- 7.2 Email templates (confirmation and reminder show the branch name and address): code, confirmation, schedule conflict, appointment failed, "new appointment" alert (to branch managers, else the owner), cancellation, reschedule (with suggested times), reminder, new inquiry.
- 7.3 Outbox table so emails are queued and retried, not lost on failure.
- 7.4 `BackgroundService`: processes the outbox, sends reminders (for example 24 hours before), expires stale unverified holds. Suspended clients' reminders are sent without a cancel link; cancelled clients get none. It also marks Confirmed appointments Completed a day after they end; staff can change them to NoShow or correct them.
- 7.5 Per-client sender name and reply-to. Emails send from the product's domain with the client's address as reply-to (sending from a client's own domain would need SPF and DKIM per client).
- 7.6 Daily email limit: warn the super-admin at 80 emails in a day (configurable), and send codes ahead of all other emails.

**Test as we go:** reminder scheduling (unit, fake clock), retry on failure, no duplicate reminders after a restart, auto-completion timing, codes sent first and the daily warning, manual end-to-end with a real inbox.
**Definition of done:** make an appointment, get the code and confirmation, get a reminder on time, and cancellation notifies both sides.

## Phase 8: Three designs and client branding (owner-managed)
**Goal:** each client's site uses one of 3 standard designs with its own branding, from one codebase.

- 8.1 `ClientTheme`: selected design, colors, logo, hero and other images, business name, hero text, about text, contact info. Colors are stored as design tokens.
- 8.2 Create the 3 standard designs, selected through `data-layout`. Each covers the home page, appointment steps, and posts. They share the same HTML components, and each defines its own layout, fonts, and spacing. Agree the look of each before building it.
- 8.3 Colors are rendered as CSS variables, served as a per-client `/theme.css`. All CSS uses `var(--...)`. No Bootstrap and no per-client custom CSS.
- 8.4 Super-admin only: pick the design when adding a client (default: the first design), switch it later, edit branding, and preview before saving.
- 8.5 Image upload (validated type and size, stored under `/{clientId}/`).
- 8.6 Contrast check so unreadable color combinations are rejected.

**Test as we go:** visual check of all 3 designs on phone and desktop, with one and several branches; switching designs keeps the branding; preview does not change the live site; upload validation tests; cache key includes the client; a client user cannot reach the design editor.
**Definition of done:** three demo clients, one per design, look clearly different with no code changes.

## Phase 8b: Client posts (optional module)
**Goal:** a client can publish posts (text and images) on their own website from their admin area. Switched on per client.

- 8b.1 `Post` entity: title, slug (unique per client), text description, status (Draft, Published), published date, optional cover image, created and updated dates. `PostImage`: file reference, alt text, sort order. Client-owned, with isolation tests.
- 8b.2 Module flag per client, set in super-admin. When off, the Posts page is hidden and the public post routes return 404.
- 8b.3 Client-admin Posts page (MudBlazor): list, create, edit, delete, save draft, publish and unpublish, preview. Image upload with a **hard limit of 2 MB per image**, enforced on the server with a friendly message. Allowed types JPG, PNG, WebP verified by file content. Maximum images per post (for example 10, configurable).
- 8b.4 Image handling through `IFileStorage` under `/{clientId}/posts/`, random file names, resized versions (thumbnail and web size) with SkiaSharp, cached serving, a storage quota per client: 200 MB by default (`Posts:StorageMegabytes`), which the super-admin can change per client.
- 8b.5 Text safety: plain text with a small built-in format (paragraphs, line breaks, `## ` subheadings, `- ` lists, `**bold**`, `*italic*`, and http(s) links), rendered by our own code with no Markdown or HTML sanitizer package. Raw HTML is never accepted. Length limits.
- 8b.6 Public pages (Static SSR): posts list with paging and a post detail page, styled by the client's design and branding. SEO title and meta description, social-sharing image, sitemap entry.
- 8b.7 Authorization and limits: a client manages only their own posts. Deleting a post deletes its images. Rate limits on uploads.

**Test as we go:** isolation tests for `Post` and `PostImage`; upload validation (over 2 MB, wrong type, renamed file with a fake extension, too many images); sanitizer tests with hostile input; a client cannot edit or view another client's draft; drafts never appear publicly; module off means 404.
**Definition of done:** a client can publish a post with images from their admin and it appears on their public site in their own design, and nothing from one client appears on another's.

## Phase 9: Hardening and quality
**Goal:** safe enough to put real customers on it.

- 9.1 Security pass using the checklist in `CLAUDE.md` (authz review of every endpoint, anti-forgery, CSP, HSTS, cookie settings, rate limits, vulnerable-package check in the pipeline, secret scanning).
- 9.2 Data privacy: privacy policy and terms pages, data export and delete for a customer (Philippine Data Privacy Act and general GDPR-style practice), no personal data in logs. Draft the client contract (with the branding-revisions clause), terms, and privacy policy, and have a lawyer review them before the first real client. Set how long a cancelled client's data is kept (kept until then).
- 9.3 Error pages, friendly 404s, global exception handling, structured logging with a client ID on every log line.
- 9.4 Performance: indexes (`ClientId`, `BranchId`, `StaffId`, `StartUtc`), slot calculation under load, output caching per client.
- 9.5 Backups: automated database backups and a tested restore, including receipts and uploaded images.
- 9.6 Accessibility and basic SEO (titles, meta, schema.org `LocalBusiness` per branch).

**Definition of done:** a written checklist reviewed by you, and a restore from backup actually tested.

## Phase 10: Deployment, custom domains, and first client
**Goal:** live on the internet with one real pilot client.

- 10.1 Dockerfile and production compose file.
- 10.2 Choose and set up hosting (see Technical decisions), PostgreSQL (managed or self-hosted), environment-based secrets.
- 10.3 Cloudflare DNS for the product domain, wildcard `*.yourapp.com` subdomains and SSL.
- 10.4 Azure Pipelines CD: build image, deploy to dev from `develop` and to prod from `main`, run migrations, smoke test, optional prod approval. Dev shares the production server, with a separate app and database.
- 10.5 **Custom domains:** automatic HTTPS per domain through Caddy on-demand TLS (Let's Encrypt) with an internal "is this domain registered and verified?" endpoint. You check DNS and mark the domain verified in super-admin. Give the client DNS instructions (a bare domain usually needs an A record; a subdomain can use a CNAME). Automatic DNS verification and Cloudflare for SaaS are later options. Admin sign-in stays on the central address.
- 10.6 Monitoring: choose the error-tracking and uptime tools (compare current free tiers), then set up the uptime check, error tracking, and log retention.
- 10.7 Simple product marketing page inside the app.
- 10.8 Write the client onboarding checklist in `docs/`.
- 10.9 Onboard the pilot client: create the client, branches, services, staff, hours, design and branding (and domain); run a real appointment together.
- 10.10 Collect feedback for a week. Fix. Then onboard clients 2 and 3.

**Definition of done:** a real customer of a real business has made an appointment through the live site.

---

## Post-v1 backlog (decide from client feedback)
Deposits and online payments (PayMongo/Xendit for PH, Stripe for international) · SMS (see Good to have) · Google Calendar sync · Staff logins · Packages, promo codes, waitlist · Customer accounts · Analytics dashboard · Automated billing of client subscriptions · Public API and webhooks for third parties (split the Api library into its own host) · Multi-language · Automatic follow-up messages · Client self-service design (decided against for now) · API-key sign-in for the Api library · Automatic DNS verification for custom domains.

## Good to have (not in v1)
**Group appointments.** Several customers in the same time slot with one staff member (for example a Zumba class). Needs capacity per service and a different double-booking design.

**SMS notifications and requests.** Deferred. Revisit after v1 has paying clients.
- Outgoing SMS: appointment confirmations and reminders through a local provider (for example Semaphore or PhilSMS, roughly PHP 0.35-0.56 per message at time of writing; verify before building).
- Incoming SMS: customers text an appointment request. Needs a public webhook endpoint in `EllieAppointment.Api`, provider signature verification, idempotency, and a way to map a text to a client (dedicated number or keyword).
- Design notes: put it behind an `ISmsSender` interface so providers are swappable. Sell it as a paid add-on (clients buy credits, or per-message cost plus margin). Carriers may block messages that contain links (reported for Globe and for URL shorteners on Smart), so do not rely on texting appointment links without checking. Two-way SMS in the Philippines may need a dedicated number or short code and carrier registration. Android SMS gateway apps are free but fragile.
- Email covers confirmations, schedule-conflict notices, and failures in v1.

## Suggested pace (adjust to your time)
Phases 0-2: foundation · Phases 3-5: first working appointment flow · Phases 6-8b: usable product · Phases 9-10: launch.
A realistic first target is a working demo after Phase 5, and a pilot client after Phase 8 or 10.

## Phase checklist
- [ ] 0 Setup
- [x] 1 Client foundation
- [x] 2 Auth, admin, billing
- [x] 3 Services and staff
- [x] 4 Availability engine
- [x] 5 Public guest appointments
- [x] 6 Appointment management and follow-up
- [x] 7 Notifications
- [x] 8 Three designs and branding
- [x] 8b Client posts (optional module)
- [x] 9 Hardening
- [ ] 10 Deploy, custom domains, pilot
