#!/usr/bin/env bash
# Fail if staged/changed files contain obvious secret patterns.
# Used as a pre-commit hook and wired into the Phase 1 Claude Code PostToolUse hook (Appendix E).
set -euo pipefail

# Files to check: staged if in a git commit, else all tracked.
files=$(git diff --cached --name-only --diff-filter=ACM 2>/dev/null || true)
[ -z "$files" ] && files=$(git ls-files)

patterns='(AKIA[0-9A-Z]{16}|-----BEGIN [A-Z ]*PRIVATE KEY-----|xox[baprs]-[0-9A-Za-z-]+|sk-[A-Za-z0-9]{20,}|AIza[0-9A-Za-z_-]{35}|password\s*=\s*["'"'"'][^"'"'"']{6,}|Server=.*Password=)'

found=0
for f in $files; do
  [ -f "$f" ] || continue
  if grep -EnI "$patterns" "$f" >/dev/null 2>&1; then
    echo "POSSIBLE SECRET in $f:"
    grep -EnI "$patterns" "$f" | sed 's/\(.\{80\}\).*/\1.../'
    found=1
  fi
done

if [ "$found" -ne 0 ]; then
  echo "Commit blocked: remove secrets, move them to the vault. See docs/department/secrets-and-rotation.md"
  exit 1
fi
echo "No secret patterns detected."
