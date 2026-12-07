# Autonomous agents (Phase 2)

Covers PLAYBOOK section 7. Each agent is **event- or schedule-driven**, has its **own scoped token**
and **cost cap**, a **kill switch**, and tests. Routine, reversible work only. **No agent takes a
production-impacting action without review in Phases 0–3.**

> **Scaffold note:** these are one-page specs plus config stubs. Implementing them needs a live repo,
> scoped tokens, and the Phase 2 billing setup (`cost-control.md`). Start with the **triage bot**.

---

## Triage bot — L3

- **Trigger:** new ticket / new issue.
- **Inputs:** ticket title + body (untrusted), existing labels, open tickets (for dedupe).
- **Allowed:** add labels, dedupe, request missing info, draft a priority score, comment.
- **Forbidden:** close tickets, change code, touch any deploy or secret.
- **Token scope:** issues: read/write; no code, no deploy.
- **Cost cap:** per-run + monthly (see `cost-control.md`); loop/retry limit.
- **Kill switch:** disable the workflow.
- **Tests:** GT-002 (injection in ticket), dedupe of a known duplicate, missing-info request.

## Dependency updater — L3

> **Status: LIVE since 2026-11-30, ahead of the Phase 2 gate.** `.github/dependabot.yml` was added
> in #42 to satisfy the Definition of Done's "dependency scan" line, and it is this agent: weekly
> trigger, opens PRs, never merges, kill switch exactly as specified below. Its *capped number of
> PRs per run* was missing from one ecosystem, and it opened **37 PRs in minutes — 31 of them
> major-version bumps that would each have broken a version-pinned stack**. Caps and major-version
> ignores were added in #78 and 38 PRs were closed. Nothing merged; no model budget was spent,
> since Dependabot is GitHub's own service rather than an LLM agent.
>
> Two lessons worth keeping: the guardrail that was missing was the one this spec already named,
> and the DoD's Phase 1 requirement for dependency *scanning* collides with this document gating
> the dependency *updater* to Phase 2. The line is whether the process opens PRs on its own. It
> does, so it is this agent. **The other four remain off** — see `GO-LIVE.md` §7.
>
> **Owner decision 2026-11-30: it stays running under its new caps**, as a deliberate scoped
> exception to the Phase 2 gate — it cannot merge, it spends no model budget, and it satisfies a
> Phase 1 DoD line. Kill switch unchanged: delete `.github/dependabot.yml`. The exception covers
> this agent only.

- **Trigger:** weekly schedule.
- **Inputs:** manifest/lock files, advisory feeds.
- **Allowed:** open PRs with updates, run tests. **Never merge.**
- **Forbidden:** merge, change app code beyond the dependency bump, touch secrets.
- **Token scope:** contents: write (branch), pull-requests: write.
- **Cost cap:** monthly; capped number of PRs/run.
- **Kill switch:** disable the schedule (`dependabot.yml` or the workflow).
- **Tests:** PR opened on a known outdated dep; CI runs; no auto-merge.

## Release agent — L3

- **Trigger:** merge to main.
- **Inputs:** merged PRs, specs, changelog.
- **Allowed:** draft release notes + changelog, update docs.
- **Forbidden:** deploy to production, tag production releases without the owner gate.
- **Token scope:** contents: write (docs/notes), pull-requests: read.
- **Kill switch:** disable the workflow.
- **Tests:** release notes generated from a merged PR set; no production action.

## Incident agent — L1–L2

- **Trigger:** alert fires (Sev1–2 page the owner).
- **Inputs:** alert payload, logs, metrics, runbooks.
- **Allowed:** open an incident ticket, gather logs/context, suggest runbook steps, notify owner.
- **Forbidden:** **change production** (any config, scale, deploy, or data). Suggest only.
- **Token scope:** issues: write; logs/metrics: read-only; no deploy, no prod write.
- **Kill switch:** revoke its token.
- **Tests:** drill — simulated alert produces a ticket + gathered context + owner page, no prod change.

## Stale cleanup — L4

- **Trigger:** weekly schedule.
- **Inputs:** tickets older than a threshold.
- **Allowed:** comment a warning, then close stale tickets after the warning window.
- **Forbidden:** touch anything but stale tickets; close recently active or labelled-keep tickets.
- **Token scope:** issues: write.
- **Kill switch:** disable the schedule.
- **Tests:** warns before closing; respects a `keep` label; does not touch active tickets.

---

## Guardrails that apply to all (sections 3, 9.1, 9.3)

- Start at the stated level; promote only on the evidence rule (9.2): sustained passing evals +
  clean review over ≥1 month.
- Agents that read untrusted content do **not** also hold write access to sensitive systems.
- Every run is traced: trigger, inputs, tools, outputs, tokens, cost, duration, result (9.4).
- Hard spend caps + loop/retry limits; a run exceeding a limit stops and alerts.
- Unattended runs use **API-key billing with hard caps**, never a personal interactive subscription.
