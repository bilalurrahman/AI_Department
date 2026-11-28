# AI Department

A software engineering department run by one human owner supported by AI agents.
This repo holds the governance, templates, and pipeline that let a request become shipped,
monitored software with minimal human effort.

> **Status: Phase 0 — Foundations (scaffold).** Docs, templates, and CI/CD config stubs only.
> No cloud resources or real deploys yet.

## Where things are

| Path | What |
|---|---|
| `docs/department/PLAYBOOK.md` | The full phased plan (source of truth for process) |
| `docs/department/PROGRESS.md` | Checklist status per phase |
| `docs/department/` | Governance: policy, DoD, data classification, cost, secrets, incidents, backup, board |
| `docs/adr/` | Architecture Decision Records |
| `docs/specs/` | Feature specs (one per feature) |
| `docs/runbooks/` | Operational runbooks |
| `.github/workflows/` | CI and CD-staging pipelines for this repo |
| `scripts/hooks/` | Safety hook scripts (used by the Phase 1 plugin) |
| `templates/product-template/` | Skeleton for a new product repo (.NET + SQL Server + Angular) |

## How to use this repo with Claude Code

1. Read `CLAUDE.md` and `docs/department/PLAYBOOK.md`.
2. Follow the current phase only (see `CLAUDE.md` → Current phase).
3. Stop at every **HUMAN GATE**.

## Roadmap

- **Phase 0** — Foundations: this scaffold. ← we are here
- **Phase 1** — Core flow with agents (planner/builder/gatekeeper/ops plugin).
- **Phase 2** — Autonomy and operations (triage, deps, release, incident agents).
- **Phase 3** — Scale and hardening (evals in CI, second product, onboarding).
