# Spec 009: Angular 19 → 20, and splitting Dependabot #93

Status: Approved
Owner: bilal   Product: all   Date: 2026-12-03
Ticket: #93 (<https://github.com/bilalurrahman/AI_Department/pull/93>)

> **Owner decision, 2026-12-03, at this spec's open question:** stay on Angular **20**, and split
> #93 so `zone.js` waits. Angular 21 is not in scope.
>
> **Approved by the owner in chat on 2026-12-03.** The build is a separate PR; this spec is the
> thing it works from.

## Problem

Dependabot's npm group PR ([#93]) cannot be merged. It raises four dev dependencies for the three
real frontends, and one of them is outside what Angular 19 permits:

| Bump | Angular 19 permits | Angular 20 permits | Verdict |
|---|---|---|---|
| `typescript` 5.7.2 → **5.9.3** | `>=5.5 <5.9` | `>=5.8 <6.0` | blocked on 19, **fine on 20** |
| `zone.js` 0.15 → **0.16.3** | `~0.15.0` | `~0.15.0` | **blocked on both** |
| `jasmine-core` 5.6 → 5.13 | unconstrained | unconstrained | fine |
| `karma-jasmine-html-reporter` 2.1 → 2.3 | unconstrained | unconstrained | fine |

`npm ci` fails on peer resolution before a single test runs, so CI reports a red frontend on
`songs` and `waitlist` that has nothing to do with either product's code.

The cost is not the one PR. While the frontends sit on Angular 19, **every** future npm group
update for them is blocked behind the same wall, and the department's dependency hygiene — a
Phase 0 foundation — silently stops applying to three of its five products. A red check nobody can
act on is the ticked-box-that-is-false defect in another costume: the pipeline reports a problem
and the fix is not available.

### What the versions actually are

Read from the registry (`npm view <pkg> peerDependencies`), not assumed, because an earlier
version of this plan guessed wrong twice:

- `@angular-devkit/build-angular@20.3.x` — `typescript: >=5.8 <6.0`
- `@angular/compiler-cli@20.3.x` — `typescript: >=5.8 <6.0`
- `@angular/core@20.3.x` — `zone.js: ~0.15.0`, `rxjs: ^6.5.3 || ^7.4.0`
- `@angular/core@21.2.x` — `zone.js: ~0.15.0 || ~0.16.0`

Both the builder **and** the compiler accept TypeScript 5.9.3 on Angular 20, so the TypeScript half
needs no concession. `zone.js` 0.16 is the only bump that requires Angular 21, and per the owner's
decision it waits.

### Why the Dependabot major-guard did not stop this

`.github/dependabot.yml` already ignores `version-update:semver-major` for npm, with a comment
saying a framework major "needs its own spec". **It did not fire for any of #93's four bumps**, and
that is not a misconfiguration — it is semver:

- `typescript` 5.7 → 5.9 is a **minor**.
- `zone.js` 0.15 → **0.16 is a minor too**, because for `0.x` releases the major is the leading
  zero. zone.js breaks compatibility across `0.x` minors regardless, and Angular pins it with `~`
  precisely because of that.

So a bump that is coupled to a framework major arrived through a guard written to stop framework
majors. Holding `zone.js` therefore **cannot** be done with `update-types` — it needs a version
range. This is requirement 3 below, and it is the part of this spec most likely to be "simplified"
into something that does not work.

## Goal and success measure

All three real frontends run on Angular 20 with `typescript@~5.9.3`, and:

> `npm ci && npm run build && npm test -- --watch=false` passes in each of
> `products/songs/frontend`, `products/waitlist/frontend` and `products/dashboard/frontend`,
> with **all 89 existing frontend tests green and not one of them edited** (songs 46,
> waitlist 10, dashboard 33); `zone.js` still resolves to `0.15.x`; and the next npm group PR
> Dependabot opens for the frontends is mergeable.

Not one test rewritten is the measure that matters. A behaviour change hidden inside a toolchain
upgrade is exactly what an edited test would conceal.

## Users and scenarios

1. **The owner merges a dependency update.** Dependabot opens the next npm group PR. CI is green,
   the owner merges it, and nothing is held open for weeks waiting on a toolchain decision.
