# Test cases

Manual tests for every feature, phase by phase. The build plan is in [PLAN.md](PLAN.md); what each finished phase
delivered is in [phase-output.md](phase-output.md).

- **Phases 0 to 8b are built.** Their tests have exact steps and expected results.
- **Phases 9 and 10 are not built yet.** Their tests list what must be true, taken from the plan. Exact steps are
  added when each phase is finished.

**How to use it:** do the steps, compare with "Expect", and write Pass or Fail in the last column (with the date if
you like). Run the tests of a phase in order: later ones use data from earlier ones.

---

## Before you start

### Automated tests first
Run this with Docker Desktop open and the app stopped. Do the manual tests only when everything passes.

```
dotnet build
dotnet test
```

### Start the app

```
docker compose up -d db
dotnet run --project src/EllieAppointment.Web
```

On a fresh clone, run `pwsh scripts/dev-setup.ps1` first.

### Addresses

| Address | Who uses it |
|---|---|
| `http://localhost:5000` | Opens the super-admin sign-in (development only) |
| `http://admin.localhost:5000/super/login` | Super-admin sign-in |
| `http://admin.localhost:5000/admin/login` | Owner and branch manager sign-in |
| `http://demo1.localhost:5000` | Demo Beauty Salon (one branch: Makati) |
| `http://demo2.localhost:5000` | Demo Dental Clinic (two branches: Quezon City, Cebu) |

### Things to know
- **Emails are not really sent locally.** Each one is saved in `src/EllieAppointment.Web/App_Data/emails/`. File names
  are in UTC (8 hours behind Manila). "Open the email" below means opening the newest file there in a browser.
- **Use three browsers** (for example Chrome for the super-admin, Edge for the owner, Firefox for the manager). They
  share one sign-in cookie per browser, so one browser can hold only one person.
- **An authenticator app** (Google or Microsoft Authenticator) on a phone with the correct time.
- **Files for the receipt tests:** a small PDF, a small JPG or PNG, a text file renamed to `fake.pdf`, and a PDF or
  image larger than 5 MB.

### Test accounts

| Person | Email | Business |
|---|---|---|
| Super-admin | your own | none |
| Bella owner | `bella.owner@example.com` | Bella Salon |
| Bella manager | `bella.manager@example.com` | Bella Salon |
| Demo1 owner | `demo1.owner@example.com` | Demo Beauty Salon |

If Bella Salon already exists from an earlier run, use a new name and new emails (Bella Salon 2, and so on).

### Start over with an empty database (optional)
This **deletes all local data**, including your super-admin account. Stop the app first.

```
docker compose down -v
pwsh scripts/dev-setup.ps1
```

---

## Known issues
Found while preparing these tests and not fixed yet. The tests listed here are expected to fail.

| Issue | Test |
|---|---|
| Too many sign-in tries correctly answers error 429, but the page says "Not found" instead of "too many tries". | P2-SEC-02 |
| A damaged invite or password link (its `userId` is not a valid ID) shows a server error instead of "This link is not valid". | P2-PWD-07 |
| The lockout message says you can also reset your password, but a reset does not end the lockout. (Found by reading the code.) | P2-SEC-03 |
| On a client's page, any other action (recording a payment, verifying a domain) drops unsaved Settings edits. (Found by reading the code.) | P2-CLI-14 |

---

## Phase 0: Setup and skeleton

| ID | Do this | Expect | Result |
|---|---|---|---|
| P0-01 | On a fresh clone: run `pwsh scripts/dev-setup.ps1`. | Ends with "Ready. Start the app with: ..." and no errors. | |
| P0-02 | Run `dev-setup.ps1` again. | Succeeds again; existing data is still there. | |
| P0-03 | Run `dotnet build`. | 0 warnings, 0 errors. | |
| P0-04 | Run `dotnet test` with Docker open. | Every test passes, none skipped. | |
| P0-05 | Start the app and open `http://localhost:5000/health`. | `Healthy`. | |
| P0-06 | Run `docker compose stop db`, refresh `/health`, then run `docker compose start db`. | `Unhealthy` with no database details, then `Healthy` again without restarting the app. | |
| P0-07 | In VS Code, start "EllieAppointment.Web" from Run and Debug. | The database starts, the app builds, and the browser opens. | |
| P0-08 | Run `git ls-files .env "*App_Data*"`. | Prints nothing: passwords, emails, and receipts are not in the repo. | |
| P0-09 | Run `dotnet list package --vulnerable --include-transitive`. | Every project: "no vulnerable packages". | |
| P0-10 | Push `develop` to Azure Repos. | The pipeline runs by itself: secret scan, vulnerable-package check, build, and tests are green, and test results show in the run. | |

---

## Phase 1: Client foundation

### Addresses

| ID | Do this | Expect | Result |
|---|---|---|---|
| P1-ADR-01 | Open `http://demo1.localhost:5000`. | "Demo Beauty Salon". | |
| P1-ADR-02 | Open `http://demo2.localhost:5000`. | "Demo Dental Clinic". | |
| P1-ADR-03 | Open `http://DEMO1.localhost:5000` and `http://demo1.localhost.:5000`. | Both show "Demo Beauty Salon". | |
| P1-ADR-04 | Open `http://nobody.localhost:5000`. | "Not found". | |
| P1-ADR-05 | Open `http://demo1.localhost:5000/no-such-page`. | "Not found". | |
| P1-ADR-06 | In a private window, open `http://localhost:5000`. | Goes to the super-admin sign-in. | |
| P1-ADR-07 | In a private window, open `http://admin.localhost:5000`. | Goes to the owner sign-in. | |
| P1-ADR-08 | Open `http://127.0.0.1:5000/health`, then `http://127.0.0.1:5000/`. | `Healthy`; then "Not found". | |
| P1-ADR-09 | Open `/admin`, `/admin/login`, and `/super/login` on `demo1.localhost:5000`. | "Not found" for all three: a client's site never shows sign-in. | |

### One client's data never reaches another
These run as the app's own database logins. Run each as one line.

| ID | Do this | Expect | Result |
|---|---|---|---|
| P1-ISO-01 | Run command A below (no client set). | `0`: with no client, nothing is visible. | |
| P1-ISO-02 | Run command B (client set to demo1). | Only `Makati`. No Quezon City or Cebu. | |
| P1-ISO-03 | Run command C (demo1 tries to rename every branch). | `UPDATE 1`: only its own branch, then `ROLLBACK`. | |
| P1-ISO-04 | Run command D (the app login reads payments). | "permission denied for table payments". | |

```
# A
docker compose exec db psql -U postgres -d ellieappointment_local -c "SET ROLE ellieappointment_local_app" -c "SELECT count(*) FROM branches"
# B
docker compose exec db psql -U postgres -d ellieappointment_local -c "SELECT set_config('app.client_id', (SELECT id::text FROM clients WHERE slug = 'demo1'), false)" -c "SET ROLE ellieappointment_local_app" -c "SELECT name FROM branches"
# C
docker compose exec db psql -U postgres -d ellieappointment_local -c "SELECT set_config('app.client_id', (SELECT id::text FROM clients WHERE slug = 'demo1'), false)" -c "SET ROLE ellieappointment_local_app" -c "BEGIN" -c "UPDATE branches SET name = 'changed'" -c "ROLLBACK"
# D
docker compose exec db psql -U postgres -d ellieappointment_local -c "SET ROLE ellieappointment_local_app" -c "SELECT count(*) FROM payments"
```

### Demo data

| ID | Do this | Expect | Result |
|---|---|---|---|
| P1-DEM-01 | Restart the app twice, then open Clients in the super-admin area. | demo1 and demo2 appear once each. | |

---

## Phase 2: Authentication, admin shell, and client billing

### First super-admin

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-SUP-01 | With the app stopped: `dotnet run --project src/EllieAppointment.Web -- create-super-admin you@example.com "Your Name"`. | Prints a link that works for 3 hours. | |
| P2-SUP-02 | Run it again with the same email. | Refused with an "already taken" message. | |
| P2-SUP-03 | Run it without an email. | Prints how to use it. | |
| P2-SUP-04 | Start the app, open the link, and set an 11-character password. | "Use at least 12 characters." | |
| P2-SUP-05 | Enter two different passwords. | "The two passwords are not the same." | |
| P2-SUP-06 | Set a valid password. | Goes to the super-admin sign-in with "Your password is set." | |
| P2-SUP-07 | Sign in. Before setting up the authenticator, open `/super/clients`. | Not shown; you are sent to the authenticator setup. | |
| P2-SUP-08 | Enter a wrong code on the setup page. | "That code is not correct." | |
| P2-SUP-09 | Scan the QR code and enter the right code. | 10 recovery codes are shown, then "I have saved them. Continue" opens the home page. Save the codes. | |

### Sign-in and sign-out

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-SIG-01 | Sign out, then sign in again. | Asks for the authenticator code, then shows "Welcome, (your name)". | |
| P2-SIG-02 | Enter a wrong authenticator code. | "That code is not correct." | |
| P2-SIG-03 | Use "Lost your phone? Use a recovery code" with a saved code. | Signs in. | |
| P2-SIG-04 | Sign out and use the same recovery code again. | Refused: "not correct or was already used". | |
| P2-SIG-05 | Try a wrong password, then an unknown email. | The same message for both: "The email or password is not correct." | |
| P2-SIG-06 | Enter the super-admin's email and password at `/admin/login`. | "The email or password is not correct." | |
| P2-SIG-07 | Signed out, open `/super/payments`. After sign-in, look where you land. | Sign-in first, then Payments. | |
| P2-SIG-08 | Sign out, then press the browser's Back button and click a menu item. | Asks you to sign in. | |
| P2-SIG-09 | Signed in as super-admin, open `/admin`. | "No access". | |
| P2-SIG-10 | Open the super-admin home and use its Clients, Payments, and Audit log buttons. | Each opens its page. | |

