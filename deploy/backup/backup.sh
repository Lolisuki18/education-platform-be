#!/bin/sh
# Periodic backup of the database (pg_dump custom format) and of the uploaded files.
#   BACKUP_INTERVAL_SECONDS  time between backups              (default 86400 = daily)
#   BACKUP_KEEP_DAYS         backups older than this are removed (default 14)
#   BACKUP_ONCE=1            take one backup and exit (used by the restore drill)
# Connection comes from the standard PG* variables (PGHOST, PGUSER, PGPASSWORD, PGDATABASE).
set -eu

BACKUP_DIR="${BACKUP_DIR:-/backups}"
STORAGE_DIR="${STORAGE_DIR:-/storage}"
INTERVAL="${BACKUP_INTERVAL_SECONDS:-86400}"
KEEP_DAYS="${BACKUP_KEEP_DAYS:-14}"

backup_once() {
  stamp="$(date -u +%Y%m%dT%H%M%SZ)"
  dump="$BACKUP_DIR/db-$stamp.dump"

  # Written under a temporary name: a crash can never leave a half-written file that looks like a backup
  pg_dump --format=custom --no-owner --file="$dump.part"
  # A dump that cannot be listed back is not a backup
  pg_restore --list "$dump.part" > /dev/null
  mv "$dump.part" "$dump"

  if [ -d "$STORAGE_DIR" ]; then
    tar -czf "$BACKUP_DIR/storage-$stamp.tar.gz.part" -C "$STORAGE_DIR" --exclude=./temp .
    mv "$BACKUP_DIR/storage-$stamp.tar.gz.part" "$BACKUP_DIR/storage-$stamp.tar.gz"
  fi

  find "$BACKUP_DIR" \( -name 'db-*.dump' -o -name 'storage-*.tar.gz' \) -mtime "+$KEEP_DAYS" -delete
  find "$BACKUP_DIR" -name '*.part' -mmin +60 -delete

  # The healthcheck looks at the age of this file
  date -u +%s > "$BACKUP_DIR/last_success"
  echo "backup ok: $dump ($(wc -c < "$dump") bytes)"
}

mkdir -p "$BACKUP_DIR"

if [ "${BACKUP_ONCE:-0}" = "1" ]; then
  backup_once
  exit 0
fi

while true; do
  # A failed backup is logged and retried at the next interval; the loop (and the container) keeps running
  backup_once || echo "backup FAILED at $(date -u +%FT%TZ)" >&2
  sleep "$INTERVAL"
done