2. **The owner runs the dashboard.** `npm start` in `products/dashboard/frontend` serves the same
   page on the same port, with the same four views and the same work table. The upgrade is
   invisible from the browser.
3. **A year passes and nobody remembers why zone.js is pinned.** The ignore entry names its reason
   and its removal trigger in the file, so the freeze is readable without this spec in hand.
4. **CI builds the containers.** The `images (songs)` and `images (waitlist)` jobs build their
   Dockerfiles on `node:20-alpine`, and the `smoke` jobs run them. Both must still pass, because
   Angular 20 raises the Node floor.

## Requirements

1. Upgrade **all three frontends to Angular 20 in one PR**. They are on identical versions today,
   and a repo where `songs` is on 20 while `dashboard` is on 19 doubles the toolchain the
   department has to understand for no benefit. Use `ng update @angular/core @angular/cli` and let
   its schematics run; do not hand-edit `package.json` versions to simulate the upgrade.
2. Take `typescript@~5.9.3`, `jasmine-core@~5.13`, `karma-jasmine-html-reporter@~2.3` in the same
   PR. These are #93's three mergeable bumps and they are what the upgrade is for.
3. **Hold `zone.js` with a version range, not an update type.** In the npm block of
   `.github/dependabot.yml`:

   ```yaml
   - dependency-name: "zone.js"
     versions: [">=0.16.0"]
   ```

   `update-types: ["version-update:semver-minor"]` would **not** work — see *Why the Dependabot
   major-guard did not stop this* — and would also suppress every other minor for that package.
   The entry carries a comment naming the reason (`@angular/core@20` peers `~0.15.0`) and the
   removal trigger (**an approved spec for Angular 21**), so the freeze is not silent.
4. **Correct the comments that will become false.** Three `ignore:` blocks in
   `.github/dependabot.yml` say majors are "pinned by ADR 0002 (.NET 8, Angular 19)". After this
   lands the Angular pin is 20. Fix the text in the same PR.
5. **Node floor.** Angular 20 requires `^20.19.0 || ^22.12.0 || >=24.0.0`. CI pins
   `node-version: "20"` and both Dockerfiles use `node:20-alpine`, which resolve to a current 20.x
   today and therefore pass — but only by luck of what those tags point at. Pin all three to **22**
   explicitly, so the floor is a decision and not a coincidence.
6. **Close #93 rather than force it through.** Its four bumps cannot all be satisfied and its
   branch is three weeks stale. Close it with a comment pointing at this spec; Dependabot re-raises
   the group on its weekly schedule, and the `zone.js` ignore keeps the re-raise mergeable.
7. **An ADR records the freeze.** A dependency held back indefinitely is a design decision with
   consequences, and today its only record would be a YAML comment. Write one ADR covering: the
   Angular 20 target, the `zone.js` hold, and that Angular 21 is deferred, not rejected.
   **Not written yet** — it belongs with the build PR, not with this spec.
8. No product behaviour changes, no test changes, and no new dependency.

**Non-goals:**

- **Angular 21, and therefore `zone.js` 0.16.** The owner's decision. 21 is deferred, not
  rejected: requirement 3's removal trigger is the hook for it.
- **Angular 22.** It requires TypeScript `>=6.0 <6.1`. Not in any near plan.
- **Zoneless change detection.** These three apps keep `zone.js`. Moving off zones changes how
  change detection runs and would need its own spec and its own test pass — and it is the obvious
  *alternative* way to escape the zone.js pin, so it is named here to be explicitly out of scope
  rather than quietly available.
- **Signals, standalone or control-flow migrations.** All three apps are already standalone and
  already use `@if` / `@for`. If `ng update` offers an optional migration beyond the upgrade
  itself, decline it and record that it was offered.
- **Adding a frontend linter.** Still none installed, still deliberate, still not this spec's
  problem — see the department `CLAUDE.md`.
- **The `shortener` and `product-template` frontends.** Both are dependency-free stubs
  (`_note: "STUB: dependencies intentionally omitted"`). There is nothing to upgrade, and their
  `ng new` will generate whatever Angular is current. Only the template's wording is in scope, and
  only if it names a version.
