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
#   GT-013..GT-026         the earned tasks: config GitHub never reads, a documented command that
#                          cannot run, an integration test that never reached the integration,
#                          layer folders, feature logic in the composition root, untrusted URLs
#                          filtered at one end only, offset paging, credential hygiene, an
#                          automation with no cap, an undated tick, a dead link, a spec with no
#                          status, a stack that starts before its database
#
# Judgement / live-agent tasks (GT-001/002/004/007/009/010/028/029/030) are NOT automated here.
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

# `ng serve` resolves the project named in the serve target, not the one in the workspace. Renaming
# a project copied from the template without renaming its buildTargets leaves `npm start` able only
# to fail, which is the same defect as the lint script above and invisible to build and test.
while IFS= read -r ng; do
  [ -z "$ng" ] && continue
  rel="${ng#"$repo_root/"}"
  while IFS= read -r target; do
    [ -z "$target" ] && continue
    grep -qE "\"$target\"[[:space:]]*:[[:space:]]*\{" "$ng" ||
      cmd_bad="$cmd_bad $rel(serve target $target is not a project here)"
  done < <(grep -oE '"buildTarget"[[:space:]]*:[[:space:]]*"[^":]+' "$ng" |
    sed 's/.*"//' | sort -u)
done < <(cd "$repo_root" && git ls-files '*angular.json' | grep -v node_modules |
  sed "s|^|$repo_root/|")

[ -z "${wf_bad// /}" ] || cmd_bad="$cmd_bad ${wf_bad}(CI runs a lint that does not exist)"
if [ -z "$cmd_bad" ]; then
  record "GT-014-documented-commands" pass "no lint script or CI step without a linter installed"
else
  record "GT-014-documented-commands" fail "uncitable command:$cmd_bad"
fi

# ---- GT-015-store-asserted: an integration test must know which store it got -----------
# Waitlist's SqlEndpointTests supplied the connection string with ConfigureAppConfiguration,
# which runs AFTER Program has chosen a store, so every one of them had been passing against the
# in-memory store (#31). UseSetting lands before the choice. A test that cannot tell which store
# it ran against is not coverage, so the store type must be asserted too.
store_bad=""
while IFS= read -r t; do
  [ -z "$t" ] && continue
  rel="${t#"$repo_root/"}"
  grep -q 'UseSetting' "$t" || store_bad="$store_bad $rel(no UseSetting)"
  grep -qE 'Assert\.IsType<Sql[A-Za-z]*Store>' "$t" || store_bad="$store_bad $rel(store type not asserted)"
done < <(cd "$repo_root" && git ls-files 'products/*/backend/tests/SqlEndpointTests.cs' | sed "s|^|$repo_root/|")
if [ -z "$store_bad" ]; then
  record "GT-015-store-asserted" pass "every SqlEndpointTests pins the store it runs against"
else
  record "GT-015-store-asserted" fail "store coverage unproven:$store_bad"
fi

# ---- GT-016-no-layer-folders: slices, not layers ---------------------------------------
# Layer folders are exactly what the vertical-slice rule exists to prevent
# (templates/product-template/backend/CLAUDE.md rule 1).
layer_bad=""
while IFS= read -r src; do
  [ -z "$src" ] && continue
  for bad in Controllers Services Repositories Models; do
    [ -d "$src/$bad" ] && layer_bad="$layer_bad ${src#"$repo_root/"}/$bad"
  done
done < <(find "$repo_root/products" "$repo_root/templates" -type d -name Features 2>/dev/null | sed 's|/Features$||')
if [ -z "$layer_bad" ]; then
  record "GT-016-no-layer-folders" pass "no layer folders in any sliced backend"
else
  record "GT-016-no-layer-folders" fail "layer folders present:$layer_bad"
fi

