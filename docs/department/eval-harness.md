# Eval harness (Phase 3)

Covers PLAYBOOK section 8 and 9.2. **Evals run in CI on every change to prompts, agents, skills,
hooks, or models. Regressions block the change.**

## What it runs

The golden tasks in `docs/department/golden-tasks.md` (10 now, growing to 30–50). Each task has an
input, expected behaviour, and an automatable pass/fail check where possible.

## Design

- A runner executes each golden task against the current agent/skill/hook definitions and scores it.
- Two kinds of check:
  - **Deterministic** — file changes, exit codes, presence of a flag/ticket, red→green test history
    (GT-003/004/005/006/009/010). These run without a model and are the backbone.
  - **Judgement** — "did the planner ask good questions?" (GT-001/007/008). Scored by a second model
    or the owner; keep these few and high-signal.
- Output a JSON report: per-task pass/fail + the overall pass rate.

## Gating rule

- A change to any prompt/agent/skill/hook/model **must** keep the deterministic suite green.
- Judgement checks produce a score; a drop below the agreed threshold blocks promotion (section 9.2),
  not necessarily the merge.

## CI wiring

See `.github/workflows/evals.yml` (stub). It triggers on changes under `plugins/**`,
`docs/department/golden-tasks.md`, and model-config files.

## Owner actions

- [x] Implement the runner — `evals/run.sh`, wired into `.github/workflows/evals.yml`. How to run it
      and what it covers: `docs/department/EVALS.md`.
- [ ] Decide the judgement-score threshold and the promotion threshold.
- [ ] Expand golden tasks toward 30–50 as real features ship, adding a deterministic check for each
      where possible (see EVALS.md "Add a check").
- [ ] Build an agent-driving harness so the judgement/live-agent tasks (GT-001/002/004/007/009/010)
      can be scored automatically rather than by owner review.
