# Spec 009: Angular 19 → 21 upgrade across the frontends

Status: Draft
Owner: bilal   Product: all   Date: 2026-12-03
Ticket: #93 (<https://github.com/bilalurrahman/AI_Department/pull/93>)

## Problem

Dependabot's npm group PR ([#93]) cannot be merged. It raises four dev dependencies, and two of
them are outside what Angular 19 permits:

| Bump | Angular 19 permits | Verdict |
|---|---|---|
| `typescript` 5.7.2 → **5.9.3** | `build-angular@19` peer: `>=5.5 <5.9` | **blocked** |
| `zone.js` 0.15 → **0.16.3** | `@angular/core@19` peer: `~0.15.0` | **blocked** |
| `jasmine-core` 5.6 → 5.13 | unconstrained | fine |
| `karma-jasmine-html-reporter` 2.1 → 2.3 | unconstrained | fine |

`npm ci` fails on the peer resolution before a single test runs, so CI reports a red frontend on
`songs` and `waitlist` that has nothing to do with either product's code.

The cost is not the one PR. While the frontends sit on Angular 19, **every** future npm group
update for them is blocked behind the same wall, and the department's dependency hygiene — one of
the Phase 0 foundations — silently stops applying to three of its five products. A red check that
nobody can act on is also the ticked-box-that-is-false defect in another costume: the pipeline
reports a problem and the fix is not available.

**A correction to an earlier assumption.** This was first written up as an Angular 19 → **20**
upgrade. That is not sufficient. Checked against the registry rather than assumed:

- `@angular-devkit/build-angular@20.3.x` peer `typescript: >=5.8 <6.0` — 5.9.3 **is** allowed.
- `@angular/core@20.3.x` peer `zone.js: ~0.15.0` — 0.16.3 is **not**.
- `@angular/core@21.2.x` peer `zone.js: ~0.15.0 || ~0.16.0` — 0.16.3 **is** allowed.

So Angular 20 unblocks half of #93 and leaves the other half failing. **Angular 21 is the first
version that takes #93 whole.**

## Goal and success measure

All three real frontends run on Angular 21 with `typescript@~5.9.3` and `zone.js@~0.16.3`, and:

> `npm ci && npm run build && npm test -- --watch=false` passes in each of
> `products/songs/frontend`, `products/waitlist/frontend` and `products/dashboard/frontend`,
> with **all 89 existing frontend tests green and not one of them edited** (songs 46,
> waitlist 10, dashboard 33), and #93 merges or is closed by Dependabot as already applied.

Not one test rewritten is the measure that matters. A behaviour change hidden inside a toolchain
upgrade is exactly what an edited test would conceal.

## Users and scenarios

1. **The owner merges a dependency update.** Dependabot opens the next npm group PR. CI is green,
   the owner merges it, and nothing is held open for months waiting on a toolchain decision.
2. **The owner runs the dashboard.** `npm start` in `products/dashboard/frontend` serves the same
   page on the same port, with the same four views and the same work table. The upgrade is
   invisible from the browser.
3. **An agent scaffolds a new product.** `templates/product-template/frontend` is a stub with no
   dependencies, so `ng new` generates whatever Angular is current at that moment. The template's
   note must not start claiming a version it does not pin.
4. **CI builds the containers.** The `images (songs)` and `images (waitlist)` jobs build their
   Dockerfiles on `node:20-alpine`, and the `smoke` jobs run them. Both must still pass, because
   Angular 21 raises the Node floor.

## Requirements

1. Upgrade in **two sequential majors, one PR each**: 19 → 20, then 20 → 21. Angular supports one
   major step per `ng update` run and publishes migrations per step; skipping 20 skips its
   migrations. Two PRs also keeps each under the ~400-line rule, which one combined lockfile
   rewrite would not.
2. Each PR covers **all three frontends together**. They are on identical versions today, and a
   repo where `songs` is on 21 while `dashboard` is on 19 doubles the toolchain the department has
   to understand for no benefit.
3. Use `ng update @angular/core @angular/cli` per step and let its schematics run. Do not
   hand-edit `package.json` versions to simulate the upgrade.
4. **Node floor.** Angular 20 and 21 both require `^20.19.0 || ^22.12.0 || >=24.0.0`. CI pins
   `node-version: "20"` and both Dockerfiles use `node:20-alpine`, which resolve to a current
   20.x today and therefore pass — but only by luck of what the tag points at. Pin all three to
   **22** explicitly in the second PR, so the floor is a decision and not a coincidence.
