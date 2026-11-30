#!/usr/bin/env bash
# Apply SQL migrations in order, recording each in SchemaVersions. Used in CI and CD.
# Requires: sqlcmd on PATH and ConnectionStrings__Default set (Server=...;Database=...;User Id=...;Password=...).
set -euo pipefail

# Discrete values win when set. Parsing a connection string cannot recover a password that
# contains ';' — the field just ends at the semicolon — and .env.example tells the operator to use
# a symbol, of which ';' is one. The migrate container already has these values discretely, so the
# string is only a fallback for CI and CD.
CONN="${ConnectionStrings__Default:-}"
parse() { printf '%s' "$CONN" | grep -oiP "$1=\K[^;]+" || true; }

server="${SQL_SERVER:-$(parse 'Server')}"
db="${SQL_DB:-$(parse 'Database')}"
user="${SQL_USER:-$(parse 'User Id')}"
pass="${SQL_PASSWORD:-$(parse 'Password')}"

: "${server:?no server — set SQL_SERVER or ConnectionStrings__Default}"
: "${db:?no database — set SQL_DB or ConnectionStrings__Default}"
: "${user:?no user — set SQL_USER or ConnectionStrings__Default}"
: "${pass:?no password — set SQL_PASSWORD or ConnectionStrings__Default}"

# Lets the eval gate verify the resolution above without a database. Never prints the password.
if [ "${1:-}" = "--print-config" ]; then
  echo "server=$server db=$db user=$user password_len=${#pass}"
  exit 0
fi

dir="$(cd "$(dirname "$0")" && pwd)/migrations"
for f in $(ls "$dir"/*.sql | sort); do
  version=$(basename "$f" .sql)
  applied=$(sqlcmd -S "$server" -d "$db" -U "$user" -P "$pass" -C -h -1 -W \
    -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM SchemaVersions WHERE Version='$version'" 2>/dev/null || echo 0)
  if [ "${applied// /}" = "1" ]; then
    echo "skip  $version (already applied)"
    continue
  fi
  echo "apply $version"
  sqlcmd -S "$server" -d "$db" -U "$user" -P "$pass" -C -b -i "$f"
  sqlcmd -S "$server" -d "$db" -U "$user" -P "$pass" -C -b \
    -Q "INSERT INTO SchemaVersions(Version) VALUES('$version')"
done
echo "migrations complete"
