#!/bin/sh
# Proves a backup restores: restores it into a scratch database ({database}_restorecheck) and temporary folders on the
# same server, compares the restored database and files with the manifest, prints each table's row count, and removes
# the scratch copy. Exits non-zero when anything does not match. See docs/backups.md.
#
# Usage: restore-check.sh <backup folder>
# Environment: PGHOST, PGPORT, PGUSER, PGPASSWORD (a login that may create databases), as for restore.sh.
set -eu

backup="${1:?Usage: restore-check.sh <backup folder>}"
source_database=$(sed -n 's/^database=//p' "$backup/manifest")
scratch="${source_database}_restorecheck"
folders=$(mktemp -d)

export TARGET_DATABASE="$scratch"
export STORAGE_DIR="$folders/files"
export KEYS_DIR="$folders/keys"

drop_scratch() {
    psql --no-psqlrc -d postgres -q -v scratch="$scratch" <<'SQL'
SET client_min_messages = warning;
DROP DATABASE IF EXISTS :"scratch" WITH (FORCE);
SQL
}

# The scratch name is reserved for this check, so a copy left by an interrupted run may go.
drop_scratch
trap 'drop_scratch; rm -rf "$folders"' EXIT

sh "$(dirname "$0")/restore.sh" "$backup"

failed=0
check() {
    if [ "$2" = "$3" ]; then
        echo "check: $1 $2 ok"
    else
        echo "check: $1 expected $2, restored $3" >&2
        failed=1
    fi
}

manifest() { sed -n "s/^$1=//p" "$backup/manifest"; }

check "last migration" "$(manifest last_migration)" \
    "$(psql --no-psqlrc -d "$scratch" -Atc 'SELECT max(migration_id) FROM "__EFMigrationsHistory"')"
check "files" "$(manifest files)" "$(find "$STORAGE_DIR" -type f | wc -l | tr -d ' ')"
check "keys" "$(manifest keys)" "$(find "$KEYS_DIR" -type f | wc -l | tr -d ' ')"

echo "rows per table:"
psql --no-psqlrc -d "$scratch" -At -F ' ' <<'SQL'
SELECT format('SELECT %L, count(*) FROM %I', tablename, tablename)
FROM pg_tables WHERE schemaname = 'public' ORDER BY tablename
\gexec
SQL

if [ "$failed" -ne 0 ]; then
    echo "restore check: FAILED for $backup" >&2
    exit 1
fi
echo "restore check: passed for $backup"