### Forgotten password

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-PWD-01 | From `/super/login`, "Forgot your password?", enter your email, send. | "If an account exists for that email...", and one new email. | |
| P2-PWD-02 | Click "Back to sign-in" on that page. | The super-admin sign-in. From `/admin/login` it returns to the owner sign-in. | |
| P2-PWD-03 | Ask for an unknown email. | The same message, and no new email. | |
| P2-PWD-04 | Ask twice. Use the second email's link to set a password. | Works; you can sign in with the new password and an authenticator code. | |
| P2-PWD-05 | Open the first email's link and try to set a password. | "This link is not valid or has expired." | |
| P2-PWD-06 | While signed in on browser 1, reset the password from browser 2. Wait a minute and click something in browser 1. | Browser 1 is signed out. | |
| P2-PWD-07 | Open `http://admin.localhost:5000/account/set-password?userId=x&code=y`. | "This link is not valid or has expired." (**Known issue**) | |

### Clients

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-CLI-01 | Clients > Add client. Type the name "Bella Salon". | The subdomain fills in as `bella-salon`. | |
| P2-CLI-02 | Click Cancel. | Back to the list; nothing was added. | |
| P2-CLI-03 | Add "Bella Salon" with branch limit 2, first branch "Main", and the Bella owner's name and email. | "Bella Salon was added." and its page opens. One invite email. `http://bella-salon.localhost:5000` shows "Bella Salon". | |
| P2-CLI-04 | Look at Subscription on its page. | "Paid until" is 14 days after today, and the billing day is the same day of the month. | |
| P2-CLI-05 | Add a client with subdomain `bella-salon`. | "...already used by another client." | |
| P2-CLI-06 | Add a client with subdomain `admin`. | "...is reserved. Choose another." | |
| P2-CLI-07 | Add a client with subdomain `bella_salon!`. | Refused: lowercase letters, digits, and hyphens only. | |
| P2-CLI-08 | Add a client with an empty name; then with currency `PESOS` or `P1`. | Refused with a clear message (the currency box may stop you at 3 letters). | |
| P2-CLI-09 | Add a client with only the owner's name, no email. | Refused: enter the owner's email, or leave both empty. | |
| P2-CLI-10 | Search by name, by subdomain, and filter by status. Clear the search. | The list matches each time, and clearing shows all. | |
| P2-CLI-11 | On Bella's page, use "Back to clients". | The client list. | |
| P2-CLI-12 | Change the name, click Cancel in Settings, and open Bella again. | The old name is still there. | |
| P2-CLI-13 | Change the name, time zone, and grace days, click Save, and refresh. | The changes are kept, and the public site shows the new name. Change the name back. | |
| P2-CLI-14 | Change the name without saving, then add a domain further down the page. | The unsaved name is still in the box. (**Known issue**) | |
| P2-CLI-15 | When Bella has 2 active branches (after P2-BRA-02), set the branch limit to 1 and Save. | Refused with an explanation. | |
| P2-CLI-16 | Open `/super/clients/11111111-1111-1111-1111-111111111111`. | "This client does not exist." | |

### Client addresses (domains)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-DOM-01 | On Bella's page add `bella-test.com`. | Listed as "Not verified". | |
| P2-DOM-02 | Run `curl.exe -H "Host: bella-test.com" http://localhost:5000/`. | "Not found": unverified addresses are not served. | |
| P2-DOM-03 | Mark verified, then run the same command. | The page contains "Bella Salon". | |
| P2-DOM-04 | Make main. | `bella-test.com` is Main; the subdomain is no longer Main and gets a Remove button. | |
| P2-DOM-05 | Make the subdomain main again, then Remove `bella-test.com` and confirm. | Removed from the list. | |
| P2-DOM-06 | Add `http://bella.com/page`. | Refused: without http:// or a path. | |
| P2-DOM-07 | Add `other.localhost`. | Refused: product addresses cannot be added here. | |
| P2-DOM-08 | Add `shared-test.com` to Bella, then to demo1. Remove it from Bella afterwards. | Refused for demo1: already used by another client. | |

### Payments and receipts
On Bella's page. "T" is the trial's end date from P2-CLI-04.

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-PAY-01 | Click Record payment with amount 0. | "Enter the amount received, more than 0..." | |
| P2-PAY-02 | Set the paid date a week in the future. | "The payment date cannot be in the future." | |
| P2-PAY-03 | Record 1 month with a reference, notes, and the PDF receipt. | "The payment was recorded." Paid until is T plus 1 month. | |
| P2-PAY-04 | Click the receipt icon. | Downloads the same file. | |
| P2-PAY-05 | Correct it to 2 months. | Paid until is T plus 2 months, and it is marked "(corrected)". | |
| P2-PAY-06 | Record a second payment of 1 month dated yesterday. | Paid until is T plus 3 months; the two periods follow each other with no gap or overlap. | |
| P2-PAY-07 | Void the second payment without a reason. | "Say why the payment is voided..." | |
| P2-PAY-08 | Void it with a reason. | Greyed out with the reason, still listed; paid until is T plus 2 months again. | |
| P2-PAY-09 | Open Correct or Void on the first payment and click Cancel. | Nothing changes. | |
| P2-PAY-10 | Replace the receipt with the JPG or PNG, then download it. | "The receipt was saved."; the new file downloads. | |
| P2-PAY-11 | Attach `fake.pdf` (a renamed text file). | "A receipt must be a PDF, JPG, or PNG file of at most 5 MB." | |
| P2-PAY-12 | Attach the file over 5 MB. | The same message. | |
| P2-PAY-13 | Copy a receipt's link. Open it signed out, then signed in as the Bella owner. | Signed out: sign-in page. Owner: "No access". Never the file. | |
| P2-PAY-14 | Record a payment with notes `=1+1` and a reference with `ñ`. Click CSV on Bella's page and open it in Excel. | Only Bella's payments, voided ones marked. Notes show as text, not 2, and `ñ` is correct. Void this payment afterwards. | |
| P2-PAY-15 | Payments page > Export all payments (CSV). | Every client's payments. | |
| P2-PAY-16 | Payments page: click each filter. | Counts match the lists; suspended and cancelled clients are only in their own lists and in All. | |

### Subscription states and overdue
Use demo2 **without any payments**. No screen moves dates, so run this command with a different `N` each time, then
refresh the Payments page:

```
docker compose exec db psql -U postgres -d ellieappointment_local -c "UPDATE clients SET billing_anchor = current_date + (N), paid_until = current_date + (N), overdue_flagged_on = NULL WHERE slug = 'demo2'"
```

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-SUB-01 | `N` = 14 | Paid | |
| P2-SUB-02 | `N` = 5 | Due soon | |
| P2-SUB-03 | `N` = -3 | In grace days | |
| P2-SUB-04 | `N` = -30, restart the app, and wait 2 minutes. | Overdue, one email "1 client is overdue" to the super-admin, and an audit entry by System. | |
| P2-SUB-05 | Open `http://demo2.localhost:5000`. | Still works: overdue never suspends by itself. | |
| P2-SUB-06 | Restart the app and wait 2 minutes. | No second email. | |
| P2-SUB-07 | Record 2 months for demo2. | Paid. The new date is 2 months after the billing day, not after today. | |
| P2-SUB-08 | Void that payment. | Overdue again. Restarting the app and waiting 2 minutes flags and emails it again. | |
| P2-SUB-09 | Clean up: `N` = 14. | Paid. | |

### Owner account

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-OWN-01 | In browser 2, open the Bella invite email, set a password, sign in, and set up the authenticator. | The owner area opens with "Bella Salon" in the top bar and only Bella's branches. | |
| P2-OWN-02 | Open the same invite link and set a password again. | "This link is not valid or has expired." | |
| P2-OWN-03 | On Bella's page as super-admin, look at Admin accounts. | Owner, "Active". "Invite the owner" is gone: one owner per client. | |
| P2-OWN-04 | On demo2's page, invite an owner with the **Bella** owner's email. | "...already has an account. An email can belong to one business only." | |
| P2-OWN-05 | On demo1's page, invite the demo1 owner. Click Resend invite. | Two invite emails; the state is "Invite not accepted yet". | |
| P2-OWN-06 | As Bella's owner, open `/super` and `/super/payments`. | "No access". | |
| P2-OWN-07 | Enter the owner's email and password at `/super/login`. | "The email or password is not correct." | |
| P2-OWN-08 | As super-admin, Reset authenticator for the Bella owner. Within a minute click something in browser 2. | The owner is signed out and gets an email "Your authenticator was reset". The next sign-in asks for setup again. | |

### Two businesses kept apart

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-ISO-01 | Accept the demo1 invite in a private window and sign in. | "Demo Beauty Salon", the Makati branch, no Bella branches, and no Bella managers. | |
| P2-ISO-02 | With Bella's owner in one browser and demo1's in another, refresh Branches and Branch managers in both a few times. | Each always sees only their own. | |
| P2-ISO-03 | Signed in as Bella's owner, open `http://demo1.localhost:5000`. | Demo Beauty Salon's public page; nothing of Bella. | |

### Branches (as Bella's owner)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-BRA-01 | Add branch with an empty name; then with the email `abc`. | "Enter the branch name..."; "Check the email address." | |
| P2-BRA-02 | Add "Makati" with address, phone, and email. | Listed as Active. | |
| P2-BRA-03 | Add a third branch. | Refused: the branch limit is reached. | |
| P2-BRA-04 | Edit Makati's name and address; refresh. | Changes are kept. | |
| P2-BRA-05 | Edit Makati and give it Main's web address part (`main`). | Refused. | |
| P2-BRA-06 | Open Edit, change something, and click Cancel. | Nothing changes. | |
| P2-BRA-07 | Deactivate Makati and confirm. | Inactive. | |
| P2-BRA-08 | Deactivate Main. | "A business needs at least one active branch." | |
| P2-BRA-09 | With Makati inactive, add "Cebu", then reactivate Makati. | Cebu is added; reactivating is refused by the limit. | |
| P2-BRA-10 | Deactivate Cebu, then reactivate Makati. | Makati is active. | |

