# Backups and restore

How EllieAppointment environments are backed up, and how to bring one back. The scripts are in `scripts/backup/`; they
are POSIX `sh` and run in the `postgres:18-alpine` image, so they behave the same on any Linux server and locally.

## What a backup holds

One backup is one folder, `{database}-{UTC time}` (for example `ellieappointment_prod-20261211T180000Z`):

| File | What | Why |
|---|---|---|
| `db.dump` | The whole database (`pg_dump` custom format): every client's data, accounts, payments, audit log, outbox | |
| `files.tar.gz` | The app's `Storage:Root`: receipts, staff photos, branding pictures, post pictures | The database only points at these files |
| `keys.tar.gz` | The app's `DataProtection:KeysPath` | Without them, everyone is signed out and emailed invite and password-reset links stop working |
| `manifest` | Database name, time, PostgreSQL versions, last migration, file and key counts | Lets a restore be checked |
| `SHA256SUMS` | Checksums of the four files above | A damaged or half-copied backup is refused |

A backup holds personal data, password hashes, authenticator keys, and the Data Protection keys. Treat it like the
production database: the scripts create it readable by its owner only, and any copy off the server must be encrypted.

The backup uses the **owner (Migrations) login**. The app and system logins are limited by row-level security, and
`pg_dump` refuses to work under it.

## The scripts

| Script | Does |
|---|---|
| `backup.sh` | Makes one backup in `BACKUP_DIR`, then runs `prune.sh` |
| `prune.sh` | Keeps the newest `KEEP_DAILY` (14) backups and the first backup of each of the newest `KEEP_MONTHLY` (12) months, for one database |
| `restore.sh <folder>` | Restores a backup into a new database and empty folders. Never overwrites anything |
| `restore-check.sh <folder>` | Restores into a scratch database `{database}_restorecheck` and temporary folders, checks the last migration and the file and key counts against the manifest, prints row counts, and removes the copy |

Environment: the standard PostgreSQL variables `PGHOST`, `PGPORT`, `PGUSER`, `PGPASSWORD`, `PGDATABASE`, plus
`STORAGE_DIR`, `KEYS_DIR`, `BACKUP_DIR`, and for a restore `TARGET_DATABASE` and `OWNER_ROLE`. Each script's header
lists what it needs.

## How it is tested

- **Every test run** (`BackupScriptTests` in the Infrastructure tests): a database with the real migrations, two
  clients with appointments, files and keys is backed up and restored. The test checks that every table has the same
  row count, that the row-level security policies, grants, constraints (including the double-booking exclusion
  constraint), indexes, and functions are the same, that the files and keys are identical, and that the app login on the
  restored database still sees only its own client. It also checks that a restore refuses an existing database, a
  non-empty folder, and a damaged backup, that the restore check cleans up after itself, and that pruning keeps the
  right backups.
- **Locally:** `pwsh scripts/backup-local.ps1` makes a backup of `ellieappointment_local` into `backups/`
  (git-ignored), and `pwsh scripts/backup-local.ps1 -Action Check` restores the newest one into a scratch database and
  checks it.

### Restore drills

| Date | Environment | Backup | Result |
|---|---|---|---|
| 2026-12-11 | local | `ellieappointment_local-20261211T141205Z` | Passed: last migration matched, 29 tables restored, 1 key restored (no uploads locally yet) |

Add a line after every drill. On the server, the weekly `restore-check.sh` run counts as a drill; a full restore onto a
new server (below) should be done once before the first real client and then once a year.

## Schedule (set up in Phase 10)

Hosting is chosen in Phase 10, so the schedule is not running yet. The plan:

- **Daily at 02:00 Manila time**, `backup.sh` for each environment (prod and dev), from the host's cron or a systemd
  timer, using the image and network of the production compose file:

  ```sh
  docker run --rm --network ellieappointment_prod \
    --env-file /etc/ellieappointment/backup-prod.env \
    -v /srv/ellieappointment/scripts/backup:/scripts:ro \
    -v /srv/ellieappointment/prod/files:/data/files:ro \
    -v /srv/ellieappointment/prod/keys:/data/keys:ro \
    -v /srv/backups:/backups \
    postgres:18-alpine sh /scripts/backup.sh
  ```

  `backup-prod.env` holds `PGHOST`, `PGUSER`, `PGPASSWORD` (the owner login), `PGDATABASE=ellieappointment_prod`,
  `STORAGE_DIR=/data/files`, `KEYS_DIR=/data/keys`, `BACKUP_DIR=/backups`, readable by root only.
- **Weekly**, `restore-check.sh` on the newest backup, with its output kept in the log.
- **Off the server:** after each backup, copy the new folder, encrypted, to storage at another provider or region
  (for example object storage). A backup that lives only on the server it protects is lost with that server.
- **Failures must be seen:** a non-zero exit from the backup, the copy, or the check must alert the super-admin (with
  the monitoring chosen in 10.6).

With a managed PostgreSQL, the provider's own daily backups and point-in-time recovery are an extra layer, not a
replacement: they hold neither the files nor the keys, and they restore only inside that provider.

## Restoring an environment

For a real restore, for example after losing the server or a bad data change:

1. **Stop the app**, so nothing writes while you restore.
2. **Keep what is there:** rename the damaged database (`ALTER DATABASE ellieappointment_prod RENAME TO
   ellieappointment_prod_broken;`) and move the files and keys folders aside. The restore never overwrites.
3. **Pick the backup** and copy it onto the server if it came from off-site storage (decrypt it first).
4. **Run the restore** with a login that may create databases and roles, keeping the original database name (the
   migrations name the app's roles after it):

   ```sh
   docker run --rm --network ellieappointment_prod \
     -e PGHOST=... -e PGUSER=... -e PGPASSWORD=... \
     -e OWNER_ROLE=<the Migrations login> \
     -e STORAGE_DIR=/data/files -e KEYS_DIR=/data/keys \
     -v /srv/ellieappointment/scripts/backup:/scripts:ro \
     -v /srv/ellieappointment/prod/files:/data/files \
     -v /srv/ellieappointment/prod/keys:/data/keys \
     -v /srv/backups:/backups:ro \
     postgres:18-alpine sh /scripts/restore.sh /backups/ellieappointment_prod-20261211T180000Z
   ```

   `OWNER_ROLE` must be the login migrations run as, so later migrations can change the tables.
5. **On a new server only:** the restore creates the roles `ellieappointment_prod_app` and
   `ellieappointment_prod_system` without a login. Give them their passwords (the ones in the app's environment, or new
   ones you then put there):
   `ALTER ROLE ellieappointment_prod_app LOGIN PASSWORD '...';` and the same for `_system`.
6. **Check the folders' owner:** the files keep the owner they had when backed up. If the app's container runs as a
   different user on the new server, `chown -R` the files and keys folders to it.
7. **Start the app.** Startup refuses an app or system login that could get around row-level security. Pending
   migrations, if the backup is older than the app version, run in the pipeline as usual.
8. **Check:** sign in as the super-admin, open a client's site, open a staff photo and a receipt, and look at the
   audit log's latest entries to see how far back the data goes.
9. **Tell the affected clients** if appointments made after the backup were lost. If the damaged database still opens,
   its appointments and audit log show what changed after the backup time.
10. Drop the renamed database once you are sure it is no longer needed.