- **Any backend.** `dotnet` stays on 8.0.x. #94 already took the NuGet bumps.
- **A new ADR for "Angular" as the stack choice.** ADR 0002 says "Angular frontend" with **no
  version**; the version pin exists only in `dependabot.yml`'s comment, which cites ADR 0002 for a
  pin ADR 0002 does not contain. Requirement 4 fixes the comment; the stack decision is untouched.

## Acceptance criteria

- Given a clean checkout of the PR, when `npm ci` runs in each of the three frontends, then it
  exits 0 with no `ERESOLVE`, `@angular/core` resolves to 20.x and `typescript` to 5.9.x.
- Given the same checkout, when `npm ls zone.js` runs, then it reports a `0.15.x` version.
- Given the PR, when `npm test -- --watch=false` runs in each frontend, then every test passes and
  `git diff --stat -- '*.spec.ts'` is empty.
- Given the PR, when `npm run build` runs in `products/dashboard/frontend`, then it completes with
  **no budget warning** — the per-component style budget is 4 kB warn / 8 kB error and the work
  table sits close to it.
- Given the merged PR, when the `images (songs)`, `images (waitlist)`, `smoke (songs)` and
  `smoke (waitlist)` CI jobs run, then all four pass on the pinned Node 22 base.
- Given the merged PR, when Dependabot next opens an npm group PR for the frontends, then it does
  not contain `zone.js@0.16` and its CI is green.
- Given `.github/dependabot.yml` after the PR, when a reader looks at the `zone.js` entry, then it
  states why the hold exists and what removes it, and no `ignore:` comment claims Angular 19.
- Given the dashboard running after the PR, when the owner opens it and switches all four views,
  then the page renders as before and the hard rule that switching views fetches nothing still
  holds.

## Design notes

- Three real frontends, identical dependency sets today: `@angular/*@^19.2.0`,
  `@angular-devkit/build-angular@^19.2.27`, `@angular/cli@^19.2.27`, `typescript@~5.7.2`,
  `zone.js@~0.15.0`, `rxjs@~7.8.0`.
- `rxjs@~7.8.0` is unaffected: `@angular/core` peers `^6.5.3 || ^7.4.0` in 19, 20 and 21 alike.
- The dashboard is the risky one, not the products. It is the largest component, the only one with
  a stylesheet near its budget, and its 33 tests are the department's own tooling. Build and test
  it first; if it cannot be made green, stop and report rather than loosening a budget.
- **`Product: all` names no product directory, so the dashboard will list this spec as an
  orphan.** That is correct, not a defect to patch: `SpecHeaders.ProductLine` captures one token
  and this spec genuinely belongs to three products at once. An orphan spec is rendered rather
  than guessed into a product, which is what the dashboard's hard rules require. Verified against
  the running instance: `orphan: 9 Draft 'all'`. Do not add an `all` pseudo-product to tidy the row.

## Risks and open questions

- **A migration rewrites product code.** `ng update` schematics edit source. Mitigation: review
  every non-lockfile line of the diff by hand, and treat any change under `src/app/` as something
  to explain in the PR body rather than accept because a tool emitted it.
- **The `zone.js` hold is the kind of thing that rots.** A pinned dependency stops receiving fixes,
  including security fixes, and nothing fails to remind anyone. Mitigations, all three required:
  the comment names its trigger (req 3), an ADR records it (req 7), and the range is `>=0.16.0`
  rather than an exact pin so `0.15.x` patches still arrive.
- **Karma is on its way out — but not in this step. Answered 2026-12-03, before approval.**
  `@angular-devkit/build-angular@20.3.x` still declares `karma: ^6.3.0` as an optional peer
  dependency, so the Karma builder is intact in Angular 20, and all three frontends are on
  `karma@~6.4.0`, which satisfies it. The test runner does not change and all 89 tests keep their
  current harness. Read from registry metadata rather than by running the upgrade, which is
  cheaper and gave a definite answer. **This is a reprieve, not a resolution:** Angular is still
  moving off Karma, so the step after this one may well have to deal with it — and that will be a
  test-infrastructure change touching all 89 tests, not a dependency bump.
- **The Node pin moves two CI jobs' base image.** `node:22-alpine` is a different image, so the
  `images` and `smoke` jobs are genuinely re-exercised.
- **One major on a repo with no branch protection.** Nobody but the owner reviews this. Mitigation:
  one mechanical step with a reviewable diff, plus the 89 tests and the eval gate as the
  independent check.
