#!/usr/bin/env bash
# Block destructive shell commands. Wired into the Phase 1 Claude Code PreToolUse (Bash) hook.
# Reads the proposed command from $CLAUDE_TOOL_COMMAND (or $1) and exits non-zero to block.
set -euo pipefail

cmd="${CLAUDE_TOOL_COMMAND:-${1:-}}"

deny() { echo "BLOCKED: $1"; exit 2; }

# rm -rf outside the workspace / on root-ish paths
echo "$cmd" | grep -Eq 'rm\s+-[a-z]*r[a-z]*f?\s+(/|~|\.\.|\$HOME)(\s|$)' && deny "recursive delete of a dangerous path"
# force push
echo "$cmd" | grep -Eq 'git\s+push\s+.*(--force|-f)(\s|$)' && deny "git force push"
# production CLI commands
echo "$cmd" | grep -Eqi '(--environment[= ]*prod|-g\s+rg-app-prod|az\s+.*prod|kubectl\s+.*\bprod\b)' && deny "production CLI command"
# database drop / truncate
echo "$cmd" | grep -Eqi '(drop\s+(database|table)|truncate\s+table)' && deny "destructive SQL (drop/truncate)"

echo "ok"
exit 0