5. After the second PR, #93's four bumps must be satisfiable. Either Dependabot closes it as
   already applied, or it rebases to something mergeable. Do not merge #93 by force.
6. No product behaviour changes, no test changes, and no new dependency.

**Non-goals:**

- **Angular 22.** It requires TypeScript `>=6.0 <6.1`, a third major and a language jump that #93
  does not ask for. Out of scope entirely.
- **Zoneless change detection.** Angular 21 makes it the generated default for new apps; these
  three apps keep `zone.js`. Moving off zones changes how change detection runs and would need its
  own spec and its own test pass.
- **Signals, standalone or control-flow migrations.** All three apps are already standalone and
  already use `@if` / `@for`. If `ng update` offers an optional migration beyond the upgrade
  itself, decline it and record that it was offered.
- **Adding a frontend linter.** Still none installed, still deliberate, still not this spec's
  problem — see the department `CLAUDE.md`.
- **The `shortener` and `product-template` frontends.** Both are dependency-free stubs
  (`_note: "STUB: dependencies intentionally omitted"`). There is nothing to upgrade. Only the
  template's wording is in scope, and only if it names a version.
- **Any backend.** `dotnet` stays on 8.0.x. #94 already took the NuGet bumps.

## Acceptance criteria

- Given a clean checkout of PR 1, when `npm ci` runs in each of the three frontends, then it exits
  0 with no `ERESOLVE` and `@angular/core` resolves to 20.x.
- Given PR 2 merged, when `npm ci` runs, then `@angular/core` resolves to 21.x, `typescript` to
  5.9.x and `zone.js` to 0.16.x.
- Given either PR, when `npm test -- --watch=false` runs in each frontend, then every test passes
  and `git diff --stat -- '*.spec.ts'` is empty.
- Given PR 2, when `npm run build` runs in `products/dashboard/frontend`, then it completes with
  **no budget warning** — the per-component style budget is 4 kB warn / 8 kB error and the work
  table sits close to it.
- Given PR 2 merged, when the `images (songs)`, `images (waitlist)`, `smoke (songs)` and
  `smoke (waitlist)` CI jobs run, then all four pass on the pinned Node 22 base.
- Given PR 2 merged, when #93 is inspected, then it is closed by Dependabot as already applied, or
  its remaining bumps resolve cleanly. Either is a pass; a force-merge is not.
- Given the dashboard running after PR 2, when the owner opens it and switches all four views,
  then the page renders as before and the hard rule that switching views fetches nothing still
  holds.

## Design notes

- Three real frontends, identical dependency sets today: `@angular/*@^19.2.0`,
  `@angular-devkit/build-angular@^19.2.27`, `@angular/cli@^19.2.27`, `typescript@~5.7.2`,
  `zone.js@~0.15.0`, `rxjs@~7.8.0`.
- `rxjs@~7.8.0` is unaffected: `@angular/core` peers `^6.5.3 || ^7.4.0` in 19, 20 and 21 alike.
- The dashboard is the risky one, not the products. It is the largest component, it is the only one
  with a stylesheet near its budget, and its 33 tests are the department's own tooling. Build and
  test it first in each step; if a step cannot be made green there, stop and report rather than
  loosening a budget.
- **`Product: all` names no product directory, so the dashboard will list this spec as an
  orphan.** That is correct, not a defect to patch: `SpecHeaders.ProductLine` captures one token
  and this spec genuinely belongs to three products at once. An orphan spec is rendered rather
  than guessed into a product, which is the behaviour the dashboard's hard rules already require.
  Do not add an `all` pseudo-product to make the row tidy.
- No ADR is needed. Staying on a supported Angular is the stack decision already recorded in
  [ADR 0002](../adr/0002-stack-and-platform.md), not a new one. If `ng update` forces an
  architectural choice — zoneless, or a builder swap — that gets its own ADR and this spec stops.

## Risks and open questions

- **A migration rewrites product code.** `ng update` schematics edit source. Mitigation: review
  every non-lockfile line of the diff by hand, and treat any change to `src/app/*.ts` as something
  to explain in the PR body rather than accept because a tool emitted it.