### Branch managers

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-MGR-01 | As the owner, invite a manager with no branch ticked. | Refused. | |
| P2-MGR-02 | Invite with the Bella owner's email. | "...already has an account..." | |
| P2-MGR-03 | Invite the Bella manager for Makati only. | "An invite was sent..."; state "Invite not accepted yet". | |
| P2-MGR-04 | Click Resend invite. | One more email. | |
| P2-MGR-05 | In browser 3, accept the invite, set up the authenticator, and sign in at `/admin/login`. | Sees **only Makati**. The menu has only Home. | |
| P2-MGR-06 | As the manager, open `/admin/branches`, `/admin/managers`, and `/super`. | "No access" for all three. | |
| P2-MGR-07 | The owner changes the manager's branches to Main and Makati. The manager refreshes. | Sees both. | |
| P2-MGR-08 | The owner unticks every branch and saves. | Refused. | |
| P2-MGR-09 | The owner clicks Remove and confirms while the manager is signed in. Wait a minute, then click something as the manager. | The manager is signed out, cannot sign in, and is gone from the list. | |
| P2-MGR-10 | Invite the same email again. | Works: a new invite email. | |

### Suspend, cancel, and reactivate
Keep Bella's owner signed in on an open page in browser 2.

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-STA-01 | As super-admin, click Suspend on Bella, then Cancel in the question. | Still Active. | |
| P2-STA-02 | Suspend and confirm. Open Bella's public site. | "This site is temporarily unavailable". | |
| P2-STA-03 | Wait a minute and click something as the owner. | Signed out. | |
| P2-STA-04 | The owner signs in with the right password. | "Your business's account is not active right now..." | |
| P2-STA-05 | The owner tries a wrong password. | Only "The email or password is not correct." | |
| P2-STA-06 | Open demo1's public site. | Works as usual. | |
| P2-STA-07 | Reactivate. | The site is back and the owner can sign in. Branches, managers, and payments are all still there. | |
| P2-STA-08 | Mark cancelled, check the site and sign-in, then Reactivate. | Blocked the same way, then everything is back. | |

