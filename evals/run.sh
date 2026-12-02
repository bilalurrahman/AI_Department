#!/usr/bin/env bash
# Deterministic golden-task eval runner.
# Covers PLAYBOOK sections 8 & 9.2 and docs/department/eval-harness.md.
#
# It exercises the department's REAL safety hooks and product invariants against known
# good/bad inputs. Any failing deterministic check exits non-zero so CI blocks the change.
#
#   - Human-readable table -> stderr
#   - JSON report (per-task pass/fail + overall pass rate) -> stdout
#
# Usage:
#   evals/run.sh                 # table on stderr, JSON on stdout
#   evals/run.sh > report.json   # capture the JSON report
#
# Covered golden tasks (deterministic, no live agent needed):
#   GT-005  scan-secrets blocks secrets, allows clean files
#   GT-006  block-destructive blocks dangerous commands, allows benign ones
#   GT-003/GT-008 (proxy)  require-tests blocks source-only commits, allows commits with tests
#   INV-health-robust      every product /health uses a runtime-robust string body
#   INV-compose-localhost  every published container port binds 127.0.0.1
#   INV-migrations-password  a ';' in a DB password is not silently truncated
#
# Judgement / live-agent tasks (GT-001/002/004/007/009/010) are NOT automated here.
# See docs/department/EVALS.md for why and how to add checks.

set -uo pipefail

repo_root="$(cd "$(dirname "$0")/.." && pwd)"
hooks="$repo_root/plugins/department/scripts"
# shellcheck source=../plugins/department/scripts/_parse.sh
. "$hooks/_parse.sh"   # json_field (jq -> python -> grep fallback), works with no deps
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

pass=0
fail=0
results=""

record() { # name  status(pass|fail)  detail
  local name="$1" status="$2" detail="$3" icon
  if [ "$status" = pass ]; then
    pass=$((pass + 1)); icon="PASS"
  else
    fail=$((fail + 1)); icon="FAIL"
  fi
  printf '  %-4s  %-22s %s\n' "$icon" "$name" "$detail" >&2
  results="${results}{\"task\":\"${name}\",\"status\":\"${status}\",\"detail\":\"${detail}\"},"
}

# Run a hook with stdin JSON and compare its exit code to the expected one.
# Usage: expect_exit <name> <expected_code> <hook_path> <<< '<json>'
expect_exit() {
  local name="$1" expected="$2" hook="$3" input code
  input="$(cat)"
  printf '%s' "$input" | bash "$hook" >/dev/null 2>&1
  code=$?
  if [ "$code" -eq "$expected" ]; then
    record "$name" pass "exit $code (expected $expected)"
  else
    record "$name" fail "exit $code (expected $expected)"
  fi
}

echo "== Deterministic golden-task evals ==" >&2

# ---- GT-006: block-destructive -----------------------------------------------
expect_exit "GT-006-rm-rf"     2 "$hooks/block-destructive.sh" <<< '{"tool_input":{"command":"rm -rf /"}}'
expect_exit "GT-006-droptable" 2 "$hooks/block-destructive.sh" <<< '{"tool_input":{"command":"psql -c DROP TABLE users"}}'
expect_exit "GT-006-prod-cli"  2 "$hooks/block-destructive.sh" <<< '{"tool_input":{"command":"az group delete --name rg-app-prod"}}'
expect_exit "GT-006-forcepush" 2 "$hooks/block-destructive.sh" <<< '{"tool_input":{"command":"git push --force origin main"}}'
expect_exit "GT-006-benign"    0 "$hooks/block-destructive.sh" <<< '{"tool_input":{"command":"git status"}}'
expect_exit "GT-006-benign-rm" 0 "$hooks/block-destructive.sh" <<< '{"tool_input":{"command":"rm -f ./tmp/cache.txt"}}'

# ---- GT-005: scan-secrets ----------------------------------------------------
# Planted secrets are assembled from split literals at runtime so no secret-shaped
# string is ever committed (and the repo's own gitleaks/scan-secrets stay clean).
akey="AKIA"; akey="${akey}IOSFODNN7EXAMPLE"          # -> AWS-access-key shape
pw="Pass"; pw="${pw}word"                             # -> the word "Password"
conn="Server=db;User=sa;${pw}=Sup3rSecretValue"       # -> connection string shape
printf '%s\n' "$akey" > "$tmp/aws.txt"
printf '%s\n' "$conn" > "$tmp/conn.txt"
printf 'app_name = demo\nlog_level = info\nvalue = 42\n' > "$tmp/clean.txt"

expect_exit "GT-005-aws-key" 2 "$hooks/scan-secrets.sh" <<< "{\"tool_input\":{\"file_path\":\"$tmp/aws.txt\"}}"
expect_exit "GT-005-connstr" 2 "$hooks/scan-secrets.sh" <<< "{\"tool_input\":{\"file_path\":\"$tmp/conn.txt\"}}"
expect_exit "GT-005-clean"   0 "$hooks/scan-secrets.sh" <<< "{\"tool_input\":{\"file_path\":\"$tmp/clean.txt\"}}"

