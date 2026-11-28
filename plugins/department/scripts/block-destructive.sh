#!/usr/bin/env bash
# PreToolUse(Bash): block destructive shell commands. Exit 2 to block (stderr shown to Claude).
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
# shellcheck source=_parse.sh
. "$here/_parse.sh"

stdin="$(cat)"
cmd="$(printf '%s' "$stdin" | json_field "tool_input.command")"
[ -z "$cmd" ] && exit 0   # not a command we can inspect; let the normal flow decide

block() { echo "BLOCKED by department hook: $1" >&2; exit 2; }

# recursive delete of a dangerous path (root, home, parent, env home)
printf '%s' "$cmd" | grep -Eq 'rm[[:space:]]+-[a-z]*r[a-z]*f?[[:space:]]+(/|~|\.\.|\$HOME)([[:space:]]|$)' \
  && block "recursive delete of a dangerous path"
# force push
printf '%s' "$cmd" | grep -Eq 'git[[:space:]]+push[[:space:]].*(--force([[:space:]]|=|$)|-f([[:space:]]|$))' \
  && block "git force push"
# production CLI commands
printf '%s' "$cmd" | grep -Eqi '(--environment[= ]*prod|rg-app-prod|az[[:space:]].*\bprod\b|kubectl[[:space:]].*\bprod\b)' \
  && block "production CLI command (owner gate required)"
# destructive SQL
printf '%s' "$cmd" | grep -Eqi '(drop[[:space:]]+(database|table)|truncate[[:space:]]+table)' \
  && block "destructive SQL (drop/truncate)"

exit 0