### Audit log

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-AUD-01 | Open Audit log. | Entries for the sign-ins, clients, domains, payments, invites, branches, and status changes above, with the right person, client, and Manila time. | |
| P2-AUD-02 | Look at Recent activity on Bella's page. | Only Bella's entries. | |
| P2-AUD-03 | Run the command below (even the app's strongest login tries to change an entry). | "permission denied for table audit_log". | |

```
docker compose exec db psql -U postgres -d ellieappointment_local -c "SET ROLE ellieappointment_local_system" -c "UPDATE audit_log SET summary = 'changed'"
```

### Security and screen checks

| ID | Do this | Expect | Result |
|---|---|---|---|
| P2-SEC-01 | As a test owner, enter a wrong password 5 times, then the right one. | "Too many attempts. This account is locked for 15 minutes..."; the super-admin sees "Locked for a few minutes". Works again after 15 minutes. | |
| P2-SEC-02 | Submit the sign-in form more than 20 times in one minute. | Refused with a "too many tries" message; works again a minute later. (**Known issue**) | |
| P2-SEC-03 | While an account is locked, reset its password by email and sign in. | Signs in, as the message promises. (**Known issue**) | |
| P2-SEC-04 | Name a client `<script>alert(1)</script>` and open its page, its site, and the audit log. | Shown as plain text; nothing pops up. Change the name back. | |
| P2-SEC-05 | Look in `src/EllieAppointment.Web/App_Data/files/`. | Receipts sit in a folder per client ID, with random names. | |
| P2-SEC-06 | Read the app's console output after the tests. | No passwords, codes, or link tokens. | |
| P2-SCR-01 | Make the window phone-sized and open every admin page. | Readable, the menu opens and closes, and every button can be reached. | |
| P2-SCR-02 | Open every sign-in page at phone size. | Readable; the QR code fits. | |
| P2-SCR-03 | Keep an admin page open, stop the app, then start it. | A reconnecting message appears, and the page works again after reconnecting or a refresh. | |

### Not practical by hand
Time limits that need waiting: invite links (7 days), password links (3 hours), idle sessions (8 hours). Real email
delivery is tested in Phase 7 with Resend.

---

## Phase 3: Services and staff

Restart the app first, so the demo businesses get their services and staff. Use Bella Salon from Phase 2 (two active
branches: Main and Makati, or Main and Cebu, whichever you left active) with its owner in browser 2 and its manager
(re-invited in P2-MGR-10, for Makati) in browser 3. Have ready: a phone photo taken sideways, a PNG with a transparent
background, a text file renamed to `fake.jpg`, and an image larger than 8 MB.

### Demo data

| ID | Do this | Expect | Result |
|---|---|---|---|
| P3-DEM-01 | Sign in as demo1's owner and open Services. | Haircut, Hair color, Manicure, Foot spa; every one green at Makati. | |
| P3-DEM-02 | Open Staff. | Ana Santos, Bea Cruz, Carlo Reyes at Makati, each with their services. | |

### Services (as Bella's owner)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P3-SRV-01 | The menu. | Home, Staff, Services, Branches, Branch managers. | |
| P3-SRV-02 | Open Services. | "No services yet. Add the first one." | |
| P3-SRV-03 | Add service with an empty name; then with duration 0. | "Enter the service name..."; "The duration is 1 to 720 minutes." Nothing is added. | |
| P3-SRV-04 | Add "Haircut", 45 minutes, price 350, buffer after 10. | "Offered at" starts with every active branch ticked. Saved: "45 min (+10 buffer)", 350.00 PHP, orange "no staff" chips for each branch. | |
| P3-SRV-05 | Add "Hair color", 120 minutes, no price, ticked at one branch only. | Price "Not shown"; one branch chip. | |
| P3-SRV-06 | Hover over an orange chip. | "Not bookable here yet: no active staff member of this branch performs it." | |
| P3-SRV-07 | Edit Haircut: untick every branch and save. | "Not offered at any branch". Tick them again and save. | |
| P3-SRV-08 | Open Edit, change the name, and click Cancel. | Nothing changes. | |
| P3-SRV-09 | Deactivate Hair color, first clicking Cancel in the question, then confirming. | Still Active after Cancel; Inactive after confirming. Then Reactivate it. | |

### Staff (as Bella's owner)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P3-STF-01 | Open Staff. | "No staff yet...", a branch filter (two branches), and no limit text. | |
| P3-STF-02 | Add staff with an empty name. | "Enter the name..." Nothing is added. | |
| P3-STF-03 | Add "Ana" at Main, ticking Haircut, with the sideways phone photo. | Listed with an upright, square photo and "Haircut". | |
| P3-STF-04 | Open Services. | Haircut's Main chip is green, "1 staff"; the other branch is still orange. | |
| P3-STF-05 | Add "Ben" at the other branch with Haircut and Hair color, without a photo. | His initials show in place of a photo. Haircut is green at both branches. | |
| P3-STF-06 | Edit Ben and choose `fake.jpg` as the photo; save. | "The details were saved, but not the photo. A photo must be a JPG, PNG, or WebP image of at most 8 MB." | |
| P3-STF-07 | Try the image larger than 8 MB, then the transparent PNG. | The large one is refused as soon as it is chosen, with the photo rule; the PNG is saved with a white background. | |
| P3-STF-08 | Edit Ana, click Remove photo, save. | Initials again. | |
| P3-STF-09 | Edit Ana: move her to the other branch and save. | Her branch changes. Haircut at Main turns orange. Move her back. | |
| P3-STF-10 | Deactivate Hair color (Services), then edit Ben. | Hair color is labelled "(inactive)"; reactivate it afterwards. | |
| P3-STF-11 | Deactivate Ben. | Inactive; the chips of his branch turn orange where nobody else performs the service. Reactivate him. | |
| P3-STF-12 | Pick one branch in the filter. | Only that branch's staff. | |

### Staff limit

| ID | Do this | Expect | Result |
|---|---|---|---|
| P3-LIM-01 | As super-admin, open Bella's page. | "Staff limit", empty, with "Active staff now: 2." under it. | |
| P3-LIM-02 | Set the limit to 1 and save. | Refused: "This client has 2 active staff. Keep the limit at 2 or more...". | |
| P3-LIM-03 | Set it to 2 and save. As the owner, refresh Staff. | "Your plan allows 2 active staff; 2 are active." | |
| P3-LIM-04 | Add a third staff member. | "Your plan allows 2 active staff. Contact us to add more." | |
| P3-LIM-05 | Deactivate Ben, add "Cara", then reactivate Ben. | Cara is added; reactivating Ben is refused by the limit. | |
| P3-LIM-06 | As super-admin, empty the limit and save. Reactivate Ben. | Works. | |

### Branch manager (browser 3)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P3-MGR-01 | Sign in as Bella's manager. | The menu has Home and Staff only. | |
| P3-MGR-02 | Open Staff. | Only staff of the manager's branch, no branch filter, and only that branch in the Branch list when adding. | |
| P3-MGR-03 | Add "Dina" with Haircut and a photo. | Saved at the manager's branch. | |
| P3-MGR-04 | Open `/admin/services`. | "No access". | |
| P3-MGR-05 | As the owner, look at Staff and the Audit log. | Dina is there; the log has "Added the staff member Dina." and "Changed the photo of Dina." by the manager. | |

### Two businesses kept apart

| ID | Do this | Expect | Result |
|---|---|---|---|
| P3-ISO-01 | As demo1's owner, open Services and Staff. | Only demo1's; nothing of Bella. | |
| P3-ISO-02 | As Bella's owner, right-click Ana's photo, open it in a new tab, and copy the address. Paste it in demo1's owner browser. | Not found. | |
| P3-ISO-03 | Paste the same address on `http://demo1.localhost:5000` and on Bella's own site address. | Not found on demo1; the photo on Bella's site. | |
| P3-ISO-04 | Look in `src/EllieAppointment.Web/App_Data/files/`. | Photos in `{Bella's client ID}/staff/` with random names; removed and replaced photos are gone. | |

### Screens

| ID | Do this | Expect | Result |
|---|---|---|---|
| P3-SCR-01 | Make the window phone-sized and open Services, Staff, and both dialogs. | Readable; every field and button can be reached. | |
| P3-SCR-02 | Name a service and a staff member `<b>bold</b>`. | Shown as plain text. Rename them afterwards. | |

### Not practical by hand
A picture with more than 40 million pixels, and two people saving the same staff member at the same moment ("Someone
else changed this at the same time..."), are covered by automated tests. **3.6** (future appointments) is tested in
Phase 5, when appointments exist.

---

## Phase 4: Availability and the slot engine

First apply the new migration and restart the app (see "Your to-do" in `docs/phase-output.md`, Phase 4), so the tables
exist and the demo businesses get their hours. Use Bella Salon from Phase 3: its owner in browser 2, its manager in
browser 3, and the super-admin in browser 1. "The second branch" below is Bella's other active branch (the manager's).
The expected times assume Bella's **Haircut** is still 45 minutes with a 10-minute buffer after (P3-SRV-04), and that
**Ana** is at Main and performs it (P3-STF-03). "Next Monday" means the Monday after today, and so on.

### Demo data

| ID | Do this | Expect | Result |
|---|---|---|---|
| P4-DEM-01 | Sign in as demo1's owner and open Hours. | Makati: Monday to Saturday 09:00 to 18:00, Sunday "Closed", and no warning. | |
| P4-DEM-02 | Open Staff and click Hours on Carlo Reyes. | "Own hours" is chosen: Tuesday to Saturday 12:00 to 18:00; Monday and Sunday "Off". | |

### Opening hours (as Bella's owner)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P4-HRS-01 | The menu. | Home, Staff, Hours, Services, Branches, Branch managers. | |
| P4-HRS-02 | Open Hours. | "Hours and availability", "Times are in Asia/Manila", a Branch list with both branches, every day "Closed", and the warning "No opening hours yet: customers cannot make appointments at ...". Choose **Main** in the Branch list. | |
| P4-HRS-03 | Monday: click + and enter 09:00 to 12:00; click + again and enter 13:00 to 18:00. Click "Copy Monday to Tuesday-Friday". | Tuesday to Friday get the same two ranges. | |
| P4-HRS-04 | Saturday: click + and enter `9am` to 12:00. Click Save opening hours. | "Saturday: write times like 09:00 or 17:30." Nothing is saved. | |
| P4-HRS-05 | Change Saturday to 12:00 to 09:00 and save. | "Saturday: 12:00 to 09:00 must end after it starts. Use 24:00 for midnight." | |
| P4-HRS-06 | Change it to 09:00 to 12:00, add a second Saturday range 11:00 to 13:00, and save. | "On Saturday, 09:00-12:00 and 11:00-13:00 overlap." | |
| P4-HRS-07 | Remove the second Saturday range (its x) and save. | "The opening hours were saved." The warning is gone. Refresh: the hours are still there. | |
| P4-HRS-08 | Choose the second branch. | Still "Closed" every day, with the warning: each branch has its own hours. Give it Monday to Saturday 10:00 to 19:00 and save. | |

### Appointment rules (as Bella's owner)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P4-RUL-01 | Look at Appointment rules for Main. | Minimum notice 120, cancellation cutoff 24, days ahead 60, start times every 30 minutes. | |
| P4-RUL-02 | Set start times every 15 minutes and save. | "The appointment rules were saved." Refresh: 15 is kept; the second branch still has 30. | |
| P4-RUL-03 | Set Main back to 30 minutes and save. | Saved. | |

### Check free times (as Bella's owner, Main)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P4-SLT-01 | Under Check free times: Haircut, "Any available", next Monday. Click Show free times. | 09:00, 09:30, 10:00, 10:30, 11:00, then 13:00 to 17:00 every 30 minutes (14 times). No 11:30 or 17:30: with its 10-minute buffer, the Haircut would run into the lunch break or past closing. | |
| P4-SLT-02 | Point at 09:00. | "Free: Ana" (and anyone else at Main who performs Haircut). | |
| P4-SLT-03 | Choose a service, then open the Staff list. | "Any available" and only Main's staff who perform that service. | |
| P4-SLT-04 | Choose next Sunday. | "No free times on this date." | |
| P4-SLT-05 | Choose today (on a weekday). | Nothing sooner than 2 hours from now. After 15:00, nothing today. | |
| P4-SLT-06 | Choose a date more than 60 days ahead. | "No free times on this date." | |

### Closed days, special hours, and blocked time (as Bella's owner, Main)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P4-CLO-01 | Add closed days: first day next Monday (the last day follows), reason "Holiday". Save. | "The closed days were saved." Listed with "Holiday". Check free times on next Monday: "No free times on this date." | |
| P4-CLO-02 | Add closed days again with the last day before the first day. | "The last day cannot be before the first." | |
| P4-CLO-03 | Add closed days for a date next month, click Select all, reason "Company outing". Save. | Listed at Main; choose the second branch: listed there too. | |
| P4-CLO-04 | At the second branch, remove "Company outing". | "The closed days were removed." Still listed at Main. | |
| P4-SPC-01 | Add special hours: next Tuesday, 09:00 to 12:00. Save. | Listed as that date with "09:00-12:00". Free times that Tuesday: 09:00 to 11:00 only. | |
| P4-SPC-02 | Edit it. | The date cannot be changed. Change the hours to 10:00 to 14:00 and save: listed with "10:00-14:00". | |
| P4-SPC-03 | Edit it, remove the range (its x), and save. | "Add at least one time range. To close the whole day, add a closed day instead." | |
| P4-SPC-04 | Add a closed day on the same Tuesday. | Free times that Tuesday: none (a closed day wins over special hours). Remove the closed day. | |
| P4-SPC-05 | Remove the special hours. | "The special hours were removed." | |
| P4-BLK-01 | Block time ("Whole days" stays unticked): from next Wednesday 10:00 to next Wednesday 11:30, reason "Staff meeting". | Listed as "Wed ..., 10:00 to 11:30". Free times that Wednesday: only 09:00 in the morning, then the afternoon as usual. | |
| P4-BLK-02 | Block time with "Whole days" ticked, next Thursday to next Thursday. | Listed as "Thu ... (whole day)". No free times that Thursday. | |
| P4-BLK-03 | Block time today from 00:00 to 01:00. | "That time is already over." | |
| P4-BLK-04 | Block time next Friday from 11:00 to 10:00. | "The end must be after the start." | |
| P4-BLK-05 | Remove both blocked times. | "The blocked time was removed."; the free times are back. | |

### Staff hours and time off (as Bella's owner)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P4-STF-01 | Staff: click Hours on Ana. | "Hours of Ana". "Main is open Mon 09:00-12:00, 13:00-18:00; ... Times are in Asia/Manila." "Works whenever the branch is open" is chosen. "No time off planned." | |
| P4-STF-02 | Choose "Own hours". Change Monday to 07:00 to 10:00 only and click Save hours. | The editor starts with Main's hours. "The hours of Ana were saved." | |
| P4-STF-03 | Close the dialog. On Hours, check free times for next Monday with Ana. | 09:00 only: Main opens at 09:00, and a later start would run past 10:00. | |
| P4-STF-04 | Hours on Ana: remove every range of every day and save. | "Give Ana at least one time range, or let them work whenever the branch is open. Use time off for days away." | |
| P4-STF-05 | Close without saving, open Hours on Ana again, and click Add time off: "Whole days" is ticked; first day and last day next Tuesday, reason "Training". | Listed as "Tue ... (whole day)" with "Training". On Hours: next Tuesday has no times with Ana; "Any available" still shows others who do Haircut at Main, if any. | |
| P4-STF-06 | Add time off with "Whole days" unticked: next Friday 13:00 to 15:00. | Listed as "Fri ..., 13:00 to 15:00". Ana's free times that Friday skip 13:00 to 14:30. | |
| P4-STF-07 | Remove both time off entries, choose "Works whenever the branch is open", and save. | "The hours of Ana were saved."; next Monday with Ana shows the full day again. | |

### Branch manager (browser 3)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P4-MGR-01 | Sign in as Bella's manager. | The menu has Home, Staff, and Hours. | |
| P4-MGR-02 | Open Hours. | Only the manager's branch, with no Branch list. Its hours from P4-HRS-08. | |
| P4-MGR-03 | Change Monday to 10:00 to 17:00, save; change days ahead to 30, save. | Both saved. | |
| P4-MGR-04 | Add closed days next month, reason "Inventory". | There is no list of branches; saved for the manager's branch. | |
| P4-MGR-05 | Staff: click Hours on one of the branch's staff, give them own hours and an afternoon of time off. | Both saved. | |
| P4-MGR-06 | As the owner, open the second branch on Hours, and the Audit log. | The changes are there; the log has "Changed the opening hours of ...", "Changed the appointment rules of ...", and "Closed ... on ..." by the manager. | |

### Two businesses kept apart

| ID | Do this | Expect | Result |
|---|---|---|---|
| P4-ISO-01 | As demo1's owner, open Hours. | Only Makati, with the demo hours; none of Bella's closed days or blocked time. | |

### Time zone with daylight saving

| ID | Do this | Expect | Result |
|---|---|---|---|
| P4-TZ-01 | As super-admin, set Bella's time zone to `America/New_York` and save. As the owner, refresh Hours. | "Times are in America/New_York". | |
| P4-TZ-02 | For Main: set days ahead to 365 and save; add Sunday 00:00 to 06:00 and save. Check free times: Haircut, Ana, **Sunday 14 March 2027** (the night New York's clocks jump from 02:00 to 03:00). | 00:00, 00:30, 01:00, 01:30, then 03:00, 03:30, 04:00, 04:30, 05:00. No 02:00 or 02:30: those times do not exist that night. | |
| P4-TZ-03 | Set Bella back to `Asia/Manila`; remove Main's Sunday hours and set days ahead back to 60. | Saved; "Times are in Asia/Manila". | |

### Screens

| ID | Do this | Expect | Result |
|---|---|---|---|
| P4-SCR-01 | Make the window phone-sized and open Hours and every dialog. | Readable; every field and button can be reached. | |
| P4-SCR-02 | Use `<b>bold</b>` as a closed-day reason. | Shown as plain text. Remove it afterwards. | |

### Not practical by hand
Covered by automated tests: a manager opening another branch's hours by address (`/admin/hours?branch=...` shows
their own branch); another business's branch or staff in a request; the night clocks fall back (next in November
2027); more than 6 ranges a day or an entry longer than 366 days; and the random check that no offered time overlaps
an appointment. Appointments themselves arrive in Phase 5, so whether free times skip existing appointments is tested
there by hand.

