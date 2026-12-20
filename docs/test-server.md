# Household test server

A second computer on the home network (the laptop) runs the app. Pushing `develop` to GitHub updates it.

```
git push -> GitHub checks (build, tests, scans) -> images saved in GitHub -> laptop backs up, updates, restarts
```

| File | What it does |
|---|---|
| `.github/workflows/ci-cd.yml` | The pipeline: three jobs, each starting only if the one before passed |
| `Dockerfile` | Packs the app into an image, plus a second image that updates the database |
| `deploy/docker-compose.test.yml` | What runs on the laptop: database, app, test inbox |
| `deploy/deploy.ps1` | The steps of one deployment |

## Set up once

### On GitHub
1. Create an empty **private** repository. Keep it private: a public one could let strangers run code on the laptop.
2. On your PC, in the project folder:
   ```
   git remote add origin <repository address>
   git push -u origin develop
   git push origin main
   ```
3. **Settings > Secrets and variables > Actions > Secrets**: add `DB_OWNER_PASSWORD`, `DB_APP_PASSWORD`, and
   `DB_SYSTEM_PASSWORD`. Each is at least 16 letters and digits, no symbols. Make one with
   `[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))` in PowerShell.

### On the laptop (Windows)
1. Install Docker Desktop, and turn on **Start Docker Desktop when you sign in** in its settings.
2. Install Git and PowerShell 7: `winget install Git.Git Microsoft.PowerShell`
3. On GitHub: **Settings > Actions > Runners > New self-hosted runner > Windows**, and run the commands shown.
   When `config.cmd` asks for extra labels, enter `ellie-test`. Answer **No** to running it as a service: a service
   account cannot use Docker Desktop.
4. Start it with `.\run.cmd` and leave the window open. To start it automatically, put a shortcut to `run.cmd` in the
   folder that opens with `shell:startup`.
5. On GitHub: **Settings > Secrets and variables > Actions > Variables**: add `DEPLOY_TEST` with the value `true`.
6. **Actions > CI/CD > Run workflow**, on `develop`.

### The first super-admin
On the laptop, after the first deployment:
```
docker exec ellieappointment-test-app-1 dotnet EllieAppointment.Web.dll create-super-admin you@example.com
```
Open the printed link in the laptop's browser.

## Every day
Commit, then `git push`. Watch the run under **Actions**. If the laptop is off, the deployment waits for it (GitHub
gives up after a day).

## Testing

| Address, on the laptop | What it is |
|---|---|
| `http://demo1.localhost:5000` | Beauty salon |
| `http://demo2.localhost:5000` | Dental clinic (two branches) |
| `http://demo3.localhost:5000` | Barber shop |
| `http://admin.localhost:5000/admin/login` | Business owner sign-in |
| `http://admin.localhost:5000/super/login` | Super-admin sign-in |
| `http://localhost:8025` | Test emails, newest at the bottom |

Another computer on the network needs ports 5000 and 8025 opened on the laptop, and port 5000 forwarded, because the
`.localhost` names always mean "this computer". On the laptop, as Administrator (the network must be Private):
```
New-NetFirewallRule -DisplayName "EllieAppointment testing" -Direction Inbound -Action Allow -Protocol TCP -LocalPort 5000,8025 -Profile Private -RemoteAddress LocalSubnet
```
On the other computer, as Administrator, with the laptop's address:
```
netsh interface portproxy add v4tov4 listenaddress=127.0.0.1 listenport=5000 connectaddress=<laptop IP> connectport=5000
netsh interface portproxy add v6tov4 listenaddress=::1 listenport=5000 connectaddress=<laptop IP> connectport=5000
```
Phones cannot use these addresses.

## Limits
- This is not a real server. It runs in Development mode over plain HTTP, and the inbox shows every email, including
  sign-in links, to anyone who can reach it. Use it at home only, with made-up data.
- **Rolling back:** open an earlier successful run and choose **Re-run all jobs**. If that version's database was
  different, also restore the matching backup from `ellie-test-backups` in the laptop user's folder (the last 10 are
  kept).
- Changing `DB_OWNER_PASSWORD` later does not change it inside the existing database.
- To start over with an empty database, on the laptop (this deletes all test data):
  `docker rm -f ellieappointment-test-app-1 ellieappointment-test-inbox-1 ellieappointment-test-db-1` then
  `docker volume rm ellieappointment-test_db-data ellieappointment-test_app-data`.
- GitHub's free plan has monthly limits on build minutes and stored files. Check **Settings > Billing** now and then.
