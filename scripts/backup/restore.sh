#!/bin/sh
# Restores one backup made by backup.sh: a new database, the uploaded files, and the Data Protection keys.
# Never overwrites: the database must not exist and both folders must be empty or missing. See docs/backups.md.
#
# Usage: restore.sh <backup folder>
#
# Environment:
#   PGHOST, PGPORT, PGUSER, PGPASSWORD   a login that may create databases and roles
#   TARGET_DATABASE   the new database (default: the backed-up database's name). Use the same name for a real
#                     restore: migrations name the app's roles after the database.
#   OWNER_ROLE        the role that owns the restored tables, which must be the role migrations run as
#                     (default: the login itself)
#   STORAGE_DIR, KEYS_DIR   where the files and keys go
set -eu

backup="${1:?Usage: restore.sh <backup folder>}"
: "${STORAGE_DIR:?Set STORAGE_DIR to the app's Storage:Root}"
: "${KEYS_DIR:?Set KEYS_DIR to the app's DataProtection:KeysPath}"

if ! (cd "$backup" && sha256sum -c SHA256SUMS > /dev/null); then
    echo "restore: $backup is damaged or incomplete (SHA256SUMS does not match)" >&2
    exit 1
fi

source_database=$(sed -n 's/^database=//p' "$backup/manifest")
target="${TARGET_DATABASE:-$source_database}"
owner="${OWNER_ROLE:-$(psql --no-psqlrc -d postgres -Atc 'SELECT current_user')}"

# Names go into SQL as identifiers; this also keeps them within PostgreSQL's 63 characters with the role suffix.
if ! echo "$target" | grep -Eq '^[a-z][a-z0-9_]{0,54}$'; then
    echo "restore: '$target' is not a valid database name (lowercase letters, digits, underscores)" >&2
    exit 1
fi

exists=$(psql --no-psqlrc -d postgres -Atv target="$target" <<'SQL'
SELECT count(*) FROM pg_database WHERE datname = :'target';
SQL
)
if [ "$exists" != "0" ]; then
    echo "restore: database $target already exists; drop or rename it first" >&2
    exit 1
fi

for folder in "$STORAGE_DIR" "$KEYS_DIR"; do
    if [ -d "$folder" ] && [ -n "$(ls -A "$folder")" ]; then
        echo "restore: $folder is not empty" >&2
        exit 1
    fi
done

# The row-level security policies and grants in the dump name the roles of the backed-up database. Roles belong to
# the server, not the database, so a new server needs them first; they get a login password afterwards.
psql --no-psqlrc -d postgres -v ON_ERROR_STOP=1 -q -v target="$target" -v owner="$owner" \
    -v app="${source_database}_app" -v system="${source_database}_system" <<'SQL'
SELECT format('CREATE ROLE %I NOLOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE', role)
FROM (VALUES (:'app'), (:'system')) AS roles(role)
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = role)
\gexec
CREATE DATABASE :"target" OWNER :"owner";
SQL

pg_restore --dbname="$target" --no-owner --role="$owner" --exit-on-error --single-transaction "$backup/db.dump"

psql --no-psqlrc -d "$target" -v ON_ERROR_STOP=1 -q -v target="$target" \
    -v app="${source_database}_app" -v system="${source_database}_system" <<'SQL'
GRANT CONNECT ON DATABASE :"target" TO :"app", :"system";
SQL

mkdir -p "$STORAGE_DIR" "$KEYS_DIR"
tar -xzf "$backup/files.tar.gz" -C "$STORAGE_DIR"
tar -xzf "$backup/keys.tar.gz" -C "$KEYS_DIR"

echo "restore: database $target, $(find "$STORAGE_DIR" -type f | wc -l | tr -d ' ') files, $(find "$KEYS_DIR" -type f | wc -l | tr -d ' ') keys"
if [ "$target" != "$source_database" ]; then
    echo "restore: note: $target uses the roles of $source_database; use it for checks only"
fi