---

## Phase 5: Public appointments

Customer side in a **private window** (no admin sign-in), unless a test says otherwise. Bella Salon has Main (Ana,
Haircut with a 10-minute buffer, hours from P4) and a second branch (Ben, with Bella's manager). Use a new email of
your own for each customer, such as `juan1@example.com`; "open the code email" means the newest file in
`App_Data/emails/`.

### Home page

| ID | Do this | Expect | Result |
|---|---|---|---|
| P5-HOM-01 | Open `http://bella-salon.localhost:5000`. | "Bella Salon" with "Make an appointment", About us, Services (Haircut "45 min · PHP 350" and the others offered somewhere), "Our branches" with both branches, and "Send us a message". | |
| P5-HOM-02 | Open `http://demo1.localhost:5000`. | "Demo Beauty Salon", four services with prices, "Visit us" with Makati's address and phone. Nothing of Bella. | |
| P5-HOM-03 | Open `http://admin.localhost:5000/appointment`. | "Not found": the appointment pages exist only on a business's site. | |

### Make an appointment (Bella, one customer)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P5-APT-01 | Click "Make an appointment". | "Step 1 of 6", "Choose a branch", both branches with their addresses. | |
| P5-APT-02 | Choose Main. | "Choose a service", "Main" under the title, only services bookable at Main. | |
| P5-APT-03 | Choose Haircut. | "Any available" and Ana (with her photo or initial). No one from the other branch. | |
| P5-APT-04 | Choose Ana. | A month calendar: only working days within the days ahead are links (no Sundays); the first free date is selected and its times listed. Times step by 30 minutes and none is sooner than 2 hours from now. | |
| P5-APT-05 | Click the arrow to next month, pick a Monday, and choose 09:00. | "Your details" with Haircut, Ana, the date and 09:00. "We hold this time for 10 minutes". | |
| P5-APT-06 | Click "Send me a code" with everything empty. | The browser asks for the required fields. | |
| P5-APT-07 | Fill in name, email `juan1@...`, mobile `12`, tick the privacy box, and send. | "Enter a valid mobile number...". What you typed is still there. | |
| P5-APT-08 | Mobile `0917 123 4567`, untick the privacy box, send. | "Please agree to the privacy notice...". | |
| P5-APT-09 | Open "Privacy notice". | It names Bella Salon, the 12 months, and the Data Privacy Act of 2012. | |
| P5-APT-10 | Tick the box and send. | "Enter your code", the masked email (`j***@...`), "We hold this time until ..." about 10 minutes from now. No name or mobile on the page. | |
| P5-APT-11 | In another private window, open Ana's times for that Monday. | 09:00 is gone; with the 10-minute buffer, 09:30 is gone too (the Haircut and buffer end at 09:55). "Any available" still shows 09:00 if someone else at Main does Haircut. | |
| P5-APT-12 | Open the code email. | Subject "123456 is your code for Bella Salon" (your code); the details; "within 10 minutes". | |
| P5-APT-13 | Enter a wrong code. | "That code is not right. You can try 4 more times." | |
| P5-APT-14 | Click "send a new code" straight away. | "We just sent a code. Please wait a minute...". After a minute it works: a new email, and the first code no longer works. | |
| P5-APT-15 | Enter the newest code. | "Your appointment" with "Your appointment is confirmed. We emailed you...", Confirmed, the details, your name, email, and mobile. | |
| P5-APT-16 | Open the confirmation email and click "See, change, or cancel your appointment". | The same page. Copy its address for P5-LNK. | |
| P5-APT-17 | Look at the emails to Bella's people. | "New appointment: Haircut ..." to the **owner** (Main has no manager), with the customer's details. | |

### Second branch and alerts

| ID | Do this | Expect | Result |
|---|---|---|---|
| P5-BRA-01 | Open `http://bella-salon.localhost:5000/appointment/{the other branch's web address part}`. | Straight to its services: the direct branch link. | |
| P5-BRA-02 | Make an appointment there with Ben and confirm it. | The alert "New appointment" goes to **Bella's manager**, not the owner. | |
| P5-BRA-03 | On `http://demo2.localhost:5000/appointment`, choose Cebu. | Braces consultation is not listed (Quezon City only). | |

### Races and holds

| ID | Do this | Expect | Result |
|---|---|---|---|
| P5-RAC-01 | In two private windows (or two browsers), open the details page of the same free time with Ana. Send the first, then the second. | The second: "Sorry, that time was just taken..." with "Choose another time". | |
| P5-RAC-02 | Do P5-RAC-01 with "Any available" when two people at the branch do the service. | Both get a code: the second request goes to the other person. | |
| P5-RAC-03 | Hold a time and do not enter the code. After 10 minutes, open the code page. | "This request has expired. Please choose a time again." The time is offered again. | |
| P5-RAC-04 | Hold a time and enter a wrong code 5 times. | The fifth: "That code was wrong too many times, so we released the time..."; the time is offered again. | |
| P5-RAC-05 | Send 5 requests with the same email within an hour, then a sixth. | The sixth: "We have sent several codes to this email address in the last hour...". | |

### Changed addresses

| ID | Do this | Expect | Result |
|---|---|---|---|
| P5-TAM-01 | On a details page, change the time in the address to `T22:00` (after closing). | "Sorry, that time is no longer free..." and no form. | |
| P5-TAM-02 | Change it to a date last week. | The same. | |
| P5-TAM-03 | Replace Ana's ID in the address with Ben's (another branch). | "Not found". | |
| P5-TAM-04 | Open `/appointment/nowhere`. | "Not found". | |

### Private link

| ID | Do this | Expect | Result |
|---|---|---|---|
| P5-LNK-01 | Open the link from P5-APT-16 in a normal (non-private) window. | The appointment page; it works without signing in. | |
| P5-LNK-02 | Change one letter of the token. | "Not found". | |
| P5-LNK-03 | Open the same path on `http://demo1.localhost:5000`. | "Not found": a link works only on its own business's site. | |

### Contact form

| ID | Do this | Expect | Result |
|---|---|---|---|
| P5-CON-01 | On Bella's home page, send a message without choosing a branch. | The browser asks for the branch (or "Choose the branch your message is for."). | |
| P5-CON-02 | Choose the other branch, fill in the rest, tick the privacy box, send. | "Thank you. Your message was sent..."; refreshing does not send it again. The email "New message from ..." goes to Bella's manager; replying goes to the visitor. | |
| P5-CON-03 | On demo1's home page, send a message. | No branch list (one branch). The email goes to demo1's owner. | |
| P5-CON-04 | Use `<b>bold</b>` as the message. | The email shows it as plain text. | |

### Spam limits

| ID | Do this | Expect | Result |
|---|---|---|---|
| P5-SPM-01 | Fill in the contact form but leave the privacy box unticked, and send it 11 times within a minute. | The first 10: "Please agree to the privacy notice...". The 11th shows "Too many tries". A minute later it works again. | |

### Suspended business

| ID | Do this | Expect | Result |
|---|---|---|---|
| P5-SUS-01 | Open a details page on Bella's site. As super-admin, suspend Bella. Send the form. | "This site is temporarily unavailable"; no code email. The home page and private links show the same. Reactivate Bella. | |

### Phone

| ID | Do this | Expect | Result |
|---|---|---|---|
| P5-PHN-01 | In Chrome or Edge, press F12 and turn on the phone view (device toolbar), choose a phone, and make one appointment end to end on demo1. | Every step fits the screen without sideways scrolling; times and buttons are easy to tap. | |
| P5-PHN-02 | Once the dev environment has a real address (Phase 10), make one appointment on a real phone. | As P5-PHN-01, and the code field opens the number keyboard. The app finds the business by its address, so a phone cannot use the `*.localhost` addresses. | |

### Not practical by hand
Covered by automated tests: two requests for the same person and time sent at the very same moment (exactly one
wins), "Any available" under parallel requests, parallel wrong codes keeping the attempt limit, buffers that touch but
do not overlap, the honeypot field, and another business's service or staff ID in an address.

---

## Phase 6: Appointment management and follow-up

Admin side at `http://admin.localhost:5000` as **Bella's owner**, unless a test says otherwise. Bella Salon has Main
(Ana, Haircut) and a second branch (Ben, with Bella's manager), with the appointments from Phase 5. "The customer's
email" means the newest file for that address in `App_Data/emails/`.

### Calendar and list

| ID | Do this | Expect | Result |
|---|---|---|---|
| P6-CAL-01 | Open Calendar. | Main's day for today: a column per active staff member, the hours down the side, open hours white and the rest grey. | |
| P6-CAL-02 | Go to the date of a Phase 5 appointment with the arrows. | The appointment in Ana's column at its time: time, customer, and service. | |
| P6-CAL-03 | Switch to Week and choose Ana in Staff. | Seven days from Monday; only Ana's appointments, each with her name. | |
| P6-CAL-04 | Click an appointment. | The appointment window: when, service, staff, branch, customer, status, and its buttons. | |
| P6-LST-01 | Open Appointments. | Last week to 30 days ahead, soonest first, with status chips. | |
| P6-LST-02 | Try each filter: branch, staff, status, the dates, a part of a customer's name, and "Upcoming only". | The list follows each one. | |

### Changes by the business

| ID | Do this | Expect | Result |
|---|---|---|---|
| P6-NEW-01 | New appointment at Main: Haircut, Ana, a date, then click a free time. | The time chip is highlighted and fills the time. | |
| P6-NEW-02 | Leave the email empty and save. | "Enter a valid email address." | |
| P6-NEW-03 | Fill in the customer and save. | "The appointment was added..."; Confirmed in the list. The customer's email: "Confirmed: Haircut ..." with the private link. | |
| P6-NEW-04 | Another one with Ana at the same time, or before opening time. | "Ana has another appointment then..." or "Ana is not working then...". | |
| P6-NEW-05 | One for today, 10 minutes from now, typed by hand (for example 14:07). | Saved: no minimum notice or start-time step for the business. | |
| P6-MOV-01 | Open an appointment, "Change time or staff", pick another free time, save. | "The appointment was changed..."; the customer's email "Changed: ..." names the old time. | |
| P6-MOV-02 | Change it to someone at the branch who does not do the service. | They are not in the Staff list. | |
| P6-CAN-01 | Cancel an appointment with "Suggest new times" ticked. | "Cancelled by the business"; the customer's email lists up to 5 free times and "Choose a new time". | |
| P6-CAN-02 | Cancel another with it unticked. | The email has no times. | |
| P6-MRK-01 | Open an appointment that has started (a manual one from earlier today). | "No-show" and "Completed"; mark Completed, then No-show: the status follows. | |
| P6-MRK-02 | Open a future appointment. | No "Completed" or "No-show" buttons. | |
| P6-DEA-01 | On Staff, deactivate Ana while she has upcoming appointments. | Refused, with "See upcoming appointments", which opens the list filtered to Ana. | |

### Customers

| ID | Do this | Expect | Result |
|---|---|---|---|
| P6-CUS-01 | Open Customers. | Everyone who confirmed (or was added), with their number of appointments and latest date. | |
| P6-CUS-02 | Search part of a mobile number, then click a customer. | Their appointments, latest first; clicking one opens the appointment window. | |

### Private link (customer side, private window)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P6-LNK-01 | Open the private link of an appointment more than a day away. | "You can change the time or cancel online until ..." with both buttons. | |
| P6-LNK-02 | "Change the time", pick another date and time, then "Change to this time". | "Your appointment is changed..."; the email "Changed: ..." to the customer and an alert to the owner (Main) or the manager (other branch). | |
| P6-LNK-03 | "Cancel the appointment", then "Keep my appointment". | Back on the page, still Confirmed. | |
| P6-LNK-04 | "Cancel the appointment", then "Yes, cancel it". | "Your appointment is cancelled..."; Cancelled, no buttons. In the admin: "Cancelled by the customer". | |
| P6-LNK-05 | As owner, make an appointment for tomorrow morning (inside the 24-hour cutoff) and open its link. | "Online changes close 24 hours before the start." and the branch's contact. `.../change` says it cannot be changed online. | |

### Blocked time over appointments

| ID | Do this | Expect | Result |
|---|---|---|---|
| P6-BLK-01 | On Hours, block time over a confirmed appointment. | Not saved: the window lists the appointment with Change and Cancel. | |
| P6-BLK-02 | Cancel it from that list. | The list empties; the customer's email suggests times outside the blocked period. Save: the block is saved. | |
| P6-BLK-03 | Add a closed day on a date with an appointment, with all branches selected. | Refused with the list, as in P6-BLK-01. | |
| P6-BLK-04 | Add time off for Ana over her appointment, then for someone else at the same time. | Ana's is refused with the list; the other is saved. | |

### Follow-ups

| ID | Do this | Expect | Result |
|---|---|---|---|
| P6-FUP-01 | On the site, request a time and do not enter the code. After 10 minutes, open Follow-ups. | The request as "Not verified" with the service, person, and time asked for. | |
| P6-FUP-02 | Look for P6-CAN-01, P6-LNK-04, and a Phase 5 contact message. | "Cancelled by the business", "Cancelled by the customer", "Contact message". Confirmed and completed appointments are not listed. | |
| P6-FUP-03 | Click an entry, tick Contacted, choose an outcome, write a note, save. | The row shows "Contacted" and the outcome. | |
| P6-FUP-04 | Filter by kind and by "Not yet". | The list follows. | |
| P6-FUP-05 | Export CSV and open it in Excel. | The same rows, names with ñ shown right, your note in "Follow-up notes". | |
| P6-FUP-06 | As Bella's manager, open Follow-ups and Customers. | Only the manager's branch: no Main entries or Main-only customers. | |

### Super-admin

| ID | Do this | Expect | Result |
|---|---|---|---|
| P6-EXP-01 | As super-admin, open Bella on Clients and click "Export data". | A zip with `branches.csv`, `customers.csv`, and `appointments.csv`, only Bella's, times on Manila's clock. | |
| P6-EXP-02 | As Bella's owner, open `/super/clients/{Bella's ID}/export.zip`. | Access denied. | |
| P6-AUD-01 | As super-admin, open Bella's audit log. | Entries for the changes above, with no customer names. | |

### Not practical by hand
Covered by automated tests: two changes to the same time at the very same moment (exactly one wins, the other keeps
its old time), a reassign racing a customer's hold, a customer's move losing a race (nothing sent), the 12-month purge
(it runs every six hours on data older than a year), another branch's or business's appointment by ID, and a held
request counting as an appointment for blocked time until its 10 minutes run out.

---

## Phase 7: Notifications

Emails are still saved as files in `App_Data/emails/`, but now through the outbox: each one appears a moment
after the action (the background worker sends it), not during it. Use Bella Salon from Phase 6. For the reminder
and warning tests, start the app with shorter settings, in PowerShell before `dotnet run`:

```
$env:Reminders__HoursBefore = "1"
$env:Email__DailyWarningAt = "5"
```

Close that PowerShell window (or set both back to empty) when done; the normal values are 24 and 80.

### Every email goes through the outbox

| ID | Do this | Expect | Result |
|---|---|---|---|
| P7-OUT-01 | On Bella's site, request a time and open the code email. | Arrives within a few seconds. The header shows From `"Bella Salon" <no-reply@...>` and Reply-To Main's email (if Main has one). | |
| P7-OUT-02 | Enter the code. | The confirmation (From "Bella Salon", with "At Main, " and Main's address) and the "New appointment" alert to the owner or Main's manager (From EllieAppointment, Reply-To the customer). | |
| P7-OUT-03 | Cancel it through the private link. | "Cancelled" to the customer and a cancellation alert to the branch: both sides hear about it. | |
| P7-OUT-04 | Send a contact message, invite a branch manager, and use "Forgot password". | Each email arrives as before. | |
| P7-OUT-05 | Look at the database table `email_outbox` (for example in pgAdmin, as the owner role). | One row per email, status `Sent`, with empty recipient, subject, and bodies: nothing readable is kept. | |

### Reminders (with `Reminders__HoursBefore = 1`)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P7-REM-01 | As Bella's owner, add a new appointment for about 1 hour 30 minutes from now, with your test email. | Only the confirmation now. | |
| P7-REM-02 | Wait until less than an hour before it (the job runs every 5 minutes). | One email "Reminder: Haircut on ...", From "Bella Salon", with the branch name and address and "See, change, or cancel your appointment". | |
| P7-REM-03 | Open the reminder's link on Bella's site. | The same appointment page as the confirmation's link. The confirmation's link still works too. | |
| P7-REM-04 | Wait another 10 minutes. Restart the app and wait 10 more. | Still only one reminder. | |
| P7-REM-05 | Add an appointment 30 minutes from now. | Confirmation only, never a reminder (it was made inside the hour). | |
| P7-REM-06 | Repeat P7-REM-01, then as super-admin suspend Bella before the reminder is due. | The reminder arrives without a link, saying to call or email the branch. | |
| P7-REM-07 | Repeat P7-REM-01, then cancel Bella (super-admin) before the reminder is due. | No reminder. Reactivate Bella afterwards. | |

### Requests that ran out

| ID | Do this | Expect | Result |
|---|---|---|---|
| P7-EXP-01 | On Bella's site, request a time and do not enter the code. Wait 15 minutes. | One email "Not completed: your request for Haircut", with "Choose a time again" opening the times page of that service at that branch. | |
| P7-EXP-02 | Request a time, do not enter the code, and request another time with the same email right away. Wait 15 minutes. | Only one "Not completed" email, about the second time. | |
| P7-EXP-03 | Request a time and enter a wrong code 5 times. | The page says the time was released; no "Not completed" email later. | |

### Completed automatically

| ID | Do this | Expect | Result |
|---|---|---|---|
| P7-CMP-01 | As Bella's owner, add an appointment earlier today (a time that has already passed). Check it the next day, at least a day after its end. | Its status is Completed without anyone marking it. | |
| P7-CMP-02 | Open it and click No-show. | It becomes No-show and stays so. | |

### Daily warning and the super-admin page (with `Email__DailyWarningAt = 5`)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P7-WRN-01 | As super-admin, open `/super`. | An Emails box: sent today (UTC), waiting, and failed in the last 7 days. | |
| P7-WRN-02 | Cause at least 5 emails in one day (requests, contact messages). | One email "Email warning: 5 sent today" to each super-admin, and the number on `/super` shown in orange. | |
| P7-WRN-03 | Cause a few more. | No second warning that day (UTC). | |

### Real inbox (after the domain is verified in Resend)

| ID | Must be true | Result |
|---|---|---|
| P7-01 | Each email type arrives in a real inbox (not spam) with the right text, and shows the branch name and address where it should. | |
| P7-02 | Replying goes to the branch's address (customer emails) or the customer (alerts). | |
| P7-03 | With the internet unplugged for a few minutes, a request's code arrives once the connection is back (if still within the 10 minutes), and no email arrives twice. | |

### Not practical by hand
Covered by automated tests: retries after a growing wait up to 8 tries, giving up on a refused email, a code not
sent after its hold, four workers sending 20 emails with none sent twice, a crash mid-send leaving the email for the
next try, codes sent before other emails, the warning once per UTC day, a no-show marked at the same moment as the
automatic completion keeping its mark, and the app role being unable to read the outbox.

---

## Phase 8: Three designs and branding

Restart the app first: the demo data now has three businesses, one on each design. For the phone checks, use your
browser's developer tools (F12, then the phone icon) at a width of about 390 pixels, or open the site on your phone
if it is on the same network. Use Bella Salon from Phase 6 for the editor.

### The three demo sites

| ID | Do this | Expect | Result |
|---|---|---|---|
| P8-DEM-01 | Open `http://demo1.localhost:5000` (Demo Beauty Salon, one branch). | **Elegant:** serif headings, a split hero with the heading on the left, centered sections with thin lines, and services listed with dotted lines up to the price. Plum buttons on a warm off-white page. | |
| P8-DEM-02 | Open `http://demo2.localhost:5000` (Demo Dental Clinic, two branches). | **Fresh:** light and rounded, a soft tinted hero with the heading centered, services as rounded cards, and both branches (Quezon City and Cebu) as cards. Teal buttons. | |
| P8-DEM-03 | Open `http://demo3.localhost:5000` (Demo Barber Shop, one branch). | **Bold:** dark bands for the header, hero, about, and footer, uppercase headings with a short yellow bar under them, square corners, and services before the about section. Yellow buttons with black text. | |
| P8-DEM-04 | Put the three side by side. | They look clearly like three different sites, not one site in three colors. | |
| P8-DEM-05 | Each site at phone width. | No sideways scrolling, the header fits, text is readable, and buttons are easy to tap. | |
| P8-DEM-06 | On each site, click "Make an appointment" and go through to the code step (do not finish). | The appointment steps use the site's fonts, colors, button shape, and logo or name in the header. Same at phone width. | |
| P8-DEM-07 | On each home page, use the links in the header (Services, Branches or Visit us, Contact). | Each jumps to its section. The contact section shows the business's phone, email, and social links where set (demo3 has Instagram but no email). | |

### Designing a client's site (super-admin)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P8-ED-01 | Sign in as super-admin, open Clients > Bella Salon. | A "Website design" card with "Edit the website design". | |
| P8-ED-02 | Click it. | The editor on the left and a preview of Bella's real home page (her services and branches) on the right, Fresh design. | |
| P8-ED-03 | Choose Bold. In another tab open `http://bella-salon.localhost:5000`. | The preview changes to Bold within a moment. The live site is still Fresh. | |
| P8-ED-04 | Click "Phone" above the preview, then "Desktop". | The preview narrows to phone width and back. | |
| P8-ED-05 | Set the text color to `#cccccc` (background white). | A warning that the text is hard to read, with the contrast number. "Save and publish" shows the same message and saves nothing. | |
| P8-ED-06 | Click "Use the Bold design's colors". Then set the main color to a pale yellow such as `#ffe680`. | Accepted. In the preview, buttons stay readable (black text), and links and outlines are drawn darker so they still show on white. | |
| P8-ED-07 | Choose a PNG logo, a wide JPG hero picture, and an about picture. | Each says "New, shown in the preview" and appears in the preview. The logo replaces the business name in the header. | |
| P8-ED-08 | Choose a text file renamed to `.jpg`, then a picture over 8 MB. | Both refused: "The ... must be a JPG, PNG, or WebP image of at most 8 MB." | |
| P8-ED-09 | Fill in the hero heading, hero text, about heading, and about text (with a line break). Add a phone, an email, and a Facebook link. | The preview shows them; the line break is kept. | |
| P8-ED-10 | Type `http://facebook.com/x` as the Facebook link, then `javascript:alert(1)`. | Both refused: social links must be full `https://` addresses. Put the https link back. | |
| P8-ED-11 | Type `<b>Hello</b>` in the hero heading. | Shown as plain text with the angle brackets, not as bold. | |
| P8-ED-12 | Click "Save and publish". Reload Bella's live site. | "Saved. The client's site shows the new design now." The live site shows Bold with the logo, pictures, text, and contacts. | |
| P8-ED-13 | Back in the editor, choose Elegant and save. | The live site is Elegant, with the same colors, pictures, text, and contacts: switching keeps the branding. | |
| P8-ED-14 | Click Remove on the about picture, then "Undo changes". | The about picture is back in the editor and the preview; nothing changed on the live site. | |
| P8-ED-15 | Remove the about picture and save. | The live site has no about picture; the about text fills the space. | |
| P8-ED-16 | Open Audit (`/super/audit`). | Entries "Saved the site design: Elegant, colors ..." with the pictures added or removed. No picture contents or customer data. | |
| P8-ED-17 | Leave the editor open for more than 30 minutes without changes, then change something. | The preview shows the change, with all your earlier edits (the unsaved draft is kept for 30 minutes after the last change, and any change puts it back). | |

### New clients

| ID | Do this | Expect | Result |
|---|---|---|---|
| P8-NEW-01 | Clients > Add client: "Design Test", choosing the Elegant design. | Its site (`http://design-test.localhost:5000`) uses the Elegant design with its default colors. | |
| P8-NEW-02 | Add another client without touching the design. | It uses Fresh, the first design. | |

### Who can see what

| ID | Do this | Expect | Result |
|---|---|---|---|
| P8-ACC-01 | Sign in as Bella's owner and open `http://admin.localhost:5000/super/clients/{Bella's id}/design` (copy the id from the super-admin's address bar). | "Access denied". Owners and branch managers have no design editor. | |
| P8-ACC-02 | Copy the preview frame's address from the editor (right-click the preview, "Open frame in new tab"), then open it signed out, or as an owner. | Sign-in page (signed out) or "Access denied" (owner). | |
| P8-ACC-03 | Open `http://demo1.localhost:5000/theme/theme.css` and `http://demo3.localhost:5000/theme/theme.css`. | Each holds only that site's colors. `http://admin.localhost:5000/theme/theme.css` is "Not found". | |
| P8-ACC-04 | Suspend Bella, open her site, then reactivate her. | The friendly "unavailable" page while suspended; after reactivating, the site shows its saved design again. | |

