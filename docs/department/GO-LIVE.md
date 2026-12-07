# Go-live: owner handoff checklist

Everything the AI department could build in software is built: the plugin, the pipeline config,
the templates, a demo product shipped end-to-end, a second product onboarded, and a live eval gate.
This file is the **single list of what only the owner can do** — the steps that need your accounts,
your money, and your business decisions. None of it can be done by an agent.

Work top to bottom. Each item says *why it is yours* and *what "done" looks like*. When an item is
finished, tick it here and in `PROGRESS.md` with the date.

> Legend: **[DECISION]** a call only you can make · **[ACCOUNT]** needs your cloud/provider login ·
> **[MONEY]** incurs cost · **[GATE]** a safety gate that must stay owner-controlled.

---

## 1. Business decisions (PLAYBOOK section 14) — do these first

Nothing below them should start until these are answered; the whole pipeline points at a product
that does not exist yet.

- [ ] **[DECISION] First product and first user** (§14 Q4). What is the real first product, and who
      is the first user? Record it in a new `docs/specs/NNN-*.md`. *Done:* a spec exists and is
      approved. (The `example-app` export demo exercised the pipeline; it is not the real product.)
- [ ] **[DECISION] Data & compliance** (§14 Q3). Confirm or correct the defaults in
      `data-classification.md` (what data classes the product handles, retention, any GDPR/PII/PCI
      obligations). *Done:* you have signed off the classification doc.
- [ ] **[DECISION] [MONEY] Monthly budget** (§14 Q6). Set the Phase 1 and Phase 2 caps in
      `cost-control.md` (they are placeholders). *Done:* real caps + alert thresholds agreed.
- [ ] **[DECISION] Target date for first production release** (§14 Q7).
- [ ] **[DECISION] Senior-engineer scope** (§14 Q8) and **stakeholder/feedback contact** (§14 Q10) —
      needed before Phase 2, not before first ship.

## 2. Cloud & identity (Azure) — [ACCOUNT] [MONEY]

The Bicep in `templates/product-template/infra/` and the CD workflows are stubs. They need a real
subscription to run.

- [ ] **Azure subscription + resource groups** for `staging` and `production`. *Done:* both exist.
- [ ] **Azure OIDC federation for GitHub Actions** (no long-lived cloud keys in CI). Add the
      `AZURE_CLIENT_ID` / `AZURE_TENANT_ID` / `AZURE_SUBSCRIPTION_ID` GitHub secrets. *Done:* the
      staging CD workflow can authenticate to Azure.
- [ ] **Flesh out `infra/main.bicep`** from stub to the real staging resources (app host, SQL,
      Key Vault). *Done:* `az deployment` provisions staging.
- [ ] **[GATE] Production environment protection.** In GitHub → Settings → Environments, create
      `staging` and `production`; set `production` to **required reviewers = you**. *Done:* a
      production deploy pauses for your approval. This gate must never be automated away.

## 3. Secrets & data — [ACCOUNT]

- [ ] **Azure Key Vault** provisioned; move every secret there per `secrets-and-rotation.md`. No
      secrets in the repo (the `scan-secrets` hook and gitleaks enforce this). *Done:* app reads
      config from Key Vault.
- [ ] **Database + connection string** in Key Vault; wire `ConnectionStrings__Default`. *Done:*
      `db/apply-migrations.sh` runs against staging.
- [ ] **[MONEY] Restore test** (PROGRESS Phase 0 exit criterion). Take a backup, restore it to a
      scratch database, and record the restore time in `backup-and-recovery.md`. *Done:* a real
      restore time is written down. This cannot be simulated — it needs a real DB.

## 4. Model gateway & cost caps — [ACCOUNT] [MONEY]

- [ ] **Provision the single model-access path** described in `model-gateway.md` (one config point /
      proxy for all agent model calls). *Done:* agents reach models through one keyed path.
- [ ] **[MONEY] Hard monthly cap + 50% / 80% alerts** per provider key (`cost-control.md`). *Done:*
      a key cannot exceed its cap and you get the alerts.

## 5. Board — [ACCOUNT]

- [ ] **Create the GitHub Project** per `board.md` (columns, `product` label, WIP limit 2) and link
      this repo. *Done:* issues/PRs flow across the board.

## 6. Branch protection on `main` — [GATE]

This is a GitHub **Settings** change, so only the owner can make it. Until it is made, every CI
check in this repository — including the `spec-gate` job from
[spec 014](../specs/014-spec-gate.md) — only *reports*. A red check does not stop a merge today.

