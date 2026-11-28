#!/usr/bin/env bash
# Apply SQL migrations in order, recording each in SchemaVersions. Used in CI and CD.
# Requires: sqlcmd on PATH and ConnectionStrings__Default set (Server=...;Database=...;User Id=...;Password=...).
set -euo pipefail

CONN="${ConnectionStrings__Default:?set ConnectionStrings__Default}"
# Parse minimal fields from the connection string (expects Server,Database,User Id,Password).
server=$(echo "$CONN"   | grep -oiP 'Server=\K[^;]+' || true)
db=$(echo "$CONN"       | grep -oiP 'Database=\K[^;]+' || true)
user=$(echo "$CONN"     | grep -oiP 'User Id=\K[^;]+' || true)
pass=$(echo "$CONN"     | grep -oiP 'Password=\K[^;]+' || true)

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
