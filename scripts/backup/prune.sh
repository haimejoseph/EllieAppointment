#!/bin/sh
# Deletes old backups of PGDATABASE in BACKUP_DIR. Keeps the newest KEEP_DAILY backups (default 14) and the first
# backup of each of the newest KEEP_MONTHLY months (default 12). Other databases' backups in the same folder are left
# alone, and so is anything not named like a backup.
set -eu

: "${PGDATABASE:?Set PGDATABASE to the database whose backups to prune}"
: "${BACKUP_DIR:?Set BACKUP_DIR to the folder that keeps the backups}"
keep_daily="${KEEP_DAILY:-14}"
keep_monthly="${KEEP_MONTHLY:-12}"

if [ "$keep_daily" -lt 1 ] || [ "$keep_monthly" -lt 0 ]; then
    echo "prune: KEEP_DAILY must be at least 1 and KEEP_MONTHLY at least 0" >&2
    exit 1
fi

# Names are {database}-{yyyymmddThhmmssZ}, so sorting by name sorts by time.
backups=$(cd "$BACKUP_DIR" && for entry in "$PGDATABASE"-????????T??????Z; do
    if [ -d "$entry" ]; then echo "$entry"; fi
done | sort)

if [ -z "$backups" ]; then
    exit 0
fi

newest=$(echo "$backups" | tail -n "$keep_daily")
first_of_month=$(echo "$backups" | awk -v start=$((${#PGDATABASE} + 2)) '{
    month = substr($0, start, 6)
    if (!(month in seen)) { seen[month] = 1; print }
}' | tail -n "$keep_monthly")
keep=$(printf '%s\n%s\n' "$newest" "$first_of_month")

for entry in $backups; do
    if ! echo "$keep" | grep -qxF "$entry"; then
        rm -rf "${BACKUP_DIR:?}/$entry"
        echo "prune: removed $entry"
    fi
done