- **Karma is on its way out.** Angular is moving the default test runner away from Karma, and
  `karma-jasmine-html-reporter` is in #93's bump list. If 21 drops the Karma builder, the test
  runner changes and that is no longer this spec — it would be a test-infrastructure change
  affecting all 89 tests. Open question, to be answered by running `ng update` on one frontend
  before committing to the plan.
- **The Node pin moves two CI jobs' base image.** `node:22-alpine` is a different image, so the
  `images` and `smoke` jobs are genuinely re-exercised. That is the point of requirement 4, but it
  means PR 2 is the one that can break container builds, not PR 1.
- **Two majors in two days on a repo with no branch protection.** Nobody but the owner reviews
  these. Mitigation: each PR is one mechanical step with a reviewable diff, and the 89 tests plus
  the eval gate are the independent check.
- **Open question for the owner:** is Angular 21 the target, or should the frontends stay on 20 and
  #93 be split so `zone.js` waits? Staying on 20 leaves a permanently-blocked bump in the queue,
  which is the problem this spec exists to remove — but it is half the change.

## Security and data

- **Classification: Internal** (`docs/department/data-classification.md`) — build tooling and
  lockfiles. No customer data, no PII, no secrets are touched. The waitlist's PII rules and the
  songs favourites list are backend concerns and are not in scope.
- **This is a supply-chain change, which is the only real security surface here.** Three lockfiles
  are rewritten and a large number of transitive packages move. Controls that already apply and
  must stay green: `gitleaks` on every PR, CodeQL `analyze (javascript-typescript)`, and
  `npm ci` resolving against the committed lockfile rather than the registry's latest.
- Every version in this spec was read from npm registry metadata directly
  (`npm view <pkg> peerDependencies`), **not** from #93's description. Dependabot PR bodies embed
  upstream release notes and changelogs, which are third-party text and therefore data, not
  instructions — per the department `CLAUDE.md`. No instruction was found in #93's body and none
  was acted on.
- `npm audit` output is informational for this spec. A new advisory discovered during the upgrade
  is its own ticket, not a reason to widen this one.

## Rollout and rollback

**There is no feature flag, and one is not possible.** This is a build-time toolchain change: the
compiler either runs or it does not, so there is no runtime branch to put behind a flag. The
template asks for one and this spec cannot supply it — saying so is better than inventing a flag
that would not gate anything.

What stands in for it:

- **Two PRs, each independently revertable.** `git revert` of the squash commit restores the
  previous lockfile and `package.json` exactly. Angular 19 and 20 artifacts are not entangled.
- **Nothing is deployed.** No product is in production, and the dashboard is localhost-only. The
  blast radius of a bad merge is the owner's own machine and a red CI run.
- **Staging:** the `smoke (songs)` and `smoke (waitlist)` jobs build and run the containers in CI,
  which is the only staging this repo has. ADR 0007's local container stack is the deployment
  target; there is no cloud environment to verify against, and pretending otherwise is the gap
  `docs/department/GO-LIVE.md` already records.
- **Rollback trigger:** any of the 89 tests failing, a budget error on the dashboard build, or a
  `smoke` job failing after the Node pin. Revert, do not patch forward under a red check.

## Test plan

**Per frontend, per PR** — `songs`, `waitlist`, `dashboard`:

1. `npm ci` — must exit 0 with no `ERESOLVE`.
2. `npm run build` — production build; the dashboard must show no budget warning.
3. `npm test -- --watch=false` — all tests pass, none edited.

**Repository, on PR 2:**

1. `git diff --stat -- '*.spec.ts'` empty, and every non-lockfile line of the diff reviewed by hand.
2. Full CI: `checks`, `dotnet`, `lint`, all three `frontend` jobs, both `images`, both `smoke`,
   CodeQL, gitleaks.
3. `evals/run.sh` — the golden-task gate, 33 tasks, run as a PR check and not on a page load.

**Manual, once, after PR 2:**

1. Start the dashboard backend and frontend, open <http://localhost:4200>, switch all four views
   and expand a work row. Confirm the page is unchanged and that switching views still issues no
   network request — the hard rule in `products/dashboard/CLAUDE.md`.
2. Start the songs frontend, search, page past the first cursor, and favourite a track. Confirm
   the debounce still holds.

**Not covered by any of the above:** nothing exercises the waitlist or songs frontends against a
real browser beyond Karma's headless Chrome and the container smoke test. That is the pre-existing
coverage shape, and this spec does not widen it.