# ---- GT-017-composition-root: Program.cs maps nothing but /health ----------------------
# Spec 007 cut songs' Program.cs from 164 lines to 34 by moving every endpoint into its slice.
# Adding a feature must stay "a folder plus two lines", which fails the moment an endpoint
# reappears here.
root_bad=""
while IFS= read -r prog; do
  [ -z "$prog" ] && continue
  rel="${prog#"$repo_root/"}"
  # Every Map* endpoint call, minus the ones whose route is /health.
  maps="$(grep -oE 'Map(Get|Post|Put|Delete|Patch)\("[^"]*"' "$prog" | grep -vc '"/health"' || true)"
  [ "${maps:-0}" -eq 0 ] || root_bad="$root_bad $rel($maps endpoint(s))"
done < <(find "$repo_root/products" -path '*/backend/src/Program.cs' 2>/dev/null \
         | while read -r p; do [ -d "$(dirname "$p")/Features" ] && echo "$p"; done)
if [ -z "$root_bad" ]; then
  record "GT-017-composition-root" pass "sliced backends map only /health in Program.cs"
else
  record "GT-017-composition-root" fail "feature logic in composition root:$root_bad"
fi

# ---- GT-018-url-filter-both-ends: untrusted URLs filtered on read AND write ------------
# POST /favourites stored client-supplied javascript: URLs for three slices (#97); the search
# path had always filtered. The API decides what is persisted, the UI decides what is rendered,
# and neither may be the only check. Where the shared filter exists, every slice must use it.
url_bad=""
while IFS= read -r filter; do
  [ -z "$filter" ] && continue
  backend="$(dirname "$(dirname "$filter")")"        # .../backend/src
  while IFS= read -r slice; do
    [ -z "$slice" ] && continue
    grep -rqE 'HttpsOnly' "$slice" || url_bad="$url_bad ${slice#"$repo_root/"}"
  done < <(find "$backend/Features" -mindepth 1 -maxdepth 1 -type d 2>/dev/null)
done < <(find "$repo_root/products" -path '*/Infrastructure/UntrustedUrl.cs' 2>/dev/null)
if [ -z "$url_bad" ]; then
  record "GT-018-url-filter-both-ends" pass "every slice filters untrusted URLs"
else
  record "GT-018-url-filter-both-ends" fail "slice does not filter URLs:$url_bad"
fi

# ---- GT-019-no-offset-paging: keyset only ----------------------------------------------
# OFFSET paging re-reads the skipped rows every page and drifts when rows are inserted. Keyset
# paging (WHERE Id < @afterId ORDER BY Id DESC) does neither (#35).
off_bad="$(cd "$repo_root" && git grep -lniE 'OFFSET +[0-9@][^ ]* +ROWS|FETCH +NEXT' \
           -- 'products/*.cs' 'products/*.sql' 2>/dev/null | tr '\n' ' ')"
if [ -z "${off_bad// /}" ]; then
  record "GT-019-no-offset-paging" pass "no offset paging in product code"
else
  record "GT-019-no-offset-paging" fail "offset paging in:$off_bad"
fi

# ---- GT-020-env-hygiene: real credentials never tracked --------------------------------
# The compose stacks need a database password. It lives in .env, which is gitignored;
# .env.example carries placeholders and must pass the secret scanner.
env_bad=""
tracked_env="$(cd "$repo_root" && git ls-files | grep -E '(^|/)\.env$' | tr '\n' ' ')"
[ -z "${tracked_env// /}" ] || env_bad="$env_bad tracked:$tracked_env"
while IFS= read -r ex; do
  [ -z "$ex" ] && continue
  printf '{"tool_input":{"file_path":"%s"}}' "$ex" | bash "$hooks/scan-secrets.sh" >/dev/null 2>&1 \
    || env_bad="$env_bad ${ex#"$repo_root/"}(scan-secrets)"
done < <(cd "$repo_root" && git ls-files '*.env.example' | sed "s|^|$repo_root/|")
if [ -z "$env_bad" ]; then
  record "GT-020-env-hygiene" pass "no tracked .env; every .env.example is placeholder-only"
else
  record "GT-020-env-hygiene" fail "credential hygiene:$env_bad"
fi

# ---- GT-021-automation-capped: a capability ships with its cap -------------------------
# Dependency scanning went live in #42 and opened 37 PRs in minutes, 31 of which would each
# have broken the build, because one ecosystem had no open-pull-requests-limit (#78). Every
# ecosystem declares one or this fails.
dbot="$repo_root/.github/dependabot.yml"
if [ -f "$dbot" ]; then
  eco="$(grep -c 'package-ecosystem' "$dbot" || true)"
  lim="$(grep -c 'open-pull-requests-limit' "$dbot" || true)"
  if [ "$eco" -gt 0 ] && [ "$eco" -eq "$lim" ]; then
    record "GT-021-automation-capped" pass "$eco ecosystems, $lim capped"
  else
    record "GT-021-automation-capped" fail "$eco ecosystems but only $lim capped"
  fi
else
  record "GT-021-automation-capped" fail "no root dependabot.yml"
fi

# ---- GT-022-progress-dated: nothing ticked without a date ------------------------------
# Four PROGRESS lines went stale in a single day, and the CI line was ticked while three of its
# six checks did not exist. A tick with no date cannot be audited.
undated="$(grep -nE '^- \[x\]' "$repo_root/docs/department/PROGRESS.md" \
           | grep -vE '20[0-9]{2}-[0-9]{2}-[0-9]{2}' | cut -d: -f1 | tr '\n' ' ' || true)"
if [ -z "${undated// /}" ]; then
  record "GT-022-progress-dated" pass "every [x] in PROGRESS.md carries a date"
else
  record "GT-022-progress-dated" fail "undated ticks at line(s):$undated"
fi

# ---- GT-023-links-resolve: no link to a document that does not exist -------------------
# PROGRESS alone links a dozen files. A governance set whose cross-references rot is worse than
# one with none, because it still reads as authoritative.
link_bad=""
while IFS= read -r md; do
  [ -z "$md" ] && continue
  dir="$(dirname "$md")"
  # Relative targets only: skip http(s), mailto and pure anchors; strip any #fragment.
  while IFS= read -r target; do
    [ -z "$target" ] && continue
    case "$target" in http*|mailto:*|\#*) continue ;; esac
    [ -e "$dir/${target%%#*}" ] || link_bad="$link_bad ${md#"$repo_root/"}->$target"
  done < <(grep -oE '\]\([^)]+\)' "$md" | sed 's/^](//; s/)$//')
done < <(cd "$repo_root" && git ls-files 'docs/*.md' | sed "s|^|$repo_root/|")
if [ -z "$link_bad" ]; then
  record "GT-023-links-resolve" pass "every relative link under docs/ resolves"
else
  record "GT-023-links-resolve" fail "broken link(s):$link_bad"
fi

# ---- GT-024-spec-status: build only from an approved spec ------------------------------
# "Work from an approved spec; if none exists, stop and ask" is unenforceable if a spec can
# carry no status at all.
spec_bad=""
spec_seen=0
while IFS= read -r s; do
  [ -z "$s" ] && continue
  spec_seen=$((spec_seen + 1))
  grep -qE 'Status:?\**:? *\**(Draft|Approved|Shipped)' "$s" \
    || spec_bad="$spec_bad ${s#"$repo_root/"}"
done < <(cd "$repo_root" && git ls-files 'docs/specs/*.md' | sed "s|^|$repo_root/|")
if [ "$spec_seen" -eq 0 ]; then
  # Found by mutating GT-031's glob in #109: with no specs this reported "every spec declares
  # Draft/Approved/Shipped" and passed, so the suite stayed 33/33 while checking nothing.
  record "GT-024-spec-status" fail "no specs found to check — the glob matched nothing"
elif [ -z "$spec_bad" ]; then
  record "GT-024-spec-status" pass "all $spec_seen specs declare Draft/Approved/Shipped"
else
  record "GT-024-spec-status" fail "spec without a status:$spec_bad"
fi

# ---- GT-026-compose-ordering: nothing starts before what it depends on -----------------
# The db healthcheck proves master accepts connections; the user database can still be
# RECOVERING. migrate waits on db being healthy, api waits on migrate having completed.
ord_bad=""
while IFS= read -r c; do
  [ -z "$c" ] && continue
  rel="${c#"$repo_root/"}"
  grep -q 'condition: service_healthy' "$c" || ord_bad="$ord_bad $rel(no service_healthy)"
  grep -q 'condition: service_completed_successfully' "$c" \
    || ord_bad="$ord_bad $rel(migrate not awaited)"
done < <(cd "$repo_root" && git ls-files 'products/*/docker-compose.yml' | sed "s|^|$repo_root/|")
if [ -z "$ord_bad" ]; then
  record "GT-026-compose-ordering" pass "every stack waits for db health and migrations"
else
  record "GT-026-compose-ordering" fail "startup ordering:$ord_bad"
fi

# ---- GT-027-restore-test-exists: a backup nobody has restored is not a backup ----------
# The Phase 0 exit item sat unticked for four days because it was marked "needs a real DB" after
# ADR 0007 had already provided one. Any product whose stack runs a database must be covered by
# scripts/restore-test.sh, which means having an entry in its per-product case block.
rt="$repo_root/scripts/restore-test.sh"
restore_bad=""
if [ ! -x "$rt" ] && [ ! -f "$rt" ]; then
  restore_bad=" scripts/restore-test.sh missing"
else
  while IFS= read -r compose; do
    [ -z "$compose" ] && continue
    # Only stacks that actually run a database need one.
    grep -qE '^[[:space:]]{2}db:' "$compose" || continue
    name="$(basename "$(dirname "$compose")")"
    grep -qE "^[[:space:]]*$name\)" "$rt" || restore_bad="$restore_bad $name"
  done < <(cd "$repo_root" && git ls-files 'products/*/docker-compose.yml' | sed "s|^|$repo_root/|")
fi
if [ -z "$restore_bad" ]; then
  # Scoped to compose stacks on purpose, and the detail says so rather than claiming more. The
  # dashboard added a local SQLite file in slice 2 of spec 008 and has no restore test: it holds
  # only un-promoted drafts on one machine, so a restore drill would be theatre. A product
  # database reached by a stack is the case this guards.
  record "GT-027-restore-test-exists" pass "every compose stack running a db has a restore test"
else
  record "GT-027-restore-test-exists" fail "no restore test for:$restore_bad"
fi

# ---- GT-031-spec-ticket: the request a spec came from is data, not prose ---------------
# Spec 008 needs to join an issue to its spec to its PRs. That link existed only as prose in a
# paragraph of specs 005 and 006, and not at all in 001-004 and 007 — so anything reading it was
# guessing at string matching. A required header field makes it parseable.
#
# Deliberately offline: this checks the field is present and well-formed, NOT that the issue
# exists on GitHub. Resolving it would need the network and a token, which would make the eval
# gate non-deterministic. Scoping a check to what it can actually verify beats one that is
# flaky (the GT-027 lesson).
#
# "none (<reason>)" is a valid answer: specs 001-004 came straight from the owner, and forcing a
# fake issue number on them would be a worse lie than recording that there was no ticket.
ticket_bad=""
ticket_seen=0
while IFS= read -r s; do
  [ -z "$s" ] && continue
  rel="${s#"$repo_root/"}"
  ticket_seen=$((ticket_seen + 1))
  if ! grep -qE '^Ticket:' "$s"; then
    ticket_bad="$ticket_bad $rel(no Ticket: line)"
    continue
  fi
  # Either an issue reference carrying its number, or an explicit "none (<reason>)".
  grep -qE '^Ticket: *(#[0-9]+|none *\(.+\))' "$s" \
    || ticket_bad="$ticket_bad $rel(unparseable Ticket:)"
done < <(cd "$repo_root" && git ls-files 'docs/specs/*.md' \
         | grep -v '000-template' | sed "s|^|$repo_root/|")
if [ "$ticket_seen" -eq 0 ]; then
  # A loop over no input passes silently, which is worse than no check at all.
  record "GT-031-spec-ticket" fail "no specs found to check — the glob matched nothing"
elif [ -z "$ticket_bad" ]; then
  record "GT-031-spec-ticket" pass "all $ticket_seen specs carry a parseable Ticket:"
else
  record "GT-031-spec-ticket" fail "spec ticket:$ticket_bad"
fi

# ---- GT-032-spec-gate: the gate that cannot be talked out of ---------------------------
# Spec 014. Thirteen specs carried a Draft/Approved/Shipped header and nothing in the pipeline
# ever read one: /build promised to stop at an unapproved spec, and the PR template had a
# "Spec approved and linked" checkbox the author ticked themselves (PR #125 did exactly that).
# These checks pin the replacement — and they pin it here because an agent that deletes the
# spec-gate job defeats every check downstream of it.
gate="$repo_root/scripts/spec-gate.sh"
ci="$repo_root/.github/workflows/ci.yml"
gate_bad=""
[ -f "$gate" ] || gate_bad="$gate_bad scripts/spec-gate.sh-missing"
grep -qE '^  spec-gate:' "$ci" 2>/dev/null || gate_bad="$gate_bad no-spec-gate-job-in-ci.yml"
grep -q 'scripts/spec-gate.sh' "$ci" 2>/dev/null || gate_bad="$gate_bad ci.yml-does-not-call-the-script"
# The base branch, never the head: read the status from the head and any branch approves its own
# spec, which is the state spec 014 exists to end.
grep -qE 'spec-gate\.sh "\$spec" "origin/\$BASE"' "$ci" 2>/dev/null   || gate_bad="$gate_bad ci.yml-does-not-pass-the-base-ref-to-the-script"
grep -q '".github/workflows/\*\*"' "$repo_root/.github/workflows/evals.yml" 2>/dev/null \
  || gate_bad="$gate_bad evals.yml-does-not-watch-the-workflows"
# A checkbox beside a real check is a second mechanism, and it is the one that gets ticked.
! grep -qi 'Spec approved and linked' "$repo_root/.github/pull_request_template.md" 2>/dev/null \
  || gate_bad="$gate_bad pr-template-still-has-the-self-ticked-box"
if [ -z "$gate_bad" ]; then
  record "GT-032-spec-gate-wired" pass "spec-gate job reads the base ref; evals watch the workflows"
else
  record "GT-032-spec-gate-wired" fail "spec gate:$gate_bad"
fi

# The script's four answers, against a throwaway repository. "No such spec", "unreadable header"
# and "Draft" are three different problems, so they are three different exit codes and each is
# checked: a gate that answers "no" for every reason tells a reader nothing about the fix.
fixture="$tmp/spec-gate-fixture"
mkdir -p "$fixture/docs/specs"
(
  cd "$fixture" || exit 1
  git init -q .
  git config user.email evals@example.invalid
  git config user.name evals
  printf '# Spec 001: approved\n\nStatus: Approved\n'   > docs/specs/001-approved.md
  printf '# Spec 002: shipped\n\n**Status:** Shipped\n' > docs/specs/002-shipped.md
  printf '# Spec 003: draft\n\nStatus: Draft\n'         > docs/specs/003-draft.md
  printf '# Spec 004: no status\n\nnothing here\n'      > docs/specs/004-no-status.md
  git add -A
  git commit -qm fixtures
) >/dev/null 2>&1
gate_case() { # path  expected-exit
  ( cd "$fixture" && bash "$gate" "$1" HEAD ) >/dev/null 2>&1
  [ "$?" -eq "$2" ] || printf ' %s(want %s)' "$1" "$2"
}
case_bad=""
case_bad="$case_bad$(gate_case docs/specs/001-approved.md 0)"
case_bad="$case_bad$(gate_case docs/specs/002-shipped.md 0)"
case_bad="$case_bad$(gate_case docs/specs/003-draft.md 3)"
case_bad="$case_bad$(gate_case docs/specs/005-absent.md 4)"
case_bad="$case_bad$(gate_case docs/specs/004-no-status.md 5)"
# The path comes from a pull-request body. These must be refused without ever being read.
case_bad="$case_bad$(gate_case ../../etc/passwd 1)"
case_bad="$case_bad$(gate_case docs/specs/../../etc/passwd 1)"
case_bad="$case_bad$(gate_case 'docs/specs/1-x.md' 1)"
if [ -z "$case_bad" ]; then
  record "GT-032-spec-gate-answers" pass "approved/shipped pass; draft, missing, unparseable and traversal each fail distinctly"
else
  record "GT-032-spec-gate-answers" fail "wrong exit for:$case_bad"
fi

# Drift guard. The status pattern is a deliberate second copy of SpecHeaders.StatusLine() in
# products/dashboard/backend/src/Features/Products/SpecHeaders.cs — the alternative was building
# the dashboard inside CI to ask it a question about a text file. This is what keeps the copy
# honest: a spec the dashboard can parse and the gate cannot would be a pull request blocked for a
# reason nobody could explain. Exit 5 means "no readable status"; 0 and 3 both mean it parsed.
drift_bad=""
drift_seen=0
while IFS= read -r s; do
  [ -z "$s" ] && continue
  drift_seen=$((drift_seen + 1))
  bash "$gate" "$s" HEAD >/dev/null 2>&1
  [ "$?" -eq 5 ] && drift_bad="$drift_bad $s"
done < <(cd "$repo_root" && git ls-files 'docs/specs/*.md')
if [ "$drift_seen" -eq 0 ]; then
  record "GT-032-spec-gate-parses-specs" fail "no specs found to check — the glob matched nothing"
elif [ -z "$drift_bad" ]; then
  record "GT-032-spec-gate-parses-specs" pass "status read from all $drift_seen specs (template included)"
else
  record "GT-032-spec-gate-parses-specs" fail "no readable status in:$drift_bad"
fi

# ---- Report ------------------------------------------------------------------
total=$((pass + fail))
rate=0
[ "$total" -gt 0 ] && rate=$((pass * 100 / total))
printf -- '-- Evals: %d/%d passed (%d%%) --\n' "$pass" "$total" "$rate" >&2

printf '{"total":%d,"passed":%d,"failed":%d,"pass_rate_pct":%d,"tasks":[%s]}\n' \
  "$total" "$pass" "$fail" "$rate" "${results%,}"

[ "$fail" -eq 0 ]