- [ ] **Require pull requests and the checks on `main`**: Settings → Branches → Add rule for
      `main` → require a pull request before merging, and require these status checks to pass:
      `checks`, `lint`, `spec-gate`, `dotnet`, `frontend`, `golden-tasks`. *Done:* a pull request
      with a failing `spec-gate` cannot be merged, and a direct push to `main` is refused.

Why it is the most valuable item on this page: the department's gates are all advisory without it.
Spec 014 built a check that an agent cannot talk its way past, and this is the step that turns that
check from a message into a gate. Verify it the way spec 014's rollout says — open one pull request
that names no spec and confirm the merge button is actually blocked — before trusting it.

## 7. Phase 2 — autonomy (only after Phase 1 has shipped a real feature) — [GATE] [MONEY]

Do **not** start these until **both** preconditions below are true. Enabling autonomous agents
early is explicitly out of bounds (`CLAUDE.md`, `autonomous-agents.md`).

**Precondition 1 — a real feature has reached production.** Production means an Azure environment
(§2–3 of this document). [ADR 0007](../adr/0007-local-container-stack-is-the-deployment-target.md)
made the local container stack the *deployment target* for the Definition of Done, and that
**does not satisfy this gate**. Stated explicitly because the wording used to say
"PR → staging → production" and ADR 0007 removed "staging" as a concept, leaving room to argue that
`docker compose up` counts. It does not. The gate exists because autonomy is unsafe without the
things production brings and local deployment lacks: **alerting** (ADR 0007 defers it), a
**tested restore** (§3, still untried), and an environment where an agent's mistake is visible
without someone watching a terminal.

**Precondition 2 — real budget caps are live.** `cost-control.md` still reads `$TBD` for all three
scopes, and §14 Q6 is unconfirmed. Phase 1 closed its cost criterion by tracking **agent minutes
and turns**, which is deliberately not currency — it does not satisfy this precondition.

> **One of the five is already running, by accident.** The **dependency updater** below is
> Dependabot, and `.github/dependabot.yml` — added in #42 to satisfy the Definition of Done's
> "dependency scan" — is the kill switch named in its own spec. It triggers weekly, opens PRs and
> never merges, exactly as specified. Its required guardrail, a *capped number of PRs per run*, was
> missing from one ecosystem: it opened **37 PRs within minutes, 31 of which would each have broken
> the build**, before caps and major-version ignores were added in #78. Nothing was merged and no
> model budget was spent (Dependabot is GitHub's service, not an LLM agent), but the gate's
> reasoning was demonstrated by the one agent that slipped past it. **This is a conflict between
> two documents, not only an oversight:** the DoD requires dependency scanning in Phase 1 while
> this section gates the dependency updater to Phase 2. The resolution: scanning that only reports
> is Phase 1; a process that autonomously opens PRs is this agent, and it is live under caps. The
> other four stay off.
>
> **Owner decision 2026-11-30: it stays running, as a deliberate and scoped exception to this
> gate.** Recorded so it is a decision rather than an accident nobody owned. The reasoning: it
> satisfies the Definition of Done's dependency-scan line, which is a Phase 1 requirement; it
> cannot merge, so its worst case is noise rather than a bad change; it spends no model budget, so
> precondition 2 does not bite; and its caps, major-version ignores and per-ecosystem grouping are
> in place after #78. Kill switch if that changes: delete `.github/dependabot.yml`, or disable
> Dependabot in Settings → Code security. **This exception covers this agent only** — it sets no
> precedent for the other four, which stay behind both preconditions.

- [ ] **Scoped tokens + cost caps per autonomous agent**, then enable them one at a time (triage →
      dependency updater → release → incident → stale cleanup). *Done:* each runs within its scope
      and cap.
- [ ] **Agent trace storage** that is searchable (`dashboard.md`, `orchestrator.md`). *Done:* you can
      replay what an agent did.

---

## What is already done (no owner action needed)

- Department plugin (planner / builder / gatekeeper / ops), skills, commands, safety hooks.
- CI on every PR (build, test, lint, gitleaks, markdownlint, link check) + a `.NET` job testing
  every product.
- A **live eval gate** (`evals/run.sh`, `evals.yml`) that blocks regressions in the safety hooks and
  product invariants — see `EVALS.md`.
- Product template, hardened through two real onboardings (`example-app`, `shortener`).
- All governance docs, ADRs, runbooks, and specs under `docs/`.

## The first real loop, once section 1 is answered

1. Write the first product's spec in `docs/specs/`; approve it (**GATE**).
2. `/department:intake` → `/spec` → `/build` → `/verify` → `/ship` to **staging**.
3. You approve the **production** gate.
4. Measure cost per feature and CI pass rate; feed Phase 2.
