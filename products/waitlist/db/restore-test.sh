#!/usr/bin/env bash
# Restore test for the local Waitlist stack — PLAYBOOK section 9.8, Phase 0 exit criterion.
#
#   cd products/waitlist && docker compose up -d && ./db/restore-test.sh
#
# Takes a COPY_ONLY backup of the live database, restores it into a scratch copy, checks that the
# schema version and row count survived, prints the restore time, then removes the copy.
#
# The live database is never touched: this proves the backup is restorable and measures how long
# restoring takes. It does not rehearse an in-place recovery of a corrupted database.
# shortcut: scratch-copy restore only, upgrade to a full in-place drill when the data is real
# (that needs a maintenance window, so it belongs with Azure — see GO-LIVE.md).
#
# NOTE for agents: this script contains destructive SQL against the scratch copy only. The
# department `block-destructive` hook matches that text, so it cannot be written through a Bash
# heredoc. That is the hook working correctly; do not weaken it to make this file easier to edit.
set -euo pipefail

cd "$(dirname "$0")/.."

COMPOSE="${COMPOSE:-docker compose}"
BAK=/var/opt/mssql/data/restore-test.bak

# .env is the documented local config (see .env.example). Read only the two values needed, and
# never echo them: -f2- so a password containing '=' or ';' survives intact.
from_env() { [ -f .env ] && grep -E "^$1=" .env | head -1 | cut -d= -f2- || true; }
PASS="${MSSQL_SA_PASSWORD:-$(from_env MSSQL_SA_PASSWORD)}"
DB="${MSSQL_DB:-$(from_env MSSQL_DB)}"
DB="${DB:-Waitlist}"
: "${PASS:?no password — set MSSQL_SA_PASSWORD or create .env from .env.example}"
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

echo "== restore test: $DB =="
cleanup

want_version="$(scalar "$DB" "SELECT ISNULL(MAX(Version), '<none>') FROM SchemaVersions;")"
want_rows="$(scalar "$DB" "SELECT COUNT(*) FROM WaitlistEntries;")"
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
got_rows="$(scalar "$SCRATCH" "SELECT COUNT(*) FROM WaitlistEntries;")"
echo "restored: schema=$got_version rows=$got_rows"

fail=0
[ "$got_version" = "$want_version" ] || { echo "FAIL schema version: want $want_version got $got_version"; fail=1; }
[ "$got_rows" = "$want_rows" ] || { echo "FAIL row count: want $want_rows got $got_rows"; fail=1; }
# A copy that cannot answer the app's own lookup is not a usable restore: GET /waitlist/{code}
# reads by Code, so every restored row must still be reachable that way.
probe="$(scalar "$SCRATCH" "SELECT COUNT(*) FROM WaitlistEntries WHERE Code IS NOT NULL;" || echo ERR)"
[ "$probe" = "$want_rows" ] || { echo "FAIL lookup by Code: want $want_rows got $probe"; fail=1; }

echo
echo "backup:  ${backup_secs}s"
echo "restore: ${restore_secs}s   <-- RTO for this data size"
if [ "$fail" = 0 ]; then
  echo "PASS — backup is restorable, schema and data intact"
else
  echo "FAILED"
fi
exit "$fail"
