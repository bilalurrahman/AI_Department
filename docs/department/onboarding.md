# Onboarding pack — senior software engineer

Covers PLAYBOOK section 8. Goal: a new engineer ships a change in their **first week** using only
this pack.

## Day 1 — orientation

- Read `README.md`, this file, and `docs/department/PLAYBOOK.md` (skim; it's the process source).
- Read the ADR index below. Read `CLAUDE.md` (the rules every contributor and agent follows).
- Set up locally: `templates/product-template/README.md` (backend `dotnet`, frontend `npm`, db script).

## How the department works

- **Flow:** `intake → spec → build → verify → ship` with owner **gates** at spec-approve,
  merge, and production-release. See `docs/department/orchestrator.md`.
- **Agents:** `planner` (specs/ADRs), `builder` (code+tests), `gatekeeper` (review, read-only),
  `ops` (CI/CD, staging, release notes). Definitions in `plugins/department/agents/`.
- **Autonomy ladder:** PLAYBOOK §3. Agents are L2–L3; production never above L2 in Phases 0–3.
- **Knowledge layer:** specs, ADRs, runbooks, code — all in the repo (`docs/department/knowledge-layer.md`).

## How to override the agents

- You can edit any agent output directly — nothing an agent produces is final until the owner gate.
- Disable the plugin or a hook if it blocks you: hooks live in `plugins/department/hooks/hooks.json`;
  understand why a hook fired before bypassing it (they enforce secrets/destructive/tests rules).
- Kill switches for autonomous agents: `docs/department/autonomous-agents.md`.

## Index

- **ADRs:** `docs/adr/` — start with 0001 (record decisions) and 0002 (stack & platform).
- **Policies:** `ai-usage-policy.md`, `data-classification.md`, `secrets-and-rotation.md`,
  `cost-control.md`.
- **Ops:** `incident-management.md`, `backup-and-recovery.md`, `observability.md`,
  `docs/runbooks/`.
- **Process:** `board.md`, `definition-of-done.md`, `weekly-rhythm.md`, `golden-tasks.md`.

## First-week tasks (suggested)

1. Ship a tiny real change end to end through the flow (find a small `type:chore` ticket).
2. Write one ADR for a decision you touch.
3. Add one golden task from a gap you notice.
4. Run the restore test (`backup-and-recovery.md`) and record the time.

## What to ask the owner (not yet written down)

- Section 14 open questions still open: first product details, budget, compliance constraints,
  release date. See `PROGRESS.md`.
