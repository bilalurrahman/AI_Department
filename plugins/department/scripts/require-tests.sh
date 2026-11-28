#!/usr/bin/env bash
# PreToolUse(Bash): when the command is a `git commit`, require that staged source changes are
# accompanied by staged test changes. Exit 2 to block. Starting point — tune the globs per repo.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
# shellcheck source=_parse.sh
. "$here/_parse.sh"

stdin="$(cat)"
cmd="$(printf '%s' "$stdin" | json_field "tool_input.command")"
# Only act on git commits.
printf '%s' "$cmd" | grep -Eq 'git[[:space:]]+commit' || exit 0
# Allow explicit bypass markers (docs-only, chore) the owner may use intentionally.
printf '%s' "$cmd" | grep -Eqi '\[(skip tests|no tests|docs|chore)\]' && exit 0

command -v git >/dev/null 2>&1 || exit 0
staged="$(git diff --cached --name-only --diff-filter=ACM 2>/dev/null || true)"
[ -z "$staged" ] && exit 0

# Does the commit touch source code?
src="$(printf '%s\n' "$staged" | grep -Ei '\.(cs|ts|js|tsx|jsx|py|go|java)$' | grep -Eiv '(test|spec)' || true)"
[ -z "$src" ] && exit 0   # no source changes -> no test requirement

# Are any test files staged?
tests="$(printf '%s\n' "$staged" | grep -Ei '(test|spec|\.tests?\.|_test\.)' || true)"
if [ -z "$tests" ]; then
  {
    echo "BLOCKED by department hook: source changed but no tests are staged."
    echo "Add or update tests (bug fixes start with a failing test). To bypass intentionally for a"
    echo "docs/chore commit, include [docs] or [chore] in the message."
  } >&2
  exit 2
fi
exit 0
