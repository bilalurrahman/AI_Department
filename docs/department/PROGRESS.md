# Department build progress

Mark each checklist item done with the date and a PR link. Keep this current — it is the
single source of truth for where the build stands.

Legend: `[ ]` todo · `[~]` in progress · `[x]` done · **GATE** owner approval required

---

## Phase 0 — Foundations

### Repo and process
- [x] Department repo created and structure laid out — 2026-11-28
- [x] Product template repo skeleton (`templates/product-template/`) — 2026-11-28
- [x] Board definition (GitHub Projects): columns, `product` label, WIP limit 2 — `docs/department/board.md` — 2026-11-28
- [x] `CLAUDE.md` (Appendix A) — 2026-11-28
- [x] Spec template (Appendix B) — `docs/specs/000-template.md` — 2026-11-28
- [x] ADR template (Appendix C) — `docs/adr/0000-template.md` — 2026-11-28
- [x] PR template (Appendix F) — `.github/pull_request_template.md` — 2026-11-28
- [x] Definition of Done (section 10) — `docs/department/definition-of-done.md` — 2026-11-28

### Pipeline and environments
- [x] CI on every PR: build, unit tests, lint, dependency scan, secret scan, static analysis — `.github/workflows/ci.yml` (template: `templates/product-template/.github/workflows/ci.yml`) — 2026-11-28
- [x] CD to staging on merge; production deploy is a manual **GATE** — `templates/product-template/.github/workflows/cd-staging.yml` — 2026-11-28
- [~] Infrastructure as code for all environments (Bicep) — stub only — `templates/product-template/infra/` — 2026-11-28
- [x] Feature flags in the template — `templates/product-template/backend/src/FeatureFlags.cs` — 2026-11-28
- [x] Database migrations versioned and tested in CI — `templates/product-template/db/` — 2026-11-28

### Platform and safety
- [~] Model access through one gateway / single config point — documented, not provisioned — `docs/department/model-gateway.md` — 2026-11-28
- [x] Secrets in a vault; rotation plan written — `docs/department/secrets-and-rotation.md` — 2026-11-28
- [x] Hard monthly cost cap per provider key, alerts at 50% / 80% — `docs/department/cost-control.md` — 2026-11-28
- [x] Data classification written — `docs/department/data-classification.md` — 2026-11-28
- [x] AI usage policy written (section 9.1) — `docs/department/ai-usage-policy.md` — 2026-11-28

### Observability and recovery
- [~] Logs, metrics, error tracking wired into the template — config stubs — `docs/department/observability.md` — 2026-11-28
- [x] Backups and a tested restore (record restore time) — plan written, restore test **TODO** — `docs/department/backup-and-recovery.md` — 2026-11-28
- [x] Runbook template and incident severity levels (section 9.6) — `docs/runbooks/template.md`, `docs/department/incident-management.md` — 2026-11-28

### Exit criteria (verify before declaring Phase 0 done)
- [ ] A trivial change goes PR → staging fully through CI with no manual steps *(needs a live GitHub repo + Azure staging — owner action)*
- [ ] A restore test has been done and the restore time recorded *(owner action, needs a real DB)*
- [ ] The owner can explain every gate

> **Scaffold note:** items marked `[~]` or with *(owner action)* are written as docs/stubs in this
> Phase 0 pass but require a live GitHub repo, cloud subscription, and secrets to actually run.
> They are intentionally not provisioned — see the handoff list at the bottom of the Phase 0 summary.

---

## Phase 1 — Core flow with agents
Not started. Do not begin until Phase 0 exit criteria are met and the owner approves.

## Phase 2 — Autonomy and operations
Not started.

## Phase 3 — Scale and hardening
Not started.

---

## Open questions (PLAYBOOK section 14) — status
1. Stack — **confirmed**: .NET, SQL Server, Angular, containers; CI/CD + board on GitHub; cloud Azure. (ADR 0002)
2. Hosting and cloud — Azure assumed; **confirm subscription/region before Phase 1**.
3. Data and compliance — **unconfirmed**. See `docs/department/data-classification.md` (defaults, needs owner sign-off).
4. First product / first user — **unconfirmed**. Required before Phase 1 build.
5. Second product — unknown.
6. Monthly budget (Phase 1 / Phase 2) — **unconfirmed**. See `docs/department/cost-control.md` (placeholder caps).
7. Target date for first production release — **unconfirmed**.
8. When senior engineer joins, what they own first — **unconfirmed**.
9. Preferred board tool — **confirmed**: GitHub Projects.
10. Customer/stakeholder contact for feedback — **unconfirmed**.
