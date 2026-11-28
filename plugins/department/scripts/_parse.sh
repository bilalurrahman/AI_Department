#!/usr/bin/env bash
# Shared helper: read a dotted field from the hook's stdin JSON.
# Usage: value=$(json_field "tool_input.command" <<<"$STDIN")
# Prefers jq, then python3/python, then a best-effort grep fallback.
json_field() {
  local path="$1" json; json="$(cat)"
  if command -v jq >/dev/null 2>&1; then
    printf '%s' "$json" | jq -r --arg p "$path" '
      ($p | split(".")) as $k | getpath($k) // "" ' 2>/dev/null && return
  fi
  local py pyc
  for pyc in python3 python; do
    pyc="$(command -v "$pyc" 2>/dev/null || true)"
    # Verify it is a real interpreter (Windows ships a Store-alias stub that only prints to stderr).
    if [ -n "$pyc" ] && printf '' | "$pyc" -I -c 'pass' >/dev/null 2>&1; then py="$pyc"; break; fi
  done
  if [ -n "${py:-}" ]; then
    printf '%s' "$json" | "$py" -I -c '
import sys, json
path = sys.argv[1].split(".")
try:
    v = json.load(sys.stdin)
    for k in path: v = v[k]
    sys.stdout.write("" if v is None else str(v))
except Exception:
    sys.stdout.write("")
' "$path" 2>/dev/null && return
  fi
  # Fallback: grab the last key in the path as a flat string value.
  local leaf="${path##*.}"
  printf '%s' "$json" | grep -oE "\"$leaf\"[[:space:]]*:[[:space:]]*\"([^\"]*)\"" | head -1 | sed -E 's/.*:[[:space:]]*"(.*)"/\1/'
}
