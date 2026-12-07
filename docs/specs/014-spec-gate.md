# Spec 014: A spec gate CI cannot be talked out of

Status: Draft
Owner: bilalurrahman   Product: department   Date: 2026-12-07
Ticket: none (direct owner request, 2026-12-07: "I want proper SDD approach to be implemented",
and "every new implementation goes through this cycle — products or the software factory / AI
department")

## Problem

The department has the artifacts of spec-driven development and none of the enforcement. Thirteen
specs carry a `Draft → Approved → Shipped` header, `/build` is instructed to stop unless the status
reads `Approved`, and the pull-request template has a **"Spec approved and linked"** checkbox. Every
one of those is a promise an agent makes about itself.

What it costs, from this week:

- **Spec 013 was approved carrying a claim about the code that was false.** It said
  `POST /favourites` persists `previewUrl`; the endpoint filters the URL and then drops it. Nothing
  in the pipeline could tell, because nothing in the pipeline reads a spec.
- **PR #125 ticked its own "spec approved and linked" box.** The agent that wrote the change also
  ticked the box asserting the change was allowed.
- **`main` has no branch protection**, so even a failing check does not stop a merge.

The failure mode is not an agent going rogue. It is an agent being confidently wrong and every
downstream step accepting its word, which is exactly what a gate is for.

**And the department has been exempting itself.** The pipeline, the workflows, the hooks, the
subagent prompts and the plugin were all built without a spec in `docs/specs` naming the change —
the two exceptions are the dashboard (spec 008) and this spec. That is the wrong way round: a
change to the factory affects every product built in it afterwards. The owner's instruction is that
one cycle covers both, so the gate's scope is **everything that is not documentation**, not just
product code.

## Goal and success measure

A pull request that changes code cannot be merged unless it names a spec whose status is `Approved`
or `Shipped` **on the base branch**, and that is decided by a CI job rather than by a person
reading a checkbox.

Measured on three pull requests: one that changes `products/**` and names no spec **fails**; one
that names a spec whose status on `main` is `Draft` **fails**; one that names a spec that is
`Approved` on `main` **passes**. A fourth, changing only documentation, passes with its reason
stated.

## Users and scenarios

1. **An agent builds from an unapproved spec.** It writes the code, opens the pull request, and
   the `spec-gate` job fails naming the spec and its actual status. No human had to notice.
2. **An agent approves its own spec.** The pull request flips `Status: Draft` to `Approved` in the
   same branch as the code. The gate reads the status from the base branch, so it still sees
   `Draft` and fails. Approval stays a separate, owner-merged change.
3. **A documentation-only change.** A pull request touching only `docs/` passes immediately, and
   the job output says why rather than being silently skipped.
4. **A change the owner decides needs no spec.** The owner applies the `spec-exempt` label. The job
   passes and prints that it was exempted by a label, so the exemption is visible in the run rather
   than invisible in a missing check.
5. **A change to the factory itself.** A pull request rewrites a subagent's prompt in
   `plugins/department/agents/`, or adds a CI job, or edits a safety hook in `scripts/hooks/`. It
   needs an approved spec exactly as a product change does — a change to how the department builds
   software outlives any one feature built with it.

## Requirements

1. A `spec-gate` job on every pull request, in `.github/workflows/ci.yml` beside the existing jobs.
2. **A spec is required for every pull request except a documentation-only one.** The rule is
   stated as an exemption, not as a list of covered paths, because a covered-paths list is a list
   somebody forgets to extend: a new top-level directory would be ungated by default, and the
   factory's own files — `.github/workflows/**`, `scripts/hooks/**`, `plugins/department/**`,
   `.claude-plugin/**` — are precisely the ones that were never gated. Exempt: a pull request whose
   every changed path is under `docs/` or is `README.md`. Everything else needs a spec, product code
   and factory alike. **Root `CLAUDE.md` is in scope**: it is the standing instruction set every
   agent loads, so a change to it is a governance change, and it is the first file an agent that
   wanted fewer rules would edit. Deciding by changed paths, not by title or label, is what makes
   this unavoidable.
3. **The spec reference has exactly one source: a `Spec: docs/specs/NNN-<slug>.md` line in the pull
   request body.** One source, so two cannot disagree. The pull-request template's
   "Spec approved and linked" checkbox is **removed** in the same change — a checkbox beside a real
   check is a second mechanism that will be ticked when the first one is missing.
4. **The path is extracted with a strict pattern and never trusted.** Only
   `docs/specs/[0-9]{3}-[a-z0-9-]+\.md` is accepted; anything else is "no spec named". A pull
   request body is untrusted text, so it is passed through the environment and matched with
   `grep -oE` — never interpolated into a `run:` line, which would be shell injection with the body
   as the payload.
5. **The status is read from the base branch**, by `git show "origin/$BASE:$PATH"`, never from the
   pull request's head. This is the one requirement the whole gate rests on: read from the head and
   any branch can approve its own spec, which is the current state of affairs with extra steps.
6. **`Approved` and `Shipped` pass. Everything else fails, and the failures are distinct:** a spec
   file that does not exist on the base branch, a spec whose header cannot be parsed, and a spec
   that parses as `Draft` are three different messages. An unstated status must never be reported
   as a stated one — the rule GT-024 already exists for.
7. **The only exemption is the `spec-exempt` label**, which the job reports in its output. There is
   no commit-message escape, no `[skip gate]`, and no actor-based exemption.
8. **The gate's own definition is pinned by a golden task**, and `.github/workflows/**` is added to
   the `paths:` filter in `evals.yml` — without that, a pull request that edits or deletes the gate
   runs no eval, which is the one change the gate cannot be allowed to miss.
9. **Making the job required is recorded as a HUMAN GATE** in `docs/department/GO-LIVE.md`: branch
   protection on `main` with `spec-gate` required is a GitHub settings change only the owner can
   make. Until it exists this job is advisory, and the spec says so rather than implying otherwise.

Non-goals: **checking that a spec is true of the code** — spec 013's defect was a false statement
about a data path, which no deterministic job can catch and which stays the gatekeeper's job;
approving specs automatically or by any agent; checking that the spec's `Product:` matches the
changed paths (the dashboard's `ResolveProduct` already shows that mapping is fuzzy, and a wrong
guess here would block correct work); requiring a `Ticket:`; blocking direct pushes to `main`
(branch protection, owner-only); a spec amendment or version trail (real, and its own spec — see
Risks); any check that calls a model.

## Acceptance criteria

- Given a pull request that changes a file under `products/`, when its body names no spec, then
  `spec-gate` fails and its output says no spec was named.
- Given a pull request that changes a file under `products/` and names a spec whose status on the
  base branch is `Draft`, when the job runs, then it fails naming that spec and the status it found.
- Given the same pull request with the spec flipped to `Approved` **in its own branch**, when the
  job runs, then it still fails, because the status is read from the base branch.
- Given a pull request naming a spec that is `Approved` on the base branch, when the job runs, then
  it passes and prints the spec path and status.
- Given a pull request whose every changed path is under `docs/` or is `README.md`, when the job
  runs, then it passes and prints that the change is documentation-only.
- Given a pull request that changes `.github/workflows/ci.yml`, `scripts/hooks/scan-secrets.sh`,
  `plugins/department/agents/builder.md` or root `CLAUDE.md` — alone or alongside documentation —
  when its body names no approved spec, then the job fails. The factory is not exempt from the
  cycle it enforces.
- Given a pull request body containing `Spec: ../../etc/passwd` or `Spec: docs/specs/../../x.md`,
  when the job runs, then the path is rejected as not matching the pattern and the job fails as
  "no spec named" — it never reads the path.
- Given a pull request carrying the `spec-exempt` label, when the job runs, then it passes and
  prints that the label exempted it.
- Given a pull request that deletes or edits `.github/workflows/ci.yml`, when CI runs, then the
  eval suite runs too and its gate-pinning task fails if the job is gone.

## Design notes

- **`scripts/spec-gate.sh`, called by the job.** A bash script, following `evals/run.sh`: it runs
  locally with no build, which is what lets it be tested by the eval suite rather than only in a
  pull request. Arguments are the spec path and the base ref; it prints one line and exits non-zero
  on failure. The workflow does the untrusted extraction and hands over an argument.
- **The status pattern mirrors `SpecHeaders.StatusLine()`**
  (`products/dashboard/backend/src/Features/Products/SpecHeaders.cs`), which already tolerates the
  `**Status:** Shipped` variants in the existing specs. Duplicating one regex in bash is deliberate:
  the alternative is building the dashboard inside CI to ask it a question about a text file. The
  drift that creates is real, and the golden task runs the script over every spec in
  `docs/specs/`, so a spec the dashboard parses and the gate does not is a failing eval rather than
  a surprise in a pull request.
- **Header only, first 15 lines**, same window as the parser, for the same reason: a shipped spec
  quotes its own status in prose further down.
- Changed paths come from `git diff --name-only "origin/$BASE...HEAD"`, not from the event payload,
  so the job needs `fetch-depth: 0` like the `checks` job already has.
- The job needs no write permissions and no secrets. Labels are read from the event payload.

## Risks and open questions

- **Dependabot.** A dependency bump changes `products/*/frontend/package.json`, so it hits the gate
  and has no spec. Spec 009 shows this department does write a spec for an upgrade that needs
  thought, but a routine patch bump does not deserve one. **Open question for the owner:** label
  those `spec-exempt` as they arrive (visible, slightly tedious), or exempt a pull request whose
  only changes are `package.json` / `package-lock.json` / `*.csproj` version lines (convenient, and
  a hole shaped exactly like a dependency confusion attack)? **Recommendation: label them.** The
  friction is a few seconds and it keeps the rule with no exceptions in code.
- **The gate is advisory until branch protection exists.** It reports, it cannot block. That is an
  owner action in GitHub settings and it is the single most valuable thing on this list — without
  it, every requirement here is a suggestion.
- **A pull request body can be edited after approval.** The author can swap the `Spec:` line for a
  different approved spec at any time. Accepted: the integrity anchor is the status on the base
  branch, not the reference, and a reviewer sees the body. Pinning the reference in a commit trailer
  instead was considered and rejected — a trailer cannot be fixed after the fact without a
  force-push, which is worse friction for no real gain.
- **This gate checks that a spec was approved, not that it was right.** Spec 013 would have passed
  it. Saying otherwise would be the ticked-box-that-is-false defect in a new costume. The real
  answer to 013 is an independent read before approval, which is a different change: the gatekeeper
  agent has never run on a spec, only on code.
- **This is real friction on small factory changes.** A one-line fix to a CI comment or a hook now
  needs an approved spec. That is the cost of the rule having no exceptions in code, and the
  `spec-exempt` label is the release valve — used by the owner, visible in the run. **Open question
  for the owner:** if that bites in practice, the honest fix is a standing "department maintenance"
  spec that such changes reference, not a widening of the exempt list.
- **`docs/` is exempt by construction, and that includes the ADRs and the playbook.** Requiring a
  spec in order to write a spec is a loop, so the documentation tree cannot be gated this way. It
  means the governance text itself is held by review alone. Accepted, and worth saying out loud
  rather than leaving someone to discover it.
- **The gate applies to its own build.** The pull request that implements this spec will be the
  first one the gate is asked about, and it must name spec 014 as `Approved` on `main`. That is the
  intended first real test, not an accident.
- **Specs still have no amendment trail.** Today's spec 013 amendment is a hand-written paragraph;
  the template has no `## Changelog`, no `Supersedes:`, no version, while ADRs have
  `Status: Superseded by NNNN`. Out of scope here and worth its own spec, because a gate that
  trusts a `Status:` line is only as good as the history behind that line.

## Security and data

- **Data touched:** this repository's own pull-request metadata — body, labels, changed paths — and
  the text of files already in it. No PII, no credentials, no customer data. Classification
  **Public** per [data-classification.md](../department/data-classification.md).
- **New trust boundary, and the main security point of this spec.** The pull-request body is
  attacker-controllable text (anyone who can open a pull request) that this job reads. It is passed
  through the environment, matched against a fixed pattern, and the extracted path is confined to
  `docs/specs/` by that pattern. It is never interpolated into a shell line and never used to read
  a path outside the repository. A traversal case is in the acceptance criteria for this reason.
- **Permissions:** `contents: read` only. The job writes nothing, comments nothing, and needs no
  token beyond the default. It must not be given `pull-requests: write`, which would let a change to
  this job start editing pull requests.
- **The gate protects itself only as far as the eval suite does.** An agent that weakens this
  workflow defeats every check downstream of it, which is why requirement 8 exists and why the
  branch-protection gap is named rather than glossed.

## Rollout and rollback

- **No feature flag; the flag is branch protection.** The job lands reporting-only: it runs on
  every pull request and fails loudly, but nothing stops a merge until the owner makes it required.
  That is the staged rollout — the department sees what it would have blocked before it blocks.
- **Verification before requiring it:** run the three failing cases and the passing one as real
  pull requests (they are cheap and they are the acceptance criteria), then turn on branch
  protection.
- **Rollback:** revert the pull request. The job holds no state and writes nothing, so a revert is
  complete. If the gate is required and wrong, the owner removes it from the required list in
  settings — faster than a revert and the reason the staged rollout is worth having.

## Test plan

- **Golden tasks (deterministic, in `evals/run.sh`):**
  - the `spec-gate` job exists in `ci.yml` and calls `scripts/spec-gate.sh`;
  - the script passes an `Approved` spec, fails a `Draft` one, fails a missing file, and fails an
    unparseable header, run against fixtures in a temporary directory;
  - the script rejects a path outside `docs/specs/`;
  - the script parses the status of **every** spec in `docs/specs/`, so it cannot drift from the
    dashboard's parser unnoticed;
  - `evals.yml` lists `.github/workflows/**` in its `paths:`.
- **Error paths proved by breaking them**, as this repository requires: delete the base-ref read and
  confirm the self-approval test fails; widen the path pattern and confirm the traversal test fails.
- **No network in any test.** The script reads git and files; the fixtures are local.
- **Manual:** the four pull requests from the Goal section, plus one that changes only a factory
  file (a workflow or a hook) and must fail. They are also the proof for the owner
  before branch protection is turned on.
- **Nothing else changes.** No product code, no plugin behaviour, so every other job must stay green
  untouched.
