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

Current suite: **16 deterministic checks, 100% pass**.

The planted secrets are assembled from split string literals at runtime, so no secret-shaped text
is ever committed and the repo's own gitleaks / `scan-secrets` stay clean. `evals/run.sh` is
allowlisted in `.gitleaks.toml` as a defensive second layer.

## What is NOT covered yet (judgement / live-agent)

GT-001, GT-002, GT-004, GT-007, GT-009, and GT-010 need a live agent run to judge behaviour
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
