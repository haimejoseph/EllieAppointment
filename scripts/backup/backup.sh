#!/bin/sh
# One backup of an EllieAppointment environment: the database, the uploaded files (receipts, staff photos, branding,
# post pictures), and the Data Protection keys, in a new folder BACKUP_DIR/{database}-{UTC time} with a manifest and
# SHA256SUMS. Older backups are then pruned (prune.sh). See docs/backups.md.
#
# Run it where pg_dump has the server's major version: the postgres:18-alpine image. It uses the owner (Migrations)
# login, because pg_dump refuses to read tables under row-level security, which limits the app and system logins.
#
# Environment:
#   PGHOST, PGPORT, PGUSER, PGPASSWORD, PGDATABASE   the owner login and the database
#   STORAGE_DIR   the app's Storage:Root
#   KEYS_DIR      the app's DataProtection:KeysPath
#   BACKUP_DIR    where backups are kept
#   KEEP_DAILY, KEEP_MONTHLY   see prune.sh
set -eu

: "${PGDATABASE:?Set PGDATABASE to the database to back up}"
: "${STORAGE_DIR:?Set STORAGE_DIR to the app's Storage:Root}"
: "${KEYS_DIR:?Set KEYS_DIR to the app's DataProtection:KeysPath}"
: "${BACKUP_DIR:?Set BACKUP_DIR to the folder that keeps the backups}"

# A missing folder usually means a wrong mount, and a backup without the files would look complete.
for folder in "$STORAGE_DIR" "$KEYS_DIR"; do
    if [ ! -d "$folder" ]; then
        echo "backup: $folder does not exist" >&2
        exit 1
    fi
done

# Backups hold personal data, password hashes, authenticator keys, and the Data Protection keys.
umask 077
mkdir -p "$BACKUP_DIR"

name="$PGDATABASE-$(date -u +%Y%m%dT%H%M%SZ)"
work="$BACKUP_DIR/.partial-$name"
trap 'rm -rf "$work"' EXIT
mkdir "$work"

pg_dump --format=custom --compress=6 --file="$work/db.dump"
tar -czf "$work/files.tar.gz" -C "$STORAGE_DIR" .
tar -czf "$work/keys.tar.gz" -C "$KEYS_DIR" .

{
    echo "format=1"
    echo "database=$PGDATABASE"
    echo "created_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
    echo "server_version=$(psql --no-psqlrc -Atc 'SHOW server_version')"
    echo "pg_dump_version=$(pg_dump --version)"
    echo "last_migration=$(psql --no-psqlrc -Atc 'SELECT max(migration_id) FROM "__EFMigrationsHistory"')"
    echo "files=$(find "$STORAGE_DIR" -type f | wc -l | tr -d ' ')"
    echo "keys=$(find "$KEYS_DIR" -type f | wc -l | tr -d ' ')"
} > "$work/manifest"

(cd "$work" && sha256sum db.dump files.tar.gz keys.tar.gz manifest > SHA256SUMS)

# The rename makes the backup appear complete or not at all.
mv "$work" "$BACKUP_DIR/$name"
echo "backup: $BACKUP_DIR/$name"

sh "$(dirname "$0")/prune.sh"
