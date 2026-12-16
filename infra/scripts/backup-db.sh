#!/bin/sh
# Daily pg_dump of the production DB (noddsay-db). Keeps the last KEEP_DAYS days.
# deploy.sh also runs it before each deploy, with DB_CONTAINER and BACKUP_DIR set for the test stack.
set -eu

backup_dir=${BACKUP_DIR:-"$HOME/backups/db"}
keep_days=${KEEP_DAYS:-7}
container=${DB_CONTAINER:-noddsay-db}

umask 077
mkdir -p "$backup_dir"
file="$backup_dir/noddsay-$(date +%Y%m%d-%H%M%S).dump"
trap 'rm -f "$file.tmp"' EXIT

# Credentials stay inside the container environment; nothing is passed on the command line.
docker exec "$container" sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc' > "$file.tmp"
[ -s "$file.tmp" ] || { echo "$(date -Is) backup failed: empty dump" >&2; exit 1; }
mv "$file.tmp" "$file"

find "$backup_dir" -name 'noddsay-*.dump' -mtime +"$keep_days" -delete
echo "$(date -Is) backup ok $file $(stat -c %s "$file") bytes"
