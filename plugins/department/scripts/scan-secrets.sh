#!/usr/bin/env bash
# PostToolUse(Edit|Write): fail if the edited file contains secret patterns. Exit 2 to block.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
# shellcheck source=_parse.sh
. "$here/_parse.sh"

stdin="$(cat)"
file="$(printf '%s' "$stdin" | json_field "tool_input.file_path")"
[ -z "$file" ] && file="$(printf '%s' "$stdin" | json_field "tool_input.path")"
[ -z "$file" ] || [ ! -f "$file" ] && exit 0

patterns='(AKIA[0-9A-Z]{16}|-----BEGIN [A-Z ]*PRIVATE KEY-----|xox[baprs]-[0-9A-Za-z-]+|sk-[A-Za-z0-9]{20,}|AIza[0-9A-Za-z_-]{35}|password[[:space:]]*=[[:space:]]*["'"'"'][^"'"'"']{6,}|Server=.*Password=)'

if grep -EnI "$patterns" "$file" >/dev/null 2>&1; then
  {
    echo "BLOCKED by department hook: possible secret in $file"
    grep -EnI "$patterns" "$file" | sed 's/\(.\{80\}\).*/\1.../'
    echo "Move secrets to the vault. See docs/department/secrets-and-rotation.md"
  } >&2
  exit 2
fi
exit 0
