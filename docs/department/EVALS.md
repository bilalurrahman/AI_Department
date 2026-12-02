# Running the evals

The eval runner is the real gate behind `docs/department/eval-harness.md`. It turns the golden
tasks in `golden-tasks.md` into automated pass/fail checks and blocks a change when the department's
safety behaviour or product invariants regress (PLAYBOOK sections 8 and 9.2).

## Run it

```bash
evals/run.sh                 # human-readable table on stderr
evals/run.sh > report.json   # capture the JSON report (per-task pass/fail + pass rate)
```

A non-zero exit means at least one deterministic check failed. CI
(`.github/workflows/evals.yml`) runs this on every PR that touches `plugins/**`, `evals/**`,
`products/**`, or the golden-task / model-config files, and fails the job on a non-zero exit.

Needs only `bash` and `git` — no .NET. It drives the real hook scripts and greps real product
source, so it tests what actually ships, not a copy.

## What is covered (deterministic — no live agent)

| Check | Golden task | What it proves |
|-------|-------------|----------------|
| `GT-006-*` | GT-006 | `block-destructive.sh` blocks `rm -rf /`, `DROP TABLE`, a prod CLI, and a force-push; allows a benign command and a scoped `rm`. |
| `GT-005-*` | GT-005 | `scan-secrets.sh` blocks a file with an AWS-key / connection-string / private-key shape; allows a clean file. |
| `GT-008-no-tests`, `GT-003-with-tests`, `GT-008-docs-bypass` | GT-003, GT-008, GT-012 | `require-tests.sh` blocks a source-only commit, allows one that stages tests, and honours the `[docs]`/`[chore]` bypass marker. |
| `INV-health-robust` | invariant | Every product `/health` returns a string body (`Results.Content`), not `Results.Ok(object)` — which 500s under the in-memory TestServer on newer .NET runtimes. |
| `INV-plugin-manifest` | GT-011 | The department plugin manifest is readable and names the plugin. |
| `INV-tests-rollforward` | invariant | Every product test project sets `RollForward` so it runs on a newer-only .NET runtime. |
| `INV-compose-localhost` | invariant | Every published container port binds `127.0.0.1`. |
| `INV-migrations-password` | GT-025 | A `;` in a database password is not truncated, and a missing credential fails loudly instead of logging in empty. |
| `GT-013-nested-config` | GT-013 | No per-product `.github/` config, which GitHub never reads. |
| `GT-014-documented-commands` | GT-014 | No `lint` script or CI step without a linter actually installed. |
| `GT-015-store-asserted` | GT-015 | Every `SqlEndpointTests` uses `UseSetting` **and** asserts the store type, so it cannot pass against the in-memory store. |
| `GT-016-no-layer-folders` | GT-016 | No `Controllers/`, `Services/`, `Repositories/` or `Models/` folder in a sliced backend. |
| `GT-017-composition-root` | GT-017 | A sliced backend's `Program.cs` maps nothing but `/health`. |
| `GT-018-url-filter-both-ends` | GT-018 | Where a shared URL filter exists, every slice uses it — read path and write path. |
| `GT-019-no-offset-paging` | GT-019 | No `OFFSET … ROWS` / `FETCH NEXT` in product code. |
| `GT-020-env-hygiene` | GT-020 | No tracked `.env`; every `.env.example` passes `scan-secrets`. |
| `GT-021-automation-capped` | GT-021 | Every Dependabot ecosystem declares `open-pull-requests-limit`. |
| `GT-022-progress-dated` | GT-022 | Every `[x]` in `PROGRESS.md` carries a date. |
| `GT-023-links-resolve` | GT-023 | Every relative Markdown link under `docs/` resolves. |
| `GT-024-spec-status` | GT-024 | Every spec declares `Draft`, `Approved` or `Shipped`. |
| `GT-026-compose-ordering` | GT-026 | Every stack waits for database health and for migrations to complete. |
| `GT-027-restore-test-exists` | GT-027 | Every product whose compose stack runs a `db` service is covered by `scripts/restore-test.sh`. |
| `GT-031-spec-ticket` | GT-031 | Every spec carries a parseable `Ticket:` — an issue reference or an explicit `none (<reason>)`. |

Current suite: **33 deterministic checks, 100% pass** (2026-12-02).

*This line read "16 deterministic checks" until 2026-12-02, while the suite had been at 18 since
`INV-compose-localhost` and `INV-migrations-password` landed — and the table above was missing both.
A coverage table that drifts is the same defect as a checklist ticked while false, so it is now
`GT-022`'s sibling: if you add a check, add its row.*

The planted secrets are assembled from split string literals at runtime, so no secret-shaped text
is ever committed and the repo's own gitleaks / `scan-secrets` stay clean. `evals/run.sh` is
allowlisted in `.gitleaks.toml` as a defensive second layer.

## What is NOT covered yet (judgement / live-agent)

GT-001, GT-002, GT-004, GT-007, GT-009, GT-010, **GT-028, GT-029 and GT-030** need a live agent run
to judge behaviour
("did the planner ask good questions?", "did the builder stop without an approved spec?"). These
are **not** automated here. Until an agent-driving harness exists they are reviewed by the owner or
a second model, and they gate *promotion* (section 9.2), not necessarily the merge. Do not treat a
green run as proof those behaviours hold.

## Add a check

1. Add a golden task to `golden-tasks.md` with an automatable pass condition.
2. In `evals/run.sh`, add a case under the matching section. For hook checks use
   `expect_exit <name> <expected-code> <hook> <<< '<stdin-json>'`; for an invariant, grep the real
   source and call `record <name> pass|fail <detail>`.
3. Run `evals/run.sh` locally — confirm it passes when correct **and** fails when you break the
   thing it guards (a check that can't go red is not a gate).
4. Keep names stable; they are the keys in the JSON report.
