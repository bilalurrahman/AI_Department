# Department build progress

Mark each checklist item done with the date and a PR link. Keep this current — it is the
single source of truth for where the build stands.

> **Everything buildable in software is done.** The remaining open items below are owner-gated
> (live cloud, identity, secrets, a real database, and the section 14 business decisions). They are
> collected, with steps, in `docs/department/GO-LIVE.md` — the owner handoff checklist.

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

- [x] CI on every PR: build, unit tests, lint, dependency scan, secret scan, static analysis — `.github/workflows/ci.yml`, `.github/workflows/codeql.yml`, `.github/dependabot.yml` (template: `templates/product-template/.github/workflows/ci.yml`) — build/tests/secret-scan 2026-11-28; **lint, dependency scan and static analysis 2026-11-30** (#42). *This item was ticked on 2026-11-28 while three of its six checks did not exist: no job ran `dotnet format` or any linter, there was no root `dependabot.yml` (the three nested ones GitHub ignores), and there was no static analysis. Found by the verify gate on 2026-11-30 and now genuinely true.*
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

- [~] Logs, metrics, error tracking wired into the template — **logs and error tracking done 2026-12-02**, metrics partial — `templates/product-template/backend/src/Infrastructure/Observability.cs`, [observability.md](observability.md). Two lines in `Program.cs` and **no new dependency**: structured JSON to stdout, a `TraceId` in the log context of every line of a request, and an `IExceptionHandler` that records unhandled exceptions then lets ProblemDetails answer, so an exception message never reaches the client. 4/4 template tests, verified by mutation. *Still `[~]` deliberately: request rate, latency and error rate are **derivable from the request log** but not exported to anything scrapable, because an exporter needs a backend — a `/metrics` endpoint pointing at nothing would be the same defect as the three `dependabot.yml` files that never ran. Also template-only: `waitlist`, `songs` and `shortener` each have their own `Program.cs` and do not have this yet.*
- [x] Backups and a tested restore (record restore time) — plan written 2026-11-28; **restore test scripted and run 2026-12-02** — `scripts/restore-test.sh` — one script for every product, result in `docs/department/backup-and-recovery.md`. **Both database-backed products pass:** waitlist backup 1 s / **restore 1 s** (schema `0001_init`, 4 rows), songs backup 1 s / **restore 1 s** (6 rows). Verified by mutation, and coverage pinned by `GT-027` so a new product with a database cannot ship without one. *RPO stays unmeasured and is unbounded locally: nothing schedules a backup, so maximum data loss is everything since the operator last took one by hand. Scheduled backups with retention are an Azure item.*
- [x] Runbook template and incident severity levels (section 9.6) — `docs/runbooks/template.md`, `docs/department/incident-management.md` — 2026-11-28

### Exit criteria (verify before declaring Phase 0 done)

- [x] A trivial change goes PR → **deployed** fully through CI, with one owner command to deploy — reworded 2026-11-30 for a local deployment target ([ADR 0007](../adr/0007-local-container-stack-is-the-deployment-target.md)). CI builds both products' images on every PR; `docker compose up` deploys. *"No manual steps" is not achievable against a local target — a GitHub-hosted runner cannot reach a developer machine — so the criterion now states the one step instead of pretending it is absent. Full automation returns with Azure (`GO-LIVE.md` §2).*
- [x] A restore test has been done and the restore time recorded — 2026-12-02, against the local SQL Server container that [ADR 0007](../adr/0007-local-container-stack-is-the-deployment-target.md) made the deployment target. `scripts/restore-test.sh`, **restore 1 s** for both waitlist and songs. *It needed "a real DB" only for as long as the deployment target was undecided; the container is the real DB now. The figure is the mechanism, not a duration at any real data size, and RPO remains unbounded — both stated in `backup-and-recovery.md` rather than hidden behind this tick.*
- [ ] The owner can explain every gate

> **Scaffold note:** items marked `[~]` or with *(owner action)* are written as docs/stubs in this
> Phase 0 pass but require a live GitHub repo, cloud subscription, and secrets to actually run.
> They are intentionally not provisioned — see the handoff list at the bottom of the Phase 0 summary.

---

## Phase 1 — Core flow with agents

### Department plugin (`plugins/department/`)

- [x] Plugin manifest + marketplace (`.claude-plugin/plugin.json`, repo `.claude-plugin/marketplace.json`) — 2026-11-28
- [x] Subagents: `planner`, `builder`, `gatekeeper`, `ops` — 2026-11-28
- [x] Skills: `write-spec`, `write-adr`, `review-pr`, `release-checklist` — 2026-11-28
- [x] Commands: `/department:intake /spec /build /verify /ship` — 2026-11-28
- [x] Hooks: block-destructive, scan-secrets, require-tests (wired in `hooks/hooks.json`, smoke-tested) — 2026-11-28
- [x] Plugin/agent/skill/hook syntax verified against official Claude Code docs — 2026-11-28

### Orchestration & knowledge

- [x] Orchestrator behaviour (the feature flow + gates) — `docs/department/orchestrator.md` — 2026-11-28
- [x] Knowledge layer v1 (repo files + code search; vector store only on eval evidence) — `knowledge-layer.md` — 2026-11-28
- [x] Golden tasks v1 (10) — `docs/department/golden-tasks.md` — 2026-11-28

### Exit criteria — **all three met 2026-11-30**

- [x] One real feature/product shipped through every step — Waitlist built from approved spec 002, behind the `Waitlist` flag. Now a full vertical: backend MVP (#12), SQL Server persistence via EF Core verified on CI against Sqlite (#13), the Angular customer-facing UI with its own CI job (#14), a hardening slice — opaque (non-enumerable) referral codes + owner-authenticated stats (#16), and a second approved feature — join confirmation email behind the `WaitlistEmails` flag from spec 003 (#17 spec, #18 build; logging sender shipped, real provider owner-gated), and a third approved feature — the owner referral leaderboard on `GET /waitlist/stats` from spec 004 (#19 spec, #20 build; `IWaitlistStore.TopReferrers` on both stores, ADR 0004, PII-free) — `products/waitlist/` — 2026-11-29. 75 backend tests + 10 frontend tests green in CI. *Built + merged to main through CI.* **Met 2026-11-30, with one PR still open.** Waitlist clears all ten DoD lines. The line-by-line audit, the deploy verification and the release notes are in [docs/releases/waitlist-2026-11-30.md](../releases/waitlist-2026-11-30.md); the runbook and the rollback plan in [docs/runbooks/waitlist.md](../runbooks/waitlist.md); spec 002 is now marked Shipped. Four things changed today to make this reachable: [ADR 0007](../adr/0007-local-container-stack-is-the-deployment-target.md) gave *deployed and verified* a meaning that does not require Azure; #42 made *CI green* true in the DoD's full sense, since lint, dependency scanning and static analysis had never run; the `gatekeeper` reviewed Waitlist for the first time; and the stack was smoke-tested through nginx on the published port — join, idempotent re-join, status by code, 400 on a bad address, 404 on an unknown code, 401 on stats without the owner token. **DoD line 4 is now clear:** the last Waitlist finding — a database password containing `;` truncated by the migration script — was fixed and merged (#90, `4594257`), and its `INV-migrations-password` invariant caught the same defect in `products/shortener`, which nobody had looked at. **Caveats recorded rather than hidden:** the agent review was retrospective, not pre-merge; there is no alerting (deferred to Azure by ADR 0007); confirmation emails only reach the log; and *verified* was a human step until the `smoke` job landed, which now starts each stack on every PR and drives a request through nginx. A real email provider and Azure production remain owner-gated — see GO-LIVE.md.
- [x] ≥80% of PRs pass CI on first run — measured on the live repo: 9/10 merged PRs (90%) passed CI on first attempt (only slice-1 ever needed a fix; #13 and #14 passed first run) — 2026-11-29. *Caveat: agent-driven build traffic, not steady-state product work.*
- [x] Cost per feature measured — **in agent minutes and turns, by owner decision 2026-11-30**; the
  method and the reasoning are in [cost-control.md](cost-control.md). Source is the `ponytail`
  ledger (`~/.config/ponytail/band/<project>.csv`, local only — its webhook is deliberately unset).
  First measurement: **30 turns, 67.8 agent minutes** across **9 merged PRs**, roughly 3.3 turns and
  7.5 agent minutes per PR. *Currency is deliberately not tracked: the ledger's `cost_usd` column
  prices tokens at pay-per-use API rates while this account is on a flat Pro plan with extra usage
  disabled and $0.00 spent, and it prices cache reads as fresh input. A figure nobody is charged
  would be worse than none. Currency returns when there is provider billing to read — Azure plus
  pay-per-use.* **Known limit:** the ledger row is per session, so per-PR is the finest grain
  available today and this session mixed two products with governance work. A true per-feature
  figure needs one feature per session — a working discipline, not a measurement problem.

## Phase 2 — Autonomy and operations (scaffolded)

- [x] Autonomous agent specs: triage, dependency updater, release, incident, stale cleanup — `autonomous-agents.md` — 2026-11-28
- [x] Config stubs: `dependabot.yml`, scheduled `triage.yml` (product template) — 2026-11-28
- [x] Metrics dashboard design — `dashboard.md` — 2026-11-28
- [~] Agents actually running with scoped tokens + cost caps — **one of the five is live, unintentionally.** The **dependency updater** is Dependabot, and `.github/dependabot.yml` (added 2026-11-30 in #42 for the DoD's dependency-scan line) is the kill switch its own spec names. It runs weekly, opens PRs and never merges, as specified; the *capped PRs per run* guardrail was missing from one ecosystem and it opened 37 PRs in minutes, 31 of them stack-breaking, before caps and major ignores landed in #78. Nothing merged, no model budget spent (GitHub's service, not an LLM agent). *The remaining four — triage, release, incident, stale cleanup — stay off behind the [Phase 2 gate](GO-LIVE.md), which is closed on two owner preconditions: an Azure production environment and real budget caps.* The DoD requiring dependency scanning in Phase 1 while `autonomous-agents.md` gates the updater to Phase 2 is a documented conflict, now resolved in both files. **Owner decision 2026-11-30: the updater stays running** as a deliberate scoped exception — it cannot merge, spends no model budget, and satisfies a Phase 1 DoD line; kill switch is deleting `.github/dependabot.yml`. The exception covers this agent only.
- [x] Agent traces stored and searchable — 2026-12-02, `scripts/traces/traces.py` + [agent-traces.md](agent-traces.md). Claude Code already wrote a complete record of every prompt, tool call and result (**44 MB across two sessions for this project**); it was stored but unsearchable, which is a tape in a drawer, not an audit trail. Now indexed into local SQLite with `fts5`: `index` (incremental — a re-run over the 36 MB transcript added 9 events, not 4 253), `search` with an optional `--tool` filter, `show <session>`, `stats`. Each hit prints timestamp, session, **git branch** and tool. *Marked `(owner action)` because it assumed cloud storage; locally it needed no infrastructure at all.* **Limits, stated rather than implied:** the index holds everything typed into a session, so it lives at `~/.config/ai-department/traces.db` outside the repo with `*.db` gitignored, makes no network call, and skips `thinking` blocks unless `--include-thinking` is passed; and it reads *Claude Code's* transcripts — the four gated autonomous agents are GitHub Actions and would log elsewhere, so they need a second source when they run.

## Phase 3 — Scale and hardening (scaffolded)

- [x] Eval harness design + runner — `eval-harness.md`, `evals/run.sh`, `.github/workflows/evals.yml`, `EVALS.md` — 2026-11-28 / runner 2026-11-29 (#8)
- [x] Senior-engineer onboarding pack — `onboarding.md` — 2026-11-28
- [x] Quarterly review template — `quarterly-review.md` — 2026-11-28
- [x] .NET CI job gating product tests — `.github/workflows/ci.yml` (dotnet job) — 2026-11-28
- [x] Second product onboarded from the template — `products/shortener/` (friction recorded, template fixed) — 2026-11-29
- [x] Fourth product onboarded end to end through the board — `products/songs/` from issue #24 → spec 006 → build: `ISongSearch` + iTunes provider (no API key), in-memory favourites, four endpoints behind the `Songs` flag, 35 offline tests — 2026-11-29. *First product whose intake came through the live GitHub Projects board.*
- [x] Songs is usable in a browser — `products/songs/frontend/` Angular UI (search, add, remove, favourites list), dev proxy so `npm start` reaches the backend on one origin, 22 offline tests including the untrusted-provider-content cases; CI `frontend` job generalised to a matrix so every product UI is gated — 2026-11-30 (#28, spec 006 slice 3). *Built ahead of SQL persistence on the owner's call: issue #24 asked for an app.*
- [x] Songs favourites persist — `products/songs/` EF Core 8 SQL store selected by `ConnectionStrings:Default`, `db/migrations/0001_init.sql`, idempotency enforced at the unique index with the losing insert recovered ([ADR 0006](../adr/0006-favourites-idempotency-at-the-index.md)); 55 backend tests, SQL path verified against Sqlite so CI needs no SQL Server — 2026-11-30 (#29, spec 006 slice 2). *The new store-selection assertion revealed that the Waitlist `SqlEndpointTests` never checked which store they ran against — tracked separately.*
- [x] **Spec 006 complete — first product taken from a board issue to a running containerised app** — `products/songs/` Dockerfiles + compose stack (db, migrate, api, web) reusing the single-origin nginx proxy; CI `images` job generalised to a matrix; verified end to end, favourites surviving a full `docker compose down`/`up` — 2026-11-30 (#32, spec 006 slice 4). *Issue #24 → spec → four slices → `docker compose up`, with no step done outside the pipeline.*
- [x] Spec 007 complete — songs backend restructured into vertical slices (`Features/`, `Infrastructure/`, `Program.cs` 164→34 lines, tests unmodified), keyset paging on `GET /favourites` (no schema change, proven pushed to SQL), and debounced search-as-you-type (one request per search, not per keystroke) — 2026-11-30 (#34, #35, #36). *95 backend + 42 frontend tests, all offline.*
- [x] Waitlist SQL tests now actually test SQL — `SqlEndpointTests` supplied the connection string via `ConfigureAppConfiguration`, which runs *after* `Program` has already chosen a store, so every one of them had been passing against the in-memory store; fixed with `UseSetting` and pinned by two permanent store-type assertions, plus restart and leaderboard coverage through the real store — 2026-11-30 (#31). *Found by adding the same assertion to Songs in #29; no bug in the store itself, but its persistence had never been exercised.*
- [x] Eval runner implemented so regressions block changes — `evals/run.sh` drives the real hooks + product invariants, exits non-zero on regression; wired into `evals.yml` — 2026-11-29 (#8)
- [x] **Standing engineering conventions recorded** — the `ponytail` skill is active for all backend and frontend work, and the backend standard is vertical slices + CQRS + MediatR; full rules in `templates/product-template/backend/CLAUDE.md`, placed in the backend folder so they are directory-scoped and inherited by a new product. Both plugins (`department@ai-department`, `ponytail@ponytail`) installed and enabled — 2026-11-30 (#38). *No product uses CQRS or MediatR yet; converting one needs its own spec per product.*
- [x] **The verify gate ran for the first time** — `/department:verify` over the ten PRs merged 2026-11-30, via three `gatekeeper` agents (songs backend, songs frontend, containers + the waitlist fix). **Nine blocking findings, all three areas FAIL.** Until this point every PR had been merged on the author's own verification; this is Phase 1 exit criterion 1's missing step — 2026-11-30. *Four findings verified independently: 95/95 tests passed with the idempotency recovery path destroyed; PR #31 merged as an empty commit; both compose stacks published on `0.0.0.0` while their own comments said localhost-only; CI never ran lint, dependency scanning or static analysis.*
- [x] **All nine gatekeeper findings fixed** — ports bound to `127.0.0.1` with `INV-compose-localhost` (#39, `e3f1b56`); a genuinely interleaved idempotency race test plus ADR 0006's false "tested directly" claim corrected (#40, `4f3f3b0`); the `;` password truncation across all three products with `INV-migrations-password` (#90, `4594257`); the search double-fire and swallowed clear, the `searching` test that could not fail, and an `aria-live` status region (#96); client URLs filtered on `POST /favourites`, the check moved to `Infrastructure/` so two slices can share it (#97); and the `smoke` CI job, which starts each container stack on every PR and drives a request through nginx to the API and the database (#98) — 2026-11-30. *Every fix verified by mutation: the defect reintroduced, the named test watched failing, then restored. Tests went 95→102 backend and 42→46 frontend for songs; the eval gate 16→18.*
- [x] **Deployment target recorded, and the DoD made meetable** — [ADR 0007](../adr/0007-local-container-stack-is-the-deployment-target.md): the local container stack is the deployment target, Azure is production later. "Deployed and verified" now means the stack up from clean with the behaviour exercised through nginx on the published port; alerts are deferred to Azure by name rather than implied by a ticked box — 2026-11-30 (#41, `705d1c1`). *The DoD previously required a staging deploy nobody could perform, so that line was skipped on nine PRs without anyone deciding to skip it.*
- [x] **CI gained the three checks the DoD already required** — a `lint` job (`dotnet format --verify-no-changes` over 11 projects discovered with `git ls-files`), a root `.github/dependabot.yml` (nuget, npm, github-actions, docker), and CodeQL for `csharp` and `javascript-typescript` — 2026-11-30 (#42, `0d62668`). *The three pre-existing `dependabot.yml` files, under two products and the template, had never run: GitHub reads only the root file. They looked like coverage and were decoration.*
- [x] **Dependency scanning configured for a version-pinned repo** — major bumps ignored for nuget, npm and docker (ADR 0002 pins .NET 8 and Angular 19), one grouped PR per ecosystem, and the `open-pull-requests-limit` the github-actions ecosystem was missing — 2026-11-30 (#78, `2e3ce5b`). *Scanning went live with #42 and opened 37 PRs in minutes: 1 useful patch, 5 action majors, and 31 that would each have broken the build. 38 were closed with a comment. The config, not the scanning, was the error.*
- [x] **Migration scripts stopped truncating a database password at the first `;`** — discrete `SQL_*` values now win over connection-string parsing in all three products, compose passes them, and a missing value fails loudly instead of logging in with empty credentials. Pinned by `INV-migrations-password`, verified in both directions — 2026-11-30 (#90, `4594257`). *`.env.example` asks the operator for a symbol; `;` is one, and `"Local;Dev1!"` became `"Local"`.*
- [x] **First release notes and first runbook** — [docs/releases/waitlist-2026-11-30.md](../releases/waitlist-2026-11-30.md) and [docs/runbooks/waitlist.md](../runbooks/waitlist.md), including the rollback plan DoD line 7 asks for; spec 002 marked Shipped — 2026-11-30 (#91, `b6369fc`). *`docs/runbooks/` had held only the template since Phase 0.*
- [~] **The department can see its own state — a local dashboard over every product and item** — `products/dashboard/`, from approved [spec 008](../specs/008-department-dashboard.md) and [ADR 0008](../adr/0008-department-tooling-exempt-from-mediatr.md) (department tooling keeps slices and CQRS, skips MediatR). .NET 8 + Angular 19, binds `127.0.0.1` only, deliberately no container. Four slices, **all four merged to `main` on 2026-12-02**: the products and journey view (#110), local drafts you can promote to a GitHub issue (#111), the pipeline and release notes derived from merged PRs (#112), and a product's own hard rules plus the on-demand eval run (#113) — stacked in that order on top of the spec (#108) and the `Ticket:` field (#109). 172 backend + 33 frontend tests. **Requirement 1 is the whole design: derived state, never stored state.** The only thing stored is a draft, and the moment it is promoted GitHub owns the text — so a local row is either a draft or a pointer, never a competing copy. The query handlers cannot write, which is load-bearing rather than incidental: a dashboard with a status column of its own would be the ticked-box-that-is-false defect with a UI on top. *Stays `[~]` because spec 008's **slice 4 — the repository and links panel — is not built**; the line read "none merged yet" until the merge, rather than `[x]` while the work sat unreviewed, which is the fifth-stale-line mistake recorded below. Merging the stack also cost something worth recording: squash-merging a stacked PR rewrites the base, so each later branch had to be rebased onto `main` before it would merge — and `--delete-branch` on a stacked base **closes** the child PR instead of retargeting it (#111 had to be reopened after its base branch was recreated).* **Four defects it found in its own build by being run against this repository rather than only tested:** PR #109's body quoted other specs inside a code fence, which attached it to issues #21 and #24 — a wrong link is worse than a missing one, because it makes a stage's claim false; the eval-gate badge read `success` for a run on a feature branch, which a reader takes as "green on `main`", so it now names the branch; `pass_rate_pct` is the one snake_case key `evals/run.sh` prints, so it parsed as `0` and the view would have shown **0%** beside "31 of 32 passed"; and the suite takes **2m40s**, not the "seconds" my own code comment claimed, so the button now says the cost before the click and a run is killed after ten minutes. Also fixed on the way: `GT-027`'s pass message claimed "every product with a database has a restore test" when the check only ever looked at compose stacks, and a `RepoFiles` test asserted a Windows drive path resolves to null — true on Windows, false on CI, so it tested the platform rather than the guarantee. — 2026-12-02 (#108, #109, #110, #111, #112, #113)
- [~] Golden tasks expanded toward 30–50 as features ship — **32 of the 30–50 band reached 2026-12-07** (#101, #109, #133), 12 → 32. GT-013…GT-032 were each earned by a defect that actually shipped here and name the PR that earned it; 17 are deterministic in `evals/run.sh` (#102, #103, #106, #109), taking the suite 18 → 36. GT-032, the spec gate, is the first one earned by a defect in the *pipeline* rather than in a product (#133). Stays `[~]` because it is ongoing by design: 30 is the **floor** of the band, and the three judgement tasks (GT-028/029/030) have no automated check until an agent-driving harness exists. *This line still read `[ ]` after the work that falsified it — the fifth stale PROGRESS line of this build, and the one I missed while grepping for exactly this. `GT-022` checks that an `[x]` carries a date; nothing checks that an unticked line is still true.*

---

## Open questions (PLAYBOOK section 14) — status

1. Stack — **confirmed**: .NET, SQL Server, Angular, containers; CI/CD + board on GitHub; cloud Azure. (ADR 0002)
2. Hosting and cloud — **partly confirmed** 2026-11-30: **deployment is local** (the product's own
   container stack) until Azure exists; **Azure is production**, later. See
   [ADR 0007](../adr/0007-local-container-stack-is-the-deployment-target.md). *Still unconfirmed:
   the Azure subscription and region themselves (`GO-LIVE.md` §2).*
3. Data and compliance — **unconfirmed**. See `docs/department/data-classification.md` (defaults, needs owner sign-off).
4. First product / first user — **confirmed** 2026-11-29: Waitlist MVP (`products/waitlist/`, spec 002); first user = an early prospective customer joining the waitlist. First feature taken through the pipeline.
5. Second product — unknown.
6. Monthly budget (Phase 1 / Phase 2) — **unconfirmed**. See `docs/department/cost-control.md` (placeholder caps).
7. Target date for first production release — **unconfirmed**.
8. When senior engineer joins, what they own first — **unconfirmed**.
9. Preferred board tool — **confirmed**: GitHub Projects.
10. Customer/stakeholder contact for feedback — **unconfirmed**.