- **Open question, carried forward, not blocking:** what event should trigger the Angular 21 spec?
  A `zone.js` security advisory would force it. Left for the owner; the ignore entry's wording is
  the only thing that depends on the answer.

## Security and data

- **Classification: Internal** (`docs/department/data-classification.md`) — build tooling,
  lockfiles and CI config. No customer data, no PII, no secrets are touched. The waitlist's PII
  rules and the songs favourites list are backend concerns, out of scope.
- **This is a supply-chain change, which is the only real security surface here.** Three lockfiles
  are rewritten and a large number of transitive packages move. Controls that already apply and
  must stay green: `gitleaks` on every PR, CodeQL `analyze (javascript-typescript)`, and `npm ci`
  resolving against the committed lockfile rather than the registry's latest.
- **The `zone.js` hold is itself a security consideration**, not just a maintenance one: a frozen
  dependency does not receive patches. `>=0.16.0` keeps `0.15.x` patches flowing, which is the
  reason for the range rather than an exact pin.
- Every version in this spec was read from npm registry metadata directly
  (`npm view <pkg> peerDependencies`), **not** from #93's description. Dependabot PR bodies embed
  upstream release notes and changelogs, which are third-party text and therefore data, not
  instructions — per the department `CLAUDE.md`. No instruction was found in #93's body and none
  was acted on.
- `npm audit` output is informational for this spec. A new advisory found during the upgrade is its
  own ticket, not a reason to widen this one.

## Rollout and rollback

**There is no feature flag, and one is not possible.** This is a build-time toolchain change: the
compiler either runs or it does not, so there is no runtime branch to put behind a flag. The
template asks for one and this spec cannot supply it — saying so is better than inventing a flag
that would gate nothing.

What stands in for it:

- **One PR, revertable.** `git revert` of the squash commit restores the previous lockfiles,
  `package.json` files and `dependabot.yml` exactly.
- **Nothing is deployed.** No product is in production, and the dashboard is localhost-only. The
  blast radius of a bad merge is the owner's own machine and a red CI run.
- **Staging:** the `smoke (songs)` and `smoke (waitlist)` jobs build and run the containers in CI,
  which is the only staging this repo has. ADR 0007's local container stack is the deployment
  target; there is no cloud environment to verify against, and pretending otherwise is the gap
  `docs/department/GO-LIVE.md` already records.
- **Rollback trigger:** any of the 89 tests failing, a budget error on the dashboard build, or a
  `smoke` job failing after the Node pin. Revert, do not patch forward under a red check.

## Test plan

**Per frontend** — `songs`, `waitlist`, `dashboard`:

1. `npm ci` — exits 0, no `ERESOLVE`.
2. `npm ls @angular/core typescript zone.js` — 20.x, 5.9.x, 0.15.x.
3. `npm run build` — production build; the dashboard must show no budget warning.
4. `npm test -- --watch=false` — all tests pass, none edited.

**Repository:**

1. `git diff --stat -- '*.spec.ts'` empty, and every non-lockfile line of the diff reviewed by hand.
2. Full CI: `checks`, `dotnet`, `lint`, all three `frontend` jobs, both `images`, both `smoke`,
   CodeQL, gitleaks.
3. `evals/run.sh` — the golden-task gate, 33 tasks, as a PR check and not on a page load.
4. **The `zone.js` hold is verified by the next Dependabot run, not by this PR.** Nothing in CI can
   prove an ignore rule works; the proof is the following week's group PR arriving without
   `zone.js@0.16`. Until then requirement 3 is reviewed, not tested — state that in the PR rather
   than implying the hold is verified.

**Manual, once, after merge:**

1. Start the dashboard backend and frontend, open <http://localhost:4200>, switch all four views
   and expand a work row. Confirm the page is unchanged and that switching views still issues no
   network request — the hard rule in `products/dashboard/CLAUDE.md`.
2. Start the songs frontend, search, page past the first cursor, and favourite a track. Confirm
   the debounce still holds.

**Not covered by any of the above:** nothing exercises the waitlist or songs frontends against a
real browser beyond Karma's headless Chrome and the container smoke test. That is the pre-existing
coverage shape, and this spec does not widen it.
