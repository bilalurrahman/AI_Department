# AI Department

A software engineering department run by one human owner supported by AI agents.
This repo holds the governance, templates, and pipeline that let a request become shipped,
monitored software with minimal human effort.

> **📐 New here? Read the [design guide](docs/DESIGN.md)** — what this is, with architecture and
> flow diagrams.
>
> **Status: Phase 1 — Core flow.** The department plugin is built and one demo feature has been
> shipped through the full flow to a merged PR. Phases 2–3 are scaffolded (specs + CI stubs).
> No cloud/production yet — see [`docs/department/PROGRESS.md`](docs/department/PROGRESS.md).

## Where things are

| Path | What |
|---|---|
| [`docs/DESIGN.md`](docs/DESIGN.md) | **Design guide** — architecture, flow, and safety diagrams |
| `docs/department/PLAYBOOK.md` | The full phased plan (source of truth for process) |
| `docs/department/PROGRESS.md` | Checklist status per phase |
| `docs/department/` | Governance: policy, DoD, data classification, cost, secrets, incidents, backup, board |
| `docs/adr/` | Architecture Decision Records |
| `docs/specs/` | Feature specs (one per feature) |
| `docs/runbooks/` | Operational runbooks |
| `plugins/department/` | The Claude Code plugin: subagents, skills, commands, safety hooks |
| `.github/workflows/` | CI and eval pipelines for this repo |
| `scripts/hooks/` | Safety hook scripts (used by the Phase 1 plugin) |
| `templates/product-template/` | Skeleton for a new product repo (.NET + SQL Server + Angular) |
| `products/` | Products built from the template (e.g. `example-app`) |

## How to use this repo with Claude Code

1. Read `CLAUDE.md` and `docs/department/PLAYBOOK.md`.
2. Follow the current phase only (see `CLAUDE.md` → Current phase).
3. Stop at every **HUMAN GATE**.

## Engineering conventions

Standing rules for every product, project and feature — summary in [`CLAUDE.md`](CLAUDE.md) →
*Engineering conventions*, full backend rules in
[`templates/product-template/backend/CLAUDE.md`](templates/product-template/backend/CLAUDE.md).

| Convention | Applies to | What it means |
|---|---|---|
| [**ponytail** skill](https://github.com/DietrichGebert/ponytail) | backend + frontend | Active before any product code is written. Smallest change that fully solves the task — never at the cost of validation, security, error handling or accessibility. |
| **Vertical slices** | backend | `Features/<Feature>/` + `Infrastructure/`; `Program.cs` is a composition root with no feature logic. |
| **CQRS** | backend | Commands and queries are separate types with separate handlers; a query handler never writes. |
| **MediatR** | backend | Endpoints dispatch to a handler and do nothing else; validation and logging live in pipeline behaviours. |

Install ponytail once, as the owner:

```text
/plugin marketplace add DietrichGebert/ponytail
/plugin install ponytail@ponytail
```

> **Honest status.** Only `products/songs/backend` is in vertical slices today, and it has **no
> CQRS and no MediatR yet**. The other three products are flat. These rules bind new backend work;
> converting existing products is a refactor that needs its own approved spec per product.

## Roadmap

- **Phase 0** — Foundations: scaffold. ✅
- **Phase 1** — Core flow with agents (planner/builder/gatekeeper/ops plugin). ← we are here
- **Phase 2** — Autonomy and operations (triage, deps, release, incident agents). 📋 scaffolded
- **Phase 3** — Scale and hardening (evals in CI, second product, onboarding). 📋 scaffolded
