#!/usr/bin/env bash
# Spec gate (spec 014): does <spec> read Approved or Shipped on <git-ref>?
#
# Called by the `spec-gate` job in .github/workflows/ci.yml, which passes the base branch as the
# ref. Reading from the BASE is the whole point: read from the pull request's head instead and any
# branch can approve its own spec.
#
# Plain bash with no build so the eval suite can run it over fixtures (GT-032) rather than only
# ever exercising it inside a pull request.
#
# Usage: scripts/spec-gate.sh docs/specs/NNN-some-slug.md origin/main
#
# Exit codes — the failures are deliberately distinct, because "no such spec", "unreadable header"
# and "Draft" are three different problems with three different fixes:
#   0  Approved or Shipped
#   1  not a spec path (rejected without being read)
#   2  usage error
#   3  parsed, but not approved
#   4  no such file on that ref
#   5  header carries no status this can read
set -uo pipefail

spec="${1-}"
ref="${2-}"

if [ -z "$spec" ] || [ -z "$ref" ]; then
  echo "spec-gate: usage: $0 <docs/specs/NNN-some-slug.md> <git-ref>" >&2
  exit 2
fi

# The path arrives from a pull-request body, which anyone who can open a pull request controls.
# Only this exact shape is ever read, so the directory is pinned and no traversal ("../../etc/
# passwd", "docs/specs/../../x.md") survives. Rejected paths are never passed to git.
if ! printf '%s' "$spec" | grep -qxE 'docs/specs/[0-9]{3}-[a-z0-9-]+\.md'; then
  echo "spec-gate: FAIL - '$spec' is not a spec path (expected docs/specs/NNN-some-slug.md)."
  exit 1
fi

if ! body="$(git show "$ref:$spec" 2>/dev/null)"; then
  echo "spec-gate: FAIL - $spec does not exist on $ref. A spec is approved by merging it, so a"
  echo "           spec that exists only in this branch has not been approved."
  exit 4
fi

# Header only, first 15 lines: the same window as the dashboard's parser
# (products/dashboard/backend/src/Features/Products/SpecHeaders.cs), and for the same reason — a
# shipped spec quotes its own status in prose further down, and that would override the header.
# The pattern mirrors StatusLine() there, bold variants included. GT-032 runs this over every spec
# in docs/specs/ so the two cannot drift apart unnoticed.
status="$(printf '%s\n' "$body" \
  | head -n 15 \
  | grep -ioE '^\**Status:?\**:?[[:space:]]*\**[[:space:]]*(Draft|Approved|Shipped)' \
  | head -n 1 \
  | grep -ioE '(Draft|Approved|Shipped)' \
  | tr '[:upper:]' '[:lower:]')"

if [ -z "$status" ]; then
  # Never reported as Draft. An unstated status must not look like a stated one (GT-024).
  echo "spec-gate: FAIL - $spec on $ref has no status line this can read (first 15 lines)."
  exit 5
fi

case "$status" in
  approved|shipped)
    echo "spec-gate: PASS - $spec is $status on $ref."
    exit 0
    ;;
  *)
    echo "spec-gate: FAIL - $spec is $status on $ref, not Approved or Shipped."
    echo "           Approval is a separate change the owner merges; flipping the header in this"
    echo "           branch does not count, which is why the status is read from the base."
    exit 3
    ;;
esac