### Not practical by hand
Covered by automated tests: 2,000 random color choices all produce readable text, links, and buttons; a preview
address with another client's ID or a wrong token is "Not found", and ends when the editor closes; the preview's
cache key holds the client ID; the app's own database role can read but not change a client's design, and reads only
its own client's; pictures are stored under `{clientId}/branding/`, resized (never enlarged), and the replaced file is
deleted after saving (and a new file deleted if the save fails); the theme files are cached by browsers until the
next save.

---

## Phase 8b: Client posts

Restart the app first: the demo businesses now have Posts switched on, with two published posts and a draft each.
Use Bella Salon from Phase 6 for writing posts (you need its owner and a branch manager). Have two or three photos
ready (JPG or PNG under 2 MB), one photo over 2 MB, and a PDF or text file renamed to `fake.jpg`.

### The demo sites

| ID | Do this | Expect | Result |
|---|---|---|---|
| P8b-DEM-01 | Open `http://demo1.localhost:5000`, `demo2`, and `demo3`. | Each home page has a "Latest posts" section with two cards ("Holiday opening hours" first) and an "All posts" link, and the header has a "Posts" link. The draft "New services coming soon" is not shown. | |
| P8b-DEM-02 | On each site, click "Posts", then open "Book your appointment online". | The Posts page lists both posts. The post page shows the title, the date, a subheading "How it works", a list of three steps, **confirmed** in bold, a "Make an appointment" button, and "← All posts". The cards and post page match each site's design (Elegant serif and centered, Fresh rounded cards, Bold dark and uppercase). | |
| P8b-DEM-03 | The Posts page and a post page at phone width. | One column of cards, no sideways scrolling, text readable. | |
| P8b-DEM-04 | Open `http://demo1.localhost:5000/sitemap.xml` and `/robots.txt`. | The sitemap lists the home page, `/appointment`, `/posts`, and the two published posts (not the draft), all on `demo1.localhost`. robots.txt names the sitemap and disallows `/my-appointment/` and `/confirm/`. | |

