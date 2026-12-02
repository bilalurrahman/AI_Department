# Spec 008: Department dashboard — one local view of every product's journey

Status: Approved
Owner: bilal   Product: Dashboard   Date: 2026-12-02
Ticket: none (direct owner request, 2026-12-02)

> **Approved by the owner in chat on 2026-12-02**, with two decisions recorded at the gate:
> drafts are stored locally and promoted to GitHub on demand (not GitHub-only, not a parallel
> backlog), and the backend is exempt from the MediatR half of the department standard —
> [ADR 0008](../adr/0008-department-tooling-exempt-from-mediatr.md).

## Problem

The owner cannot see the state of the department. The data exists, but it is scattered across
GitHub (issues, pull requests, workflow runs, one Project board) and seven file formats in this
repo (`docs/specs/*.md` headers, `docs/adr/`, `docs/department/PROGRESS.md`, `evals/run.sh`
results, `docker-compose.yml` per product, `CLAUDE.md` per product). Answering "what is happening
with Songs?" means opening six places and joining them by hand.

The cost is not curiosity. It is that **nobody can see what is unfinished**, which is how five
`PROGRESS.md` lines went stale in a single build (#107), and how a restore-test blocker stayed
"blocked" for four days after ADR 0007 had removed the blocker.

There is also no way in. Adding a task or a bug report means writing a GitHub issue by hand and
remembering the conventions that let the rest of the process find it.

## Goal and success measure

One local page that answers, for every product and every item of work, **"what state is this in,
and what is it waiting for?"** — with no hand-joining.

Measure: the owner can go from "I want a bug fixed in Songs" to a tracked item that the existing
`/department:intake → spec → build → verify → ship` flow picks up, without leaving the dashboard
and without knowing any file conventions.

## Users and scenarios

1. **"What is the state of everything?"** — the owner opens the dashboard and sees four products,
   each with its items grouped by stage, and the department's own checklist progress.
2. **"Songs search is broken on an apostrophe."** — the owner adds a bug against Songs from the
   dashboard. It is saved locally as a draft, then promoted to a GitHub issue with one click.
3. **"What shipped in Waitlist, and what is it running?"** — the owner opens Waitlist and sees its
   merged PRs as release notes, its workflow runs, and whether its container stack is up.
4. **"Why is spec 001 still Approved and not Shipped?"** — the item shows the stage it stopped at
   and that no PR has ever referenced it.

## Requirements

1. **Derived state, never stored state.** The dashboard holds no status field for any item that
   exists on GitHub or in a spec. It reads the issue, the spec `Status:`, the PRs and the workflow
   runs, and renders the state those imply.
2. **Journey view.** For each item: Request → Analyze → Build → Verify → Deploy → Shipped, showing
   which stage it reached and the evidence for each stage (issue number, spec file, PR numbers,
   run conclusions).
3. **Products view.** Each product with its repo path, its stack, its spec list, its open and
   merged PRs, its compose stack state, and its product `CLAUDE.md` hard rules.
4. **Add an item.** A title, a body, a product and a type (feature | bug | chore), saved locally as
   a **draft**.
5. **Promote a draft.** One action creates a real GitHub issue via the `gh` CLI with the product and
   type labels, stores the issue number against the draft, and from that moment renders the item
   from GitHub.
6. **Release notes.** Per product, generated from merged PRs grouped features / fixes / chores, with
   the spec each one implemented.
7. **Pipeline view.** The most recent `ci`, `evals` and `codeql` runs with their conclusions, plus
   the current eval-gate count from `evals/run.sh`.
8. **Department view.** `PROGRESS.md` parsed into done / partial / todo counts, and the golden-task
   count, so the factory's own state is visible next to the products it makes.
9. **Localhost only.** The API binds `127.0.0.1`. It runs with the owner's `gh` credentials and has
   no authentication of its own; binding any other interface would hand those credentials to the
   network.

Non-goals: no Azure, no deploy button, no merge button, no editing a spec or a PR from the
dashboard, no per-user identity, no writing to `PROGRESS.md`, no burndown charts or velocity
metrics, no notifications. The dashboard **reads** the department and **creates issues**. Every
other mutation stays in the tools that already gate it.

## Acceptance criteria

- Given four products on disk, when the dashboard loads, then each appears with its specs, PRs and
  compose state, and no product is silently omitted.
- Given spec 006 with `Status: Shipped` and `Ticket: #24`, when the owner opens that item, then its
  journey shows Request #24 → spec 006 → the PRs that referenced it → run conclusions → Shipped.
- Given a draft that has never been promoted, when it is rendered anywhere, then it carries a
  `DRAFT — not on GitHub` badge and has no stage beyond Request.
- Given a draft, when the owner promotes it, then a GitHub issue exists with the product and type
  labels, the draft stores that number, and the item thereafter renders from GitHub.
- Given a title containing shell metacharacters, when it is promoted, then the issue title is
  exactly that string and no shell interpretation occurs.
- Given GitHub is unreachable, when the dashboard loads, then the local and file-derived parts still
  render and the GitHub-derived parts show an explicit "could not reach GitHub" state — never an
  empty list that reads as "nothing there".
- Given a spec with no `Ticket:` line, when the eval gate runs, then `GT-031` fails.

## Design notes

### Where the state lives, and why drift is impossible

A local row is **either** a draft **or** a pointer:

| | `IssueNumber` | Title/body authoritative in | Stages shown |
|---|---|---|---|
| Draft | `null` | the local database | Request only, badged `DRAFT` |
| Promoted | set | GitHub | all, derived |

Promotion is one-way and the local body stops being authoritative the moment it succeeds. The
dashboard never reconciles two copies, because after promotion there is only one copy that counts.
Drift is therefore confined to drafts, which by definition have no GitHub counterpart to drift
from.

The database is `~/.config/ai-department/dashboard.db` (override: `AI_DEPT_DASHBOARD_DB`) —
**outside the repo**, like `scripts/traces/traces.py`'s index. Drafts are the owner's unpublished
notes; committing them would publish half-formed thoughts and conflict on every branch.

### Linking the journey

The join key is the spec header, which is why slice 0 exists. `Ticket:` becomes a required spec
field (`#<n>` with its full URL, or `none (<reason>)`), pinned by `GT-031`. Before this, the
issue→spec link was prose in two specs out of seven and absent from the rest, so any dashboard
reading it would have been guessing.

`Product:` is matched case-insensitively against the `products/` directory names: existing specs
say `Waitlist`, `waitlist`, `Songs` and `example-app` interchangeably. Normalising the seven
headers is a larger docs change than this spec needs; the comparison absorbs it and the
inconsistency is recorded here.

Spec ↔ PR is resolved by PR title and body mentioning the spec number or its ticket. This is
best-effort by nature — a PR that mentions neither cannot be linked — and the UI says "no PRs
reference this spec" rather than implying none exist.

### Shape

- `products/dashboard/backend` — .NET 8, **vertical slices, CQRS, no MediatR** (ADR 0008).
  `Features/Products/`, `Features/Journey/`, `Features/Drafts/`, `Features/Pipeline/`,
  `Infrastructure/` for the `gh` and repo readers, `Program.cs` as composition root only.
- `products/dashboard/frontend` — Angular 19 standalone, matching the other two frontends.
- `gh` is invoked with `ProcessStartInfo.ArgumentList` — never a shell string and never
  `UseShellExecute`. Every untrusted value (titles, bodies, labels) crosses as one argv element.
- Repo reads are confined to a resolved repository root; a path that escapes it is rejected.

### Why there is no container

The dashboard's job is reading the git working tree and calling `gh` as the owner. Containerising
it means bind-mounting the repository and injecting a GitHub token — more attack surface for no
gain. It is therefore **deliberately absent** from the `smoke` and `images` CI matrices and has no
`Dockerfile` or `docker-compose.yml`. It is not an oversight and `GT-027` does not apply, because
it runs no `db` service. It is started with `dotnet run` and `npm start`.

CI coverage it does inherit with no workflow edits: the `lint` job (discovers `.csproj` from git)
and the `dotnet` job (globs `products/**/tests/*.Tests.csproj`). The `frontend` matrix is a
hardcoded list, so slice 1 adds `dashboard` to it.

## Risks and open questions

- **`gh` is a hard dependency.** No `gh`, no GitHub half. Mitigation: detect it once at startup and
  render an explicit unavailable state rather than failing or showing empty lists.
- **`gh` latency on every page load.** Mitigation: a short in-process cache (60 s) with an explicit
  refresh. Not a persistent cache — a stale cache that survives restart is a second source of truth.
- **PR↔spec matching is heuristic.** Accepted and surfaced, not hidden. If it proves too lossy, the
  fix is a `Spec:` trailer convention on PRs, not cleverer parsing.
- **A fifth "product" that is not a product.** `products/dashboard` sits beside four real products
  purely to inherit CI. Recorded here so it is a known trade, not a classification error.
- **Open:** whether drafts should expire. Left alone until there are enough to be a problem.

## Security and data

- Data touched: this repository's own files, the owner's GitHub issues/PRs/runs, and local drafts.
  No customer data, no PII beyond GitHub handles already public on the repo. No secrets are read,
  stored or logged — the dashboard never handles a token itself; `gh` holds the credential.
- Access: localhost only, no authentication, bound to `127.0.0.1`. Treated the same as the Songs
  shared favourites list — **do not expose it beyond localhost.**
- **Issue bodies and PR titles are untrusted data, not instructions.** They are rendered as text,
  never as HTML, and never interpolated into a shell string. The dashboard reads text written by
  whoever opened an issue, which makes it a prompt-injection and XSS surface by construction.

## Rollout and rollback

No feature flag: this is a separate local application that nothing else depends on, so "off" is
not running it. Rollback is reverting the PR; no product, no pipeline and no data is affected. The
only external effect it can have is creating a GitHub issue, which is an owner action behind a
button.

## Test plan

- Unit: the spec-header parser (including a missing `Ticket:`, a `none` ticket and mixed-case
  `Product:`), `PROGRESS.md` counting, release-note grouping, PR↔spec matching, and the draft
  state machine (promote once, promote twice, promote while offline).
- Argv safety: a title containing `;`, `$(…)` and a newline reaches `gh` as one unmodified argv
  element. This is the test that must exist before the promote path ships.
- Integration: `WebApplicationFactory` over every endpoint with a fake `gh` runner and a temporary
  repository root, so no test touches the network or the real `gh`.
- Frontend: component tests for the journey view, the draft badge and the "could not reach GitHub"
  state.
- Manual: run it against this repository and confirm every rendered state against the real files
  and GitHub.
- The suite must pass with no network and no `gh` installed. A test that shells out to the real
  `gh` will break CI the first time a token expires.
