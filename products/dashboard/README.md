# Department dashboard

One local page showing every product and every piece of work in the state the evidence says it is
in. Built from [spec 008](../../docs/specs/008-department-dashboard.md).

## Run it

Two terminals, from this directory.

```sh
cd backend/src && dotnet run
```

```sh
cd frontend && npm install && npm start
```

Then open <http://localhost:4200>. The API listens on `http://127.0.0.1:5090`, and `ng serve`
proxies `/api` to it so the browser stays on one origin.

**Localhost only, by design.** The dashboard runs with your `gh` credentials and has no
authentication of its own. Do not change the bind address.

## What it shows

| | Read from |
|---|---|
| Products, and what each one has | `products/*` on disk |
| Specs, their status and their ticket | `docs/specs/*.md` headers |
| Issues, pull requests, run results | the `gh` CLI |
| Department checklist and golden-task count | `docs/department/PROGRESS.md`, `golden-tasks.md` |

Each item's journey is **Request → Analyze → Build → Verify → Shipped**, with the evidence for
every stage shown next to it. Click a row to expand it.

## Nothing here is stored

The dashboard holds no status for anything. Every stage is derived from an issue, a spec header, a
pull request or a workflow run, so this page cannot disagree with the repository. That is spec
008's first requirement, not an implementation detail: a dashboard with its own status column would
be a ticked box that can be false, which is the thing the department keeps getting wrong.

Three consequences worth knowing:

- **Stages can be reached out of order.** A spec marked `Shipped` with no pull requests behind it
  shows `Shipped` as *stranded* — dashed, not filled — and the item's overall stage stops at the
  gap. Out-of-order completion never reads as completion.
- **"Could not reach GitHub" is said out loud.** If `gh` is missing, unauthenticated or offline,
  the file-derived half still renders and the GitHub half says it is *missing, not empty*.
- **A merge is not a review.** `main` has no branch protection, so the Verify stage carries that
  caveat rather than implying one happened.

## Without `gh`

Everything read from disk still works. Run `gh auth login` to get the rest. The dashboard never
handles a token itself — `gh` holds the credential.

## Not here yet

Spec 008's later slices: local drafts and promoting one to a GitHub issue (slice 2), and the
pipeline and release-notes views (slice 3). There is no `Deploy` stage: what actually deploys
anything is the `smoke` job inside CI, and `gh run list` reports a workflow's conclusion rather
than its jobs — so Deploy is folded into Verify until the pipeline view reads job level.

## No container

Deliberate. This reads your git working tree and calls `gh` as you; containerising it would mean
bind-mounting the repository and injecting a token. It is absent from the `smoke` and `images` CI
matrices for the same reason, which is commented in `ci.yml`.