### Switching Posts on (super-admin)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P8b-MOD-01 | As Bella's owner, look at the admin menu. Open `http://bella-salon.localhost:5000/posts`. | No "Posts" in the menu. The site address is "Not found". | |
| P8b-MOD-02 | As the super-admin: Clients > Bella Salon > Modules. Switch "Posts" on, leave the space empty, "Save modules". | Saved. The card says "Used now: 0.0 MB. Leave empty for the default, 200 MB." The audit log has "Posts on, picture space the default." | |
| P8b-MOD-03 | Reload Bella's owner admin. | "Posts" is in the menu. Opening it shows "No posts yet" and "Picture space used: 0.0 of 200 MB." | |

### Writing a post (Bella's owner)

| ID | Do this | Expect | Result |
|---|---|---|---|
| P8b-WRI-01 | Posts > "New post". Title "Summer promo", text with a `## Half price` line, a blank line, `**All** cuts until *Sunday*.`, and a line `<script>alert(1)</script>`. "Save draft". | The editor opens the saved draft with a "Draft" chip, "Address on your site: /posts/summer-promo (it follows the title…)", and a preview on the right showing the subheading, bold and italic text, the `<script>` line as plain characters, and "Draft: not on your site yet". No alert box appears anywhere. | |
| P8b-WRI-02 | Open `http://bella-salon.localhost:5000/posts/summer-promo`. | "Not found": drafts are never public. | |
| P8b-WRI-03 | "Add pictures" and choose two photos at once. | Both appear with thumbnails and sizes; the first has a "Cover" chip. "Pictures (2 of 10)". The preview shows the cover big at the top and the second picture in a gallery below the text. | |
| P8b-WRI-04 | Add the photo over 2 MB, then `fake.jpg`. | Each is refused with "A picture must be a JPG, PNG, or WebP image of at most 2 MB." (the big one also says its size). Nothing is added. | |
| P8b-WRI-05 | On the second picture: type a description and "Save description", use the up arrow, then "Make cover". | Each change saves at once and the preview follows: the second picture is now first and the cover. | |
| P8b-WRI-06 | Change the title to "Summer sale", "Save draft". | The address becomes `/posts/summer-sale`. | |
| P8b-WRI-07 | Change the text without saving and look at the preview. | "Your unsaved changes are not in the preview yet." Then "Publish". | |
| P8b-WRI-08 | After publishing, look at the editor and the site. | The chip says "Published"; the address is "fixed since the post was first published". The post is on Bella's home page, the Posts page, and its own page with your latest text and pictures, in Bella's design. | |
| P8b-WRI-09 | Change the title to "Summer sale 2" and "Save changes". | The site shows the new title at once; the address stays `/posts/summer-sale`. | |
| P8b-WRI-10 | On the post page, view the page source (Ctrl+U). | The head has a description, a canonical link, `og:title`, `og:description`, `og:image` (the cover), and `article:published_time`. | |
| P8b-WRI-11 | "Unpublish", confirm. | The post is a draft again and "Not found" on the site; the home page no longer shows it. Publish it again: it comes back with its first date. | |
| P8b-WRI-12 | Add 11 or more posts (titles only are fine) and publish them. Open the site's Posts page. | 9 posts a page, "Older posts" and "Page 1 of 2"; page 2 has "Newer posts". | |
| P8b-WRI-13 | Remove a picture, then delete a post with pictures. | Each asks first. The picture space used goes down. The deleted post is gone from the list and the site. | |