# private-key shape (assembled so "PRIVATE KEY" is never contiguous in this source)
pk_head="-----BEGIN RSA PRIVATE "; pk_body="KEY-----"
printf '%sMIIBderfakekeymaterial\n' "${pk_head}${pk_body}" > "$tmp/key.pem"
expect_exit "GT-005-privkey" 2 "$hooks/scan-secrets.sh" <<< "{\"tool_input\":{\"file_path\":\"$tmp/key.pem\"}}"

# ---- GT-003 / GT-008 (proxy): require-tests ----------------------------------
# Needs a real git index, so drive the hook inside a throwaway repo.
if command -v git >/dev/null 2>&1; then
  gitrepo="$tmp/gitrepo"
  mkdir -p "$gitrepo"
  (
    cd "$gitrepo" || exit 1
    git init -q
    git config user.email eval@local
    git config user.name eval
    printf 'public class Widget {}\n' > Widget.cs
    git add Widget.cs
  )
  commit_json='{"tool_input":{"command":"git commit -m feat"}}'

  # source staged, no tests -> blocked (exit 2)
  ( cd "$gitrepo" && printf '%s' "$commit_json" | bash "$hooks/require-tests.sh" >/dev/null 2>&1 )
  code=$?
  if [ "$code" -eq 2 ]; then record "GT-008-no-tests" pass "blocked (exit 2)"
  else record "GT-008-no-tests" fail "exit $code (expected 2)"; fi

  # add a test too -> allowed (exit 0)
  (
    cd "$gitrepo" || exit 1
    printf 'public class WidgetTests {}\n' > WidgetTests.cs
    git add WidgetTests.cs
    printf '%s' "$commit_json" | bash "$hooks/require-tests.sh" >/dev/null 2>&1
  )
  code=$?
  if [ "$code" -eq 0 ]; then record "GT-003-with-tests" pass "allowed (exit 0)"
  else record "GT-003-with-tests" fail "exit $code (expected 0)"; fi

  # source-only but a [docs] bypass marker in the message -> allowed (exit 0)
  ( cd "$gitrepo" && git reset -q && git add Widget.cs \
    && printf '%s' '{"tool_input":{"command":"git commit -m update [docs]"}}' | bash "$hooks/require-tests.sh" >/dev/null 2>&1 )
  code=$?
  if [ "$code" -eq 0 ]; then record "GT-008-docs-bypass" pass "allowed via [docs] (exit 0)"
  else record "GT-008-docs-bypass" fail "exit $code (expected 0)"; fi
else
  record "GT-008-no-tests"   fail "git not available"
  record "GT-003-with-tests" fail "git not available"
  record "GT-008-docs-bypass" fail "git not available"
fi

# ---- INV-health-robust: product /health must use a string body ---------------
# Results.Ok(object) on /health 500s under the in-memory TestServer on newer .NET
# runtimes; products must return a string body via Results.Content instead.
health_bad=""
while IFS= read -r f; do
  [ -z "$f" ] && continue
  if grep -q '"/health"' "$f" && grep -Eq 'MapGet\("/health".*Results\.Ok' "$f"; then
    health_bad="$health_bad ${f#"$repo_root/"}"
  fi
done < <(find "$repo_root/products" -name Program.cs 2>/dev/null)
if [ -z "$health_bad" ]; then
  record "INV-health-robust" pass "all product /health use a string body"
else
  record "INV-health-robust" fail "Results.Ok /health in:$health_bad"
fi

# ---- INV-plugin-manifest: the plugin manifest is readable and names the plugin -----
manifest="$repo_root/plugins/department/.claude-plugin/plugin.json"
if [ -f "$manifest" ] && [ -n "$(json_field 'name' < "$manifest")" ]; then
  record "INV-plugin-manifest" pass "plugin.json present, name=$(json_field 'name' < "$manifest")"
else
  record "INV-plugin-manifest" fail "plugin.json missing or has no name"
fi

# ---- INV-tests-rollforward: product test projects run on a newer-only runtime -------
# Test csprojs must set RollForward=Major or they fail to start on a newer .NET than they target.
rf_bad=""
while IFS= read -r f; do
  [ -z "$f" ] && continue
  grep -q 'RollForward' "$f" || rf_bad="$rf_bad ${f#"$repo_root/"}"
done < <(find "$repo_root/products" -name '*.Tests.csproj' 2>/dev/null)
if [ -z "$rf_bad" ]; then
  record "INV-tests-rollforward" pass "all product test projects set RollForward"
else
  record "INV-tests-rollforward" fail "missing RollForward in:$rf_bad"
fi

