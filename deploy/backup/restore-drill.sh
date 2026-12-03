#!/bin/sh
# Restore drill: proves that a backup file can actually be restored, into a throw-away PostgreSQL.
#   ./deploy/backup/restore-drill.sh <path-to-db-dump>
# Nothing here touches the real database. Exit code 0 only when the restored data looks sane.
set -eu

DUMP="${1:?usage: restore-drill.sh <db-*.dump>}"
[ -f "$DUMP" ] || { echo "no such file: $DUMP" >&2; exit 2; }

NAME="restore-drill-$$"
cleanup() { docker rm -f "$NAME" > /dev/null 2>&1 || true; }
trap cleanup EXIT

docker run -d --name "$NAME" -e POSTGRES_PASSWORD=drill -e POSTGRES_DB=drill postgres:16-alpine > /dev/null

echo "waiting for the scratch database..."
i=0
until docker exec "$NAME" pg_isready -U postgres -d drill > /dev/null 2>&1; do
  i=$((i + 1)); [ "$i" -gt 60 ] && { echo "scratch database did not start" >&2; exit 3; }
  sleep 1
done
# The image restarts once while initialising: wait until it is stable
sleep 3
until docker exec "$NAME" pg_isready -U postgres -d drill > /dev/null 2>&1; do sleep 1; done

# Through stdin, so no path inside the container is involved
docker exec -i "$NAME" pg_restore --no-owner --exit-on-error -U postgres -d drill < "$DUMP"

tables="$(docker exec "$NAME" psql -U postgres -d drill -Atc "select count(*) from information_schema.tables where table_schema='public'")"
migrations="$(docker exec "$NAME" psql -U postgres -d drill -Atc 'select count(*) from "__EFMigrationsHistory"')"
users="$(docker exec "$NAME" psql -U postgres -d drill -Atc 'select count(*) from "Users"')"

echo "restored: $tables tables, $migrations migrations applied, $users users"

[ "$tables" -gt 10 ] && [ "$migrations" -gt 0 ] || { echo "restore drill FAILED: the data does not look like the application's" >&2; exit 1; }
echo "restore drill OK"
