# Phase 9 hardening checklist

The written checklist from Phase 9's definition of done. Each line says what protects the app and where to see it
(code, test, or document). **Open** lines are known gaps, with the phase or person that closes them. OWASP ASVS
level 1 was the guide; the chapter is in brackets.

Reviewed by: the developer. Date: 2026-12-11.

## Sign-in and accounts [V2, V3]

- [x] ASP.NET Core Identity: passwords of 12+ characters, lockout after 5 wrong tries for 15 minutes
  (`AccountStoreExtensions`).
- [x] TOTP two-factor required for owners, branch managers, and the super-admin: sign-in sends anyone without it to
  set it up (`Login`, `AccessDenied`), and recovery codes work once.
- [x] Sign-in and client-site form posts are rate limited per IP (`RateLimits`).
- [x] Suspended or cancelled clients' owners and managers cannot sign in; their sites show a friendly unavailable page.
- [x] Cookies are HttpOnly, SameSite=Lax, and Secure outside Development; one cookie policy for all
  (`SecurityHeaders`, `SecurityHeadersTests`).
- [x] Data Protection keys are kept on disk, so restarts keep sign-ins and emailed links working
  (`DataProtectionKeys`, `DataProtectionKeysTests`), and they are in every backup.
- [ ] **Open (Phase 10):** forwarded headers behind the proxy, so rate limits see the visitor's IP and not the proxy's.
- [ ] **Open (later, optional):** the Data Protection keys are not encrypted on disk. Acceptable on one server with
  the folder readable by the app only; revisit with a certificate or vault if the app runs on more than one machine.

## Access control and client isolation [V4]

- [x] Every endpoint needs an authorization policy or is on a reviewed public list (`EndpointAuthorizationTests`).
- [x] Every client-owned table has `client_id`, an EF Core query filter, and PostgreSQL row-level security; every
  entity has an isolation test, and a test fails for a table without `EnableClientIsolation`.
- [x] The app and system logins cannot get around row-level security; the app refuses to start if they can.
- [x] Branch managers reach only their branches' data (`BranchAccess`, an access test per branch-scoped use case).
- [x] Private files (receipts, unpublished post pictures) are served only through authorized endpoints for the right
  client; files are stored outside the web root under `{clientId}/`.
- [x] Every admin action is written to the append-only audit log, without customer details.

## Input, output, and the browser [V5, V14]

- [x] Server-side validation in the Application layer; EF Core and interpolated `ExecuteSql` only (parameterized).
- [x] No raw HTML from clients or customers: post text is our own small format rendered by Razor components; links are
  http(s) only with `rel="nofollow noopener noreferrer"`. Schema.org data is JSON with `<`, `>`, `&` escaped.
- [x] Anti-forgery on every form (`UseAntiforgery`).
- [x] Content security policy with a per-request script nonce, frames only from the app itself, form posts only to the
  app itself; HSTS for a year (not for subdomains, since a client's own domain may have other subdomains)
  (`SecurityHeaders`, `SecurityHeadersTests`).
- [x] Uploads: type checked by content, size limits, random names, re-encoded pictures with metadata dropped, per-client
  space and upload throttle.
- [x] Guest codes are hashed with attempt limits; manage and reminder links are random tokens stored hashed, valid for
  a limited time, on their own client's site only.
- [x] Spam protection on public forms: honeypot field, rate limit, per-email request limit.
- [ ] **Open (optional):** Cloudflare Turnstile on public forms, if spam gets through the above.

## Logging and errors [V7]

- [x] Structured logs (Serilog) with the client ID on every line; private-link tokens are removed from logged paths
  (`ClientLoggingTests`); customer names, emails, and mobile numbers are not logged.
- [x] Friendly error and not-found pages (in the client's design on a client's site); error boundaries in the admin
  areas; no stack traces shown outside Development (`ErrorPagesTests`).
- [ ] **Open (Phase 10.6):** error tracking, uptime checks, and log retention on the server.

## Data privacy (Philippine Data Privacy Act) [V8]

- [x] Privacy notice wherever personal data is collected; privacy policy and terms of use on every client site.
- [x] The owner can download or erase a customer's data on request; the super-admin can erase a cancelled client's data
  after 90 days. Data is never deleted for non-payment.
- [x] Unfinished requests and inquiries are deleted after 12 months; finished outbox emails lose their content and go
  after 30 days.
- [ ] **Open (deferred by the developer until before the first real client):** have a lawyer review `docs/legal/`
  (client contract, privacy policy, terms of use).

## Supply chain and secrets [V14]

- [x] No secrets in the repository (user-secrets locally, environment variables on servers); gitleaks scans the whole
  history in the pipeline.
- [x] `dotnet list package --vulnerable --include-transitive` fails the pipeline build on a vulnerable package.
- [x] Only free, permissively licensed packages (no MediatR, AutoMapper, FluentAssertions v8+).
- [ ] **Open (Phase 0/10):** both pipeline checks run only once the GitHub repository is connected.

## Performance (9.4)

- [x] Indexes for the client, branch, staff, and time lookups the app makes, with tests that the queries use them
  (`IndexUseTests`).
- [x] The slot engine and the times page tested under load (`TimesPageLoadTests`).
- [x] Each client's sitemap and robots.txt cached per client and cleared by any admin change for that client
  (`SiteOutputCache`, `SiteOutputCacheTests`). Pages are not cached: each carries the visitor's own form token.

## Backups (9.5)

- [x] Backup and restore scripts for the database, uploaded files, and keys; a restore never overwrites and refuses a
  damaged backup (`scripts/backup/`, `docs/backups.md`).
- [x] Backup and restore tested on every test run against the real migrations, including row-level security, grants,
  and the double-booking constraint (`BackupScriptTests`).
- [x] A restore drill on the local database passed on 2026-12-11 (log in `docs/backups.md`).
- [ ] **Open (Phase 10):** the daily schedule, the weekly restore check, the encrypted off-site copy, and alerts on
  failure on the real server; a full restore onto a new server before the first real client.

## Accessibility and search engines (9.6)

- [x] Every public page has `lang="en"`, a title, one main heading, a skip link to the main content, text for every
  picture, and unique element IDs (`SiteAccessibilityTests`); forms use labels, alerts use `role="alert"`.
- [x] A visible keyboard focus ring in all three designs; text colors are kept at 4.5:1 or better (`ThemePalette`,
  tested on 2,000 random palettes).
- [x] Page titles and descriptions, canonical addresses, shared-link tags, a sitemap and robots.txt per client, and
  schema.org `LocalBusiness` per branch with address, contact, and opening hours (`SiteSearchTests`). Private pages
  (codes, private links, the details step) are kept out of search results.
- [ ] **Open (later):** the admin areas rely on MudBlazor's own accessibility and were not audited page by page.
