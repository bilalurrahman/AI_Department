# Spec 011: the dashboard refreshes itself

Status: Approved
Owner: bilal   Product: dashboard   Date: 2026-12-03
Ticket: #121 (<https://github.com/bilalurrahman/AI_Department/issues/121>)

## Problem

The dashboard is the owner's window onto work in flight, and it is a snapshot. Every panel is
fetched once in `AppComponent`'s constructor; nothing re-fetches on its own. A promote or a delete
reloads only because that code path calls `load()` itself. So while CI runs on a pull request, the
stage row, the checks column and the pipeline view keep saying whatever they said when the page was
opened — and nothing on screen admits it. The owner reads a stale "pending" as current and reloads
the browser to find out whether it still is.

Worse than stale is *silently* stale: there is no timestamp, so a dashboard left open overnight
looks exactly like one opened a second ago.

## Goal and success measure

With the dashboard open and untouched, a pull request's checks going from pending to green shows up
on screen within 90 seconds without the owner doing anything, and the page always states how old
its numbers are — with all 205 existing dashboard tests (172 backend, 33 frontend) still green.

## Users and scenarios

1. The owner opens the dashboard while CI runs on a PR, and leaves the tab open. The checks column
   moves from `pending` to `success` on its own; the header's "updated" time keeps pace.
2. The owner merges a PR in the browser and wants it reflected now, not in a minute. They click
   **Refresh**: the server's GitHub cache is dropped and every panel is re-read.
3. The owner leaves the dashboard open in a background tab for an afternoon. No `gh` process is
   spawned while the tab is hidden; the first tick after they return re-reads and the "updated"
   time catches up.
4. The owner is halfway through typing a new item when a tick fires. The form keeps its text and
   stays open.

## Requirements

1. **A timer refresh.** Every 60 seconds the same five reads `load()` already performs run again.
   60s, not faster: `GitHubReader` caches a successful snapshot for exactly that long, so a shorter
   period would re-serve the cache and buy nothing.
2. **The timer refresh is quiet.** It must not raise the full-page `loading` state — blanking the
   panels once a minute is worse than stale data — and it must not clear `promoteNote`, the form,
   or the expanded row.
3. **A visible "updated" time** in the header, from the moment the last successful read landed, not
   from when it was requested. Before the first read lands it says nothing rather than lying.
4. **A manual Refresh button** that invalidates the server's GitHub cache first, so a click always
   asks GitHub. It shows the full `loading` state, because the owner asked for it and a button that
   looks inert for two seconds reads as broken.
5. **Nothing polls while the tab is hidden.** `document.visibilityState` is checked on each tick.
   Each tick spawns three `gh` processes server-side; a forgotten tab must not do that all day.
6. **No tick while a write is in flight** (`saving`, or a draft promote/delete). Those paths reload
   when they finish; a concurrent read would race their own `load()`.
7. **The two standing rules hold.** Switching views still fetches nothing, and the eval suite is
   still never run by a load — the timer calls `load()`, which has never touched `/api/evals/run`.
8. **A refresh that fails leaves the data it had.** An error sets `loadError`; it does not empty the
   panels. "Could not reach GitHub" is never rendered as "nothing there".

Non-goals: server-sent events, WebSockets or any push channel (`gh` is a subprocess per call, so
the server has nothing to push *from* without polling GitHub itself); a per-view or configurable
interval; animating a progress bar; re-running evals on a timer; refreshing the product panel's
`CLAUDE.md` read.

## Acceptance criteria

- Given the dashboard has loaded, when 60 seconds pass with the tab visible, then every panel is
  re-read and the "updated" time changes.
- Given a timer tick is in flight, when it completes, then `loading` was never set true and the
  panels never blanked.
- Given the tab is hidden, when a tick fires, then no request is made.
- Given a draft promote is in flight, when a tick fires, then no request is made.
- Given the owner clicks Refresh, then `POST /api/refresh` is called before the five reads, and the
  server's cached GitHub snapshot is dropped so the reads reach GitHub.
- Given the add-item form is open with text in it, when a tick fires, then the form is still open
  and still holds that text.
- Given a tick fails, then the previously loaded panels are still on screen and an error is shown.

## Design notes

**Backend — one endpoint.** `POST /api/refresh` calls `GitHubReader.Invalidate()` and answers
`{"invalidated": true}`. It is the only way for a client to drop that cache; `DraftCommands` already
calls `Invalidate()` directly after creating an issue, and this is the same action exposed to the
one button that needs it. It reads nothing and spawns no process — the five reads that follow do
the work.

**Frontend.** `load()` grows one optional argument: `load({ quiet: true })` skips
`loading.set(true)`. A `lastUpdated` signal is set in the journey subscription's `next`, which is
already the one that clears `loading` — i.e. the last of the five to land.

The timer is `interval(60_000)` with `takeUntilDestroyed()`, filtered by a single guard:
`document.visibilityState === 'visible' && !saving() && busyDraft() === null`. `interval`, not
`setInterval`, so the subscription dies with the component and a test can drive it with a fake
clock if it ever needs to.

**Why 60s and not 5s.** The TTL in `GitHubReader` is 60s and only successful snapshots are cached.
Polling at 5s would serve the same cached object eleven times out of twelve, so the screen would
not update any sooner — the data's floor is the TTL, not the poll rate. Lowering the TTL instead
would mean three `gh` process spawns every few seconds for a dashboard nobody is looking at. The
honest resolution of this view is one minute, and requirement 3 is what makes that visible rather
than hidden.

## Risks and open questions

- **A minute is not "real time".** The owner asked for real time; this is a one-minute refresh with
  the age on screen. Anything faster means either lowering the GitHub TTL (more `gh` spawns, same
  rate limit) or GitHub webhooks (a public endpoint, which this localhost-only app does not have).
  Recorded here rather than quietly delivered as if it were the same thing.
- A tick landing while the owner reads an expanded row re-sorts `visibleItems` if a stage advanced,
  moving the row. That is the data changing, which is the point; `expanded` is keyed by item id, so
  the row stays expanded.
- `visibilityState` is not a reliable "the owner is looking" signal (a visible tab behind another
  window still counts). It is a floor, not a guarantee.

## Security and data

No new data and no new classification. `POST /api/refresh` takes no body, returns no repository
content, and only removes an in-process cache entry — the worst a caller can do is make the next
read slower. The app binds `127.0.0.1` only (hard rule, unchanged), so there is no cross-origin
caller to consider. GitHub text stays untrusted data rendered as text.

## Rollout and rollback

No feature flag: the change is a timer and a button in a localhost-only tool, and a flag would be
more configuration than the thing it guards. Rollback is reverting the PR. Removing the timer alone
is deleting one `interval` subscription.

## Test plan

- Unit (frontend, Karma): a tick re-reads without setting `loading`; a tick is skipped while the
  document is hidden; a tick is skipped while a promote is in flight; `lastUpdated` is set after a
  successful load and not before; the Refresh button calls `/api/refresh` before the reads; a form
  with text survives a tick.
- Integration (backend, xUnit): `POST /api/refresh` answers 200, and a snapshot read after it
  re-invokes `gh` rather than serving the cached one.
- Manual: open the dashboard with a PR running in CI, watch the checks column change without a
  reload; confirm the Network tab is silent while the tab is in the background.
