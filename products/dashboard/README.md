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
| Your own drafts, until you promote them | a SQLite file on this machine |
| Workflow runs and the eval gate | `gh run list` |
| A product's hard rules | that product's `CLAUDE.md` |
| Release notes | merged pull requests, grouped by their title |

## The layout

A rail on the left lists the products; the main area shows **one view at a time** — Work,
Pipeline, Releases, Department — switched from the tabs under the title. Everything is loaded on
the first read, so switching views fetches nothing and costs nothing; the product you pick in the
rail scopes Work and Releases, and is ignored by Pipeline and Department, which are the
repository's and not a product's.

The number beside a product is its **unfinished** items. A product with none shows no number
rather than a `0`, which reads as a failed fetch.

The work table shows, per row: the item, its title, its product, **its spec** (number and status),
**how many pull requests** are behind it, the five-stage progress track and the furthest stage it
reached. Hovering the pull-request count says how many of them are merged. Spec and PRs are the
two widest facts and the first to go when the window is narrow — under about 1180px they drop out
rather than squeezing the title, and both are in the expanded row either way.

Next to the count, a coloured dot is the checks result for that work — and it appears **only when a
run was actually found**. An open pull request never has one (the result is read from a merged
squash commit), and `gh run list` is capped, so an older merge has none either. A grey dot on every
row would read as a verdict where no question was asked, so nothing is drawn.

Each item's journey is **Request → Analyze → Build → Verify → Shipped**, with the evidence for
every stage shown next to it. Click a row to expand it.

## Adding a task or a bug

**Add a task or bug** writes it down on this machine only. It shows as `DRAFT`, at Request, with
every later stage marked *not on GitHub* — because nothing in the process can see it yet.

Expand it and **Promote to a GitHub issue** creates the issue, applies the `product:` and `type:`
labels that already exist on the repository (reporting any that do not, rather than creating them),
and from that moment **GitHub owns the text**. The item reappears as an issue, its stages derived
like everything else, and the local row becomes a pointer rather than a second copy. Promotion is
one-way; **Delete draft** works only before it.

**Labels, and why they matter.** Promote applies only labels that already exist, and this
repository has no `product:*` or `type:*` labels — so today both are skipped and reported. The item
still stays under the right product, because the promoted draft records which product you filed it
against and the journey view falls back to that. If you create the labels once
(`gh label create product:songs`, `gh label create type:bug`, and so on) promote will attach them
and the link becomes GitHub-native, which is better: it survives even if this machine's drafts
database does not. The dashboard will never create a label itself — a typo would silently add one
to the repository.

Drafts live in `~/.config/ai-department/dashboard.db`. Set `AI_DEPT_DASHBOARD_DB` to put them
elsewhere. This is the only thing the dashboard stores, and it stores no status — see below.

## Pipeline and release notes

**Pipeline** lists each workflow with its newest run, how it did across the window, and the branch
that run was on. The **eval gate** is called out because it is the one check whose failure means
the department's own rules were broken rather than a product — and its badge names the branch,
because the newest eval run is often a feature branch and "eval gate: success" on its own reads as
"green on main".

Two limits, both stated in the page rather than left to be assumed:

- The window is GitHub's most recent 40 runs across every workflow and branch. A workflow missing
  from the list has no run *inside that window* — not necessarily none ever.
- These are **workflow** conclusions, not job results. That is the same reason the journey view
  has no `Deploy` stage.

Select a product and its panel also shows **its open pull requests** (matched on the paths they
touched) and **its hard rules, read out of its own `CLAUDE.md`** — never restated here, so this
cannot drift from the rules an agent actually loads. Three products have no rules for three
different reasons, and the panel says which: `example-app` has no `CLAUDE.md`, `waitlist` and
`shortener` have one with no `Hard rules` section. An empty list would have read as "this product
has no rules".

**Run the eval suite now** runs `evals/run.sh` on this machine and lists the tasks that failed
(passes are not listed — 32 green lines are noise, the one failure is the news). It is never run on
a page load: **measured at 2m40s on Windows**, where the suite shells out once per fixture. The
button says so before you click. The gate badge above it is the last *CI* run, which is a different
thing: that one ran on GitHub, at a commit.

**Release notes** group every merged pull request by its conventional-commit type: features, fixes
(`fix` and `perf`), chores (`chore`, `ci`, `docs`, `build`, `refactor`, `test`, `style`, `revert`),
and a fourth group for titles that follow no convention — shown rather than guessed into one of the
others, the same rule as an orphan spec. Selecting a product scopes them, matched on **the paths
the pull request touched, not its `(scope)`**: a scope is a label somebody typed, the paths are
what changed.

This repository has no git tag and no GitHub release, so there is no boundary to cut notes on. The
page says so. What you get is everything merged, newest first.

## No status is stored

Apart from your own drafts, the dashboard stores nothing — and it holds no status for anything,
drafts included. Every stage is derived from an issue, a spec header, a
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

Spec 008's last slice: the repository and links panel (slice 4). There is no `Deploy` stage — see
**Pipeline and release notes** above for why.

## No container

Deliberate. This reads your git working tree and calls `gh` as you; containerising it would mean
bind-mounting the repository and injecting a token. It is absent from the `smoke` and `images` CI
matrices for the same reason, which is commented in `ci.yml`.