### Who can see what

| ID | Do this | Expect | Result |
|---|---|---|---|
| P8b-ACC-01 | Sign in as Bella's branch manager. Open `http://admin.localhost:5000/admin/posts`. | No "Posts" in the menu; the address gives "Access denied". | |
| P8b-ACC-02 | As another business's owner, open Bella's editor address (`/admin/posts/{id}`, copied from Bella's owner) and `/admin/posts/{id}/preview`. | "That post no longer exists" and "Not found". | |
| P8b-ACC-03 | Right-click a picture on Bella's published post, "Open image in new tab", then change the host to `demo1.localhost:5000`. | "Not found": pictures answer only on their own business's site. | |
| P8b-ACC-04 | As the super-admin, switch Posts off for Bella. | The site's post pages, Posts page, and pictures are "Not found", the home page has no posts section, and the owner's menu has no "Posts" (the page says Posts are not switched on). Switch it on again: everything is back. | |

### Not practical by hand
Covered by automated tests: the upload limit of 20 pictures a minute per business; a picture of exactly 2 MB is
accepted and one byte more refused; HTML saved with a `.jpg` name is refused; the picture space refusing a picture
that would go over it; two saves of the same post at the same moment (the second is told to reload); the database
refusing a picture attached to another business's post; files deleted when a save fails; `javascript:` and `data:`
links staying plain text.

---

## Phase 9: Hardening and quality

Restart the app first. Use Bella Salon from Phase 6 (you need its owner) and a customer who has made an appointment.
For P9-BAK, Docker must be running.

### Security and errors

| ID | Do this | Expect | Result |
|---|---|---|---|
| P9-SEC-01 | On `http://demo1.localhost:5000`, open the browser's developer tools > Network, reload, and click the page request. | The response headers include `Content-Security-Policy` (with `script-src 'self' 'nonce-...'`), `X-Content-Type-Options: nosniff`, and a `Referrer-Policy`. The page works as before. | |
| P9-SEC-02 | Sign in to the admin area, stop the app, start it again, and reload the admin page. | You are still signed in (the keys survived the restart). | |
| P9-SEC-03 | Open `http://demo1.localhost:5000/no-such-page` and `http://admin.localhost:5000/no-such-page`. | The first shows "Page not found" in demo1's design with its header and footer; the second a plain "Page not found". Neither shows technical details. | |
| P9-SEC-04 | Look at the app's console log while opening a private appointment link (`/my-appointment/...`). | The logged address shows the path without the token, and the line names the client. No customer name, email, or mobile appears. | |

### Privacy

| ID | Do this | Expect | Result |
|---|---|---|---|
| P9-PRI-01 | On Bella's site, follow "Privacy policy" and "Terms of use" in the footer. | Both pages open in Bella's design with Bella's name and contact details. | |
| P9-PRI-02 | As Bella's owner: Customers > open a customer > "Download data". | A file downloads with the customer's details, appointments, and messages. The audit log has an entry that does not name the customer. | |
| P9-PRI-03 | On the same customer, "Erase details" and confirm. | The customer is gone from Customers. Their appointments are still in the calendar, without the name, email, and mobile. | |
| P9-PRI-04 | As a branch manager, open a customer. | No "Download data" or "Erase details" (owner only). | |
| P9-PRI-05 | As the super-admin, cancel a test client. Open its page. | It says when its data can be erased (90 days after cancelling) and "Erase data" is not offered yet. | |

### Backups

| ID | Do this | Expect | Result |
|---|---|---|---|
| P9-BAK-01 | `pwsh scripts/backup-local.ps1` | It prints `backup: /backups/ellieappointment_local-...`. The folder `backups/` has a new folder with `db.dump`, `files.tar.gz`, `keys.tar.gz`, `manifest`, and `SHA256SUMS`. `git status` does not show `backups/`. | |
| P9-BAK-02 | `pwsh scripts/backup-local.ps1 -Action Check` | It lists each table's row count, says the last migration, files, and keys are "ok", and ends with "restore check: passed". No `ellieappointment_local_restorecheck` database is left behind. | |
| P9-BAK-03 | Add a line to the drill log in `docs/backups.md` with today's date and the result. | | |

### Search engines and keyboard

| ID | Do this | Expect | Result |
|---|---|---|---|
| P9-SEO-01 | On `http://demo2.localhost:5000` (two branches), view the page source. | The head has a description, `<link rel="canonical" href="http://demo2.localhost:5000/">`, `og:title`, `og:url`, and a `application/ld+json` block with two `LocalBusiness` entries named "{business} - {branch}", with each branch's address, phone, and opening hours. | |
| P9-SEO-02 | As the super-admin, set a hero text for demo1 and save. View demo1's page source. | The description is the start of the hero text. | |
| P9-SEO-03 | Start an appointment and reach "Your details". View the page source. | `<meta name="robots" content="noindex">`. | |
| P9-KEY-01 | On each demo site, click the address bar, then press Tab. | "Skip to content" appears at the top left. Enter jumps past the header to the page's content. | |
| P9-KEY-02 | Keep pressing Tab through the home page and the appointment steps, in all three designs. | Every link, button, time, and field shows a clear ring when reached; you can make a whole appointment with the keyboard only. | |

### Not practical by hand
Covered by automated tests: every endpoint needs a permission or is on the reviewed public list; a restore brings back
the row-level security rules, grants, and the double-booking constraint, and refuses an existing database, a
non-empty folder, or a damaged backup; pruning keeps 14 daily and 12 monthly backups of one database only; the
queries use their indexes; the times page under load; the cached sitemap cleared only for the client that changed; a
business name with `</script>` in it cannot break the search data; every public page has one main heading, picture
text, and unique element IDs.

## Phase 10: Deploy, custom domains, and pilot (not built yet)

| ID | Must be true | Result |
|---|---|---|
| P10-01 | `develop` deploys only to dev and `main` only to prod, and only when tests pass. Migrations run first. | |
| P10-02 | Dev cannot open prod's database. | |
| P10-03 | Every address uses HTTPS, including a client's own domain. Unverified domains get no certificate. | |
| P10-04 | No demo data on the server, and the main address shows the marketing page, not the sign-in. | |
| P10-05 | Restarting the server does not sign everyone out, and the sign-in limit counts each visitor separately. | |
| P10-06 | Uptime and error alerts reach you. | |
| P10-07 | The Phase 2 tests pass on the dev server with real email. | |
| P10-08 | A real customer of the pilot client makes an appointment on the live site. | |
