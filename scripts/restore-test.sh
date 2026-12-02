#!/usr/bin/env bash
# Restore test for a product's local SQL Server stack — PLAYBOOK 9.8, Phase 0 exit criterion.
# Pinned by GT-027 (docs/department/golden-tasks.md); result recorded in
# docs/department/backup-and-recovery.md.
#
#   docker compose -f products/<name>/docker-compose.yml up -d
#   scripts/restore-test.sh <name>
#
# Takes a COPY_ONLY backup of the live database, restores it into a scratch copy, checks that the
# schema version, the row count and a lookup by the product's own key column all survived, prints
# the restore time, then removes the copy.
#
# The live database is never touched: this proves the backup is restorable and measures how long
# restoring takes. It does not rehearse an in-place recovery of a corrupted database.
# shortcut: scratch-copy restore only, upgrade to a full in-place drill when the data is real
# (that needs a maintenance window, so it belongs with Azure — see GO-LIVE.md).
#
# ONE script for every product, not a copy each. apply-migrations.sh is duplicated per product and
# that is precisely why the ';' password truncation had to be found and fixed three times (#90).
#
# NOTE for agents: this contains destructive SQL against the scratch copy only. The department
# `block-destructive` hook matches that text, so this file cannot be written through a Bash
# heredoc. That is the hook working correctly; do not weaken it to make editing easier.
set -euo pipefail

product="${1:-}"
case "$product" in
  # product | database default | table to count | column every row must still be found by
  waitlist) db_default=Waitlist; table=WaitlistEntries; key_col=Code ;;
  songs)    db_default=Songs;    table=Favourites;      key_col=ProviderTrackId ;;
  *)
    echo "usage: $0 <waitlist|songs>" >&2
    echo "a product with a db service in its compose stack needs an entry here (GT-027)." >&2
    exit 2
    ;;
esac

repo_root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$repo_root/products/$product"

COMPOSE="${COMPOSE:-docker compose}"
BAK=/var/opt/mssql/data/restore-test.bak

# .env is the documented local config (see .env.example). Read only the two values needed, and
# never echo them: -f2- so a password containing '=' or ';' survives intact.
from_env() { [ -f .env ] && grep -E "^$1=" .env | head -1 | cut -d= -f2- || true; }
PASS="${MSSQL_SA_PASSWORD:-$(from_env MSSQL_SA_PASSWORD)}"
DB="${MSSQL_DB:-$(from_env MSSQL_DB)}"
DB="${DB:-$db_default}"
: "${PASS:?no password — set MSSQL_SA_PASSWORD or create products/$product/.env from .env.example}"
SCRATCH="${DB}_RestoreTest"

# SQLCMDPASSWORD keeps the password out of the process list on the host.
# The command runs via `bash -c` because Git Bash rewrites any argument starting with '/' into a
# Windows path, so passing /opt/mssql-tools18/bin/sqlcmd directly fails on Windows hosts.
sq() {
  $COMPOSE exec -T -e SQLCMDPASSWORD="$PASS" db \
    bash -c 'exec /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -h -1 -W "$@"' _ "$@"
}
scalar() { sq -d "$1" -Q "SET NOCOUNT ON; $2" | tr -d '\r' | head -1; }

# Remove the scratch copy and the backup file. Guarded on the _RestoreTest suffix so a mistyped
# MSSQL_DB cannot aim this at the live database.
cleanup() {
  case "$SCRATCH" in
    *_RestoreTest) ;;
    *) echo "refusing to clean up '$SCRATCH' — not a scratch name" >&2; return 0 ;;
  esac
  sq -Q "IF DB_ID('$SCRATCH') IS NOT NULL
         BEGIN
           ALTER DATABASE [$SCRATCH] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
           DROP DATABASE [$SCRATCH];
         END" >/dev/null 2>&1 || true
  $COMPOSE exec -T db bash -c 'rm -f "$1"' _ "$BAK" >/dev/null 2>&1 || true
}
trap cleanup EXIT

echo "== restore test: $product / $DB =="
cleanup

want_version="$(scalar "$DB" "SELECT ISNULL(MAX(Version), '<none>') FROM SchemaVersions;")"
want_rows="$(scalar "$DB" "SELECT COUNT(*) FROM $table;")"
echo "live:     schema=$want_version rows=$want_rows"

echo "backup..."
backup_start=$(date +%s)
sq -Q "BACKUP DATABASE [$DB] TO DISK='$BAK' WITH INIT, COPY_ONLY, FORMAT;" >/dev/null
backup_secs=$(( $(date +%s) - backup_start ))

# Relocate the data files: the originals belong to the live database and are in use.
echo "restore into $SCRATCH..."
restore_start=$(date +%s)
sq -Q "RESTORE DATABASE [$SCRATCH] FROM DISK='$BAK' WITH
         MOVE '$DB' TO '/var/opt/mssql/data/${SCRATCH}.mdf',
         MOVE '${DB}_log' TO '/var/opt/mssql/data/${SCRATCH}_log.ldf',
         RECOVERY, STATS=50;" >/dev/null
restore_secs=$(( $(date +%s) - restore_start ))

got_version="$(scalar "$SCRATCH" "SELECT ISNULL(MAX(Version), '<none>') FROM SchemaVersions;")"
got_rows="$(scalar "$SCRATCH" "SELECT COUNT(*) FROM $table;")"
echo "restored: schema=$got_version rows=$got_rows"

fail=0
[ "$got_version" = "$want_version" ] || { echo "FAIL schema version: want $want_version got $got_version"; fail=1; }
[ "$got_rows" = "$want_rows" ] || { echo "FAIL row count: want $want_rows got $got_rows"; fail=1; }
# A copy that cannot answer the app's own lookup is not a usable restore: the app reads rows by
# $key_col, so every restored row must still be reachable that way.
probe="$(scalar "$SCRATCH" "SELECT COUNT(*) FROM $table WHERE $key_col IS NOT NULL;" || echo ERR)"
[ "$probe" = "$want_rows" ] || { echo "FAIL lookup by $key_col: want $want_rows got $probe"; fail=1; }

echo
echo "backup:  ${backup_secs}s"
echo "restore: ${restore_secs}s   <-- RTO for this data size"
if [ "$fail" = 0 ]; then
  echo "PASS — backup is restorable, schema and data intact"
else
  echo "FAILED"
fi
exit "$fail"