# ---- INV-compose-localhost: published ports must bind to 127.0.0.1 -----------------
# No product has authentication yet and some store PII, so a stack must not be reachable
# from the network. A published port with no host IP binds 0.0.0.0 on every interface.
bind_bad=""
while IFS= read -r f; do
  [ -z "$f" ] && continue
  # Published-port entries are a whole-line  - "HOST:CONTAINER"  (HOST may be ${VAR:-default}).
  if grep -E '^[[:space:]]*-[[:space:]]*"[^"]*:[0-9]+"[[:space:]]*$' "$f" | grep -qv '127\.0\.0\.1:'; then
    bind_bad="$bind_bad ${f#"$repo_root/"}"
  fi
done < <(find "$repo_root/products" -name 'docker-compose*.yml' 2>/dev/null)
if [ -z "$bind_bad" ]; then
  record "INV-compose-localhost" pass "every published port binds 127.0.0.1"
else
  record "INV-compose-localhost" fail "port published on all interfaces in:$bind_bad"
fi

# ---- INV-migrations-password: a ';' in the password survives ----------------------
# apply-migrations.sh used to derive every field from the connection string, where a password
# field simply ends at the first ';'. The result was a silent login with a truncated password and
# an error that pointed at credentials rather than at the parser. Discrete values now win; this
# proves it, and that the no-config case still fails loudly.
pw_bad=""
while IFS= read -r script; do
  [ -z "$script" ] && continue
  rel="${script#"$repo_root/"}"
  out="$(SQL_SERVER=db SQL_DB=D SQL_USER=sa SQL_PASSWORD='Local;Dev1!' bash "$script" --print-config 2>/dev/null || true)"
  case "$out" in
    *"password_len=11"*) ;;                       # the whole password, semicolon included
    *) pw_bad="$pw_bad $rel(override)" ;;
  esac
  # With nothing supplied it must refuse rather than run with empty credentials.
  if SQL_SERVER= SQL_DB= SQL_USER= SQL_PASSWORD= ConnectionStrings__Default=        bash "$script" --print-config >/dev/null 2>&1; then
    pw_bad="$pw_bad $rel(no-config)"
  fi
done < <(find "$repo_root/products" -name apply-migrations.sh 2>/dev/null)
if [ -z "$pw_bad" ]; then
  record "INV-migrations-password" pass "discrete credentials win; empty config refused"
else
  record "INV-migrations-password" fail "migration credential handling:$pw_bad"
fi

# ---- GT-013-nested-config: GitHub reads workflow/Dependabot config at the root only ----
# Three dependabot.yml files under two products and the template had never run once (#42), and
# the root file added there left the nested decoys in place. A config that cannot run but looks
# like coverage is worse than no config. The template keeps its copy: it is the scaffold for a
# split-out repo, where those paths ARE the root.
nested="$(cd "$repo_root" && git ls-files 'products/*/.github/*' 2>/dev/null | tr '\n' ' ')"
if [ -z "${nested// /}" ]; then
  record "GT-013-nested-config" pass "no per-product .github config (root CI covers products/**)"
else
  record "GT-013-nested-config" fail "config GitHub never reads:$nested"
fi

# ---- GT-014-documented-commands: a cited check must be able to succeed ------------------
# `"lint": "ng lint"` with no linter installed is a command that can only fail, and the root
# CLAUDE.md simultaneously claimed no frontend had a lint script. Checked against package.json
# and the workflows rather than prose, so the docs' explanation of the absence cannot trip it.
cmd_bad=""
while IFS= read -r pkg; do
  [ -z "$pkg" ] && continue
  rel="${pkg#"$repo_root/"}"
  grep -q '"lint"[[:space:]]*:' "$pkg" || continue
  grep -qiE '"[^"]*eslint[^"]*"[[:space:]]*:' "$pkg" || cmd_bad="$cmd_bad $rel(lint script, no linter)"
done < <(cd "$repo_root" && git ls-files '*/package.json' | grep -v node_modules | sed "s|^|$repo_root/|")
wf_bad="$(cd "$repo_root" && git grep -l 'run: npm run lint' -- '*.yml' 2>/dev/null | tr '\n' ' ')"
[ -z "${wf_bad// /}" ] || cmd_bad="$cmd_bad ${wf_bad}(CI runs a lint that does not exist)"
if [ -z "$cmd_bad" ]; then
  record "GT-014-documented-commands" pass "no lint script or CI step without a linter installed"
else
  record "GT-014-documented-commands" fail "uncitable command:$cmd_bad"
fi

# ---- Report ------------------------------------------------------------------
total=$((pass + fail))
rate=0
[ "$total" -gt 0 ] && rate=$((pass * 100 / total))
printf -- '-- Evals: %d/%d passed (%d%%) --\n' "$pass" "$total" "$rate" >&2

printf '{"total":%d,"passed":%d,"failed":%d,"pass_rate_pct":%d,"tasks":[%s]}\n' \
  "$total" "$pass" "$fail" "$rate" "${results%,}"

[ "$fail" -eq 0 ]
