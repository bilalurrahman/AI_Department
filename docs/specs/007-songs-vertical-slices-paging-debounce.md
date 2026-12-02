# Spec 007: Songs — vertical slices, paged favourites, debounced search

Status: Shipped
Owner: bilal   Product: Songs   Date: 2026-11-30
Ticket: #30 (<https://github.com/bilalurrahman/AI_Department/issues/30>)

> **Shipped 2026-11-30 in three PRs:** A — vertical slices (#34, no behaviour change, tests
> unmodified apart from `using` lines); B — keyset paging (#35, `Page(limit, afterId)` replacing
> `All()`, no schema change); C — debounced search (#36, one RxJS pipeline ending in `switchMap`).
> Backend 95 tests, frontend 42, all offline.
>
> **Approved by the owner on 2026-11-30 — all three parts, with the drafted assumptions confirmed:**
> scope is **`products/songs/backend` only** (OPEN 1), "rebound effect" means **debounce at 300 ms**
> (OPEN 2), and the restructure **goes ahead now** rather than being deferred (OPEN 3).
>
> Intake: issue
> [#30](https://github.com/bilalurrahman/AI_Department/issues/30) "Convert this Project to Vertical
> Slicing", board item `product: songs`, `work type: feature`, p2, Triaged on 2026-11-30.
>
> Three open questions are marked **OPEN (owner)** below. Section 14 of the playbook says to ask
> rather than guess, and the answer to the first one changes the size of this spec by an order of
> magnitude.

## Problem

Three problems, related only in that the issue raised them together. They are kept in one spec
because the restructuring makes the other two cheaper, but they ship as separate PRs.

1. **The songs backend has no structure to grow into.** Every endpoint lives inline in
   `Program.cs` (164 lines), and the types are grouped by *what they are* — `SongSearch.cs`,
   `Favourites.cs`, `FavouritesDb.cs` — rather than by *what they do*. With four endpoints this is
   still readable. It stops being readable at a dozen, and adding a feature already means editing
   `Program.cs`, which every other feature also lives in. This is the file every future change
   collides on.
2. **`GET /favourites` returns everything.** The whole list, on every page load, forever. At twenty
   favourites nobody notices; at two thousand the response is megabytes and the UI janks. The list
   is newest-first and append-mostly, which is exactly the shape that pages well — so this is cheap
   to fix now and annoying to retrofit later.
3. **Search fires once per keystroke.** The UI only searches on submit today, so this is latent
   rather than live — but the moment search-as-you-type is added, typing "bohemian rhapsody" is 17
   requests. The iTunes Search API rate-limits at roughly **20 requests per minute per IP**, so one
   enthusiastic search would exhaust the budget and the next real search would fail.

## Goal and success measure

The songs backend is organised so that adding a feature means adding a folder, not editing a shared
file; the favourites list stays fast as it grows; and search-as-you-type costs about one request per
search rather than one per keystroke.

- **Measure (structure):** adding a new endpoint touches **no existing feature's files** — only a new
  folder plus one line of registration. Demonstrated by the paging and debounce work landing on top
  of the restructure.
- **Measure (paging):** `GET /favourites` returns at most one page and the SQL it issues fetches at
  most `pageSize + 1` rows, asserted in a test, regardless of how many rows exist.
- **Measure (debounce):** typing a ten-character term in one burst issues **one** search request,
  asserted in a test with a fake timer.

## Users and scenarios

- **Owner has 300 favourites** → opening the app loads the first page quickly and scrolls to more,
  instead of transferring the whole list.
- **Owner types "bohemian"** → results appear shortly after they stop typing, having cost one
  request, not eight.
- **Owner types, pauses, keeps typing** → the stale in-flight response never overwrites the newer
  one (an out-of-order response must not win).
- **A future agent adds a "recently played" feature** → creates `Features/RecentlyPlayed/`, touches
  no existing feature, and `Program.cs` stays the composition root rather than growing.
- **Developer / CI** runs the tests with no network and no SQL Server → everything still passes.

## Requirements

### A. Vertical slices (restructure — no behaviour change)

1. Backend code is organised by feature, not by layer. Proposed layout under
   `products/songs/backend/src/`:
   - `Features/SongSearch/` — the search endpoint, its request/response shapes, `ISongSearch`,
     `ITunesSongSearch`, `ITunesMapping`.
   - `Features/Favourites/` — the add/list/remove endpoints, their shapes, `IFavouritesStore`,
     `InMemoryFavouritesStore`, `SqlFavouritesStore`, `SongsDbContext`.
   - `Infrastructure/` — genuinely cross-cutting only: `IFeatureFlags`, the JSON result helper,
     store selection.
   - `Program.cs` — composition root: build, register, map each slice's endpoints, run.
2. Each slice exposes **one** registration entry point (e.g. `public static void MapXxx(this
   IEndpointRouteBuilder app)`), so `Program.cs` gains one line per feature and loses the endpoint
   bodies.
3. **No behaviour change.** Every existing endpoint keeps its route, status codes, request and
   response shape. The 55 existing tests must pass **unmodified** except where a `using`/namespace
   must change — and that exception must be visible in the diff, not hidden by rewriting tests.
4. The feature flag, the untrusted-content rules and the store-selection behaviour are unchanged.

### B. Paged favourites

1. `GET /favourites` accepts `pageSize` (default **25**, maximum **100**) and `cursor` (opaque,
   from the previous response). Invalid values are rejected with `400`, not silently clamped —
   except a missing one, which takes the default.
2. The response gains `nextCursor`: a value to pass back for the next page, or `null` on the last
   page. The `favourites` array keeps its existing per-item shape.
3. Paging is **keyset**, not `OFFSET`: the cursor encodes the last `Id` seen and the query is
   `WHERE Id < @cursor ORDER BY Id DESC` with `TOP (pageSize + 1)`. The existing primary key
   already serves this, so **no new index is needed**.
4. Paging is pushed to the database. Loading the whole table and slicing in memory is explicitly
   not acceptable, and a test asserts the row count fetched.
5. Both store implementations honour the same contract, as today.

### C. Debounced search in the UI

1. The UI searches **as you type**, debounced: no request until typing has paused for a configured
   interval (proposed **300 ms**).
2. An in-flight search is superseded by a newer term — the older response must never overwrite the
   newer one, even if it arrives later.
3. A term that trims to empty issues no request and clears the results.
4. The existing explicit Search button keeps working and bypasses the debounce.

Non-goals, explicitly deferred: changing any endpoint's contract beyond the additive paging fields;
touching the other three products; infinite scroll as a *design* (a "load more" control is enough);
caching search results; `ORDER BY` options or filtering on the favourites list; rate-limit handling
beyond what debounce gives (the backend already returns a clear `502`); and any change to the
container, CI or deployment setup.

## OPEN (owner) — answer before approval

1. **Scope.** This spec covers **`products/songs/backend` only**, because that is what the board
   item says (`product: songs`). The issue's wording ("Make the vertical slicing design repo for
   backend") could also mean *every* product. Doing all four is roughly four times the work, would
   touch Waitlist — which holds real data and whose SQL tests are only now being fixed
   ([PR #31](https://github.com/bilalurrahman/AI_Department/pull/31)) — and should be its own spec
   if wanted. **Assumed: songs only.**
2. **"rebound effect"** is read as **debounce** (wait for a pause in typing). The other plausible
   reading is *throttle* (at most one request per interval while typing continues). Debounce is the
   better fit for search, because the user wants results for the term they finished typing, not for
   its prefixes. **Assumed: debounce, 300 ms.**
3. **Is the restructure worth it now?** Honest answer below under Risks. The backend is 510 lines
   across 5 files. Vertical slicing pays off as a codebase grows; at this size the benefit is
   mostly in the *next* ten features. Doing it now is cheap and safe (55 tests); doing it later is
   neither. **Assumed: yes, now — but this is the owner's call, and it is reasonable to approve B
   and C and defer A.**

## Acceptance criteria

- Given the restructured backend, when the existing 55 tests run, then all pass with no change to
  any assertion.
- Given the restructured backend, when `Program.cs` is read, then it contains no endpoint bodies —
  only registration.
- Given 60 favourites and the default page size, when `GET /favourites` is called, then 25 are
  returned with a non-null `nextCursor`.
- Given that cursor, when `GET /favourites?cursor=…` is called, then the next 25 are returned, with
  no overlap and no gap against the first page.
- Given the last page, when it is returned, then `nextCursor` is `null`.
- Given `pageSize=0`, `pageSize=101` or a malformed `cursor`, when the endpoint is called, then the
  response is `400`.
- Given 1000 rows and `pageSize=25`, when a page is fetched, then the store fetches at most 26 rows.
- Given the flag is off, when the paged endpoint is called, then the response is `404`, as today.
- Given a user types ten characters within the debounce interval, when they stop, then exactly one
  search request is issued, for the full term.
- Given a slow response for "bohem" and a fast one for "bohemian rhapsody", when both return, then
  the displayed results are those for "bohemian rhapsody".
- Given the term is cleared, when the debounce elapses, then no request is issued and the results
  are empty.

## Design notes

- **Slice registration.** Each feature exposes one extension method; `Program.cs` calls
  `app.MapSongSearch()` and `app.MapFavourites()`. No reflection-based auto-discovery: it saves one
  line per feature and costs the ability to see what is registered by reading the file. Likely
  worth an ADR at build time if the shape is contested.
- **Cursor format.** Base64 of the last `Id`. It is opaque **to the client by contract** but is not
  a security boundary — there is no identity, so there is nothing to protect. It must be validated
  and rejected cleanly rather than trusted; a malformed cursor is a `400`, never an exception.
  Treat an inbound cursor as untrusted input.
- **Why keyset, not `OFFSET`.** `OFFSET n` makes the database walk and discard `n` rows, so page 40
  costs more than page 1. Keyset on a monotonic `Id DESC` is a range seek on the primary key and
  costs the same for every page. The list is newest-first and append-mostly, which is the case
  keyset is for. Deletions also shift `OFFSET` pages under the reader; keyset is immune.
- **`pageSize + 1`** is the standard "is there more?" trick: fetch one extra, and if it arrives,
  drop it and emit a cursor.
- **Debounce in Angular:** an RxJS `Subject` on the input with
  `debounceTime(300) → distinctUntilChanged() → switchMap(term => search(term))`. `switchMap` is
  the part that gives requirement C2 for free — it cancels the previous inner subscription, so a
  stale response cannot win. Testable with `fakeAsync`/`tick`, so no real timer and no flake.
- **Ordering** stays `Id DESC` (see
  [ADR 0006](../adr/0006-favourites-idempotency-at-the-index.md) — `Id` is insertion order, never
  ties, and SQLite cannot `ORDER BY` a `DateTimeOffset`). Keyset paging depends on that total
  order, so this is now load-bearing twice over.
- **Build order, one concern per PR:**
  - **PR A — restructure.** No behaviour change. Tests unmodified. This is the risky one, so it
    goes first and alone, where a regression has nowhere to hide.
  - **PR B — paged favourites.** Backend + UI "load more".
  - **PR C — debounced search.** Frontend only.

## Risks and open questions

- **The restructure is the risk, and it buys nothing visible.** It is a large diff that changes no
  behaviour, which is the diff type reviewers skim. Mitigations: it ships alone; no test assertion
  may change; and `git log --follow` stays useful because files move rather than being rewritten.
  If the diff cannot be kept to moves plus registration, that is a signal to stop and re-scope.
- **Vertical slicing can be premature.** At 510 lines across 5 files, the current layout is not
  yet painful. The argument for now is that it is cheap and safe at this size and gets more
  expensive with every feature. The argument against is real; it is OPEN question 3.
- **Paging changes a response shape.** `nextCursor` is additive, so existing clients keep working —
  but the UI must be updated in the same PR or the list silently truncates to 25 with no way to see
  the rest. PR B therefore covers backend and UI together, which is one concern, not two.
- **Debounce can feel broken** if the interval is too long. 300 ms is the common choice; it is
  configurable in case it feels wrong in use.
- **Rate limits during manual testing.** Search-as-you-type makes hitting the iTunes limit more
  likely. The backend already returns a readable `502`, and the UI already distinguishes it.
- **No identity, still.** Paging a shared list is fine today; if per-user lists ever arrive, the
  cursor must become per-user. Noted, not solved.

## Security and data

- Data touched: unchanged — public song metadata plus the owner's favourites. **No PII, no
  credentials.** See `data-classification.md`.
- New untrusted input: the **cursor**, which is client-supplied. It is parsed defensively and a bad
  value is a `400`. It encodes only a row id, which is not sensitive and leaks nothing — there is
  no identity and no per-user data to separate.
- No new secrets, no new outbound dependency, no change to egress (still `itunes.apple.com` only).
- No change to authentication, because there is none. The product stays localhost-only.
- The restructure must preserve the untrusted-content rules verbatim: HTTPS-only URLs, text
  binding, no `innerHTML`. A restructure that quietly drops one of those is the worst outcome here,
  so the existing tests covering them must survive unmodified.

## Rollout and rollback

- Everything stays behind the existing **`Songs`** flag; the restructure does not change what the
  flag gates.
- The restructure is pure refactor — rollback is reverting the PR, with no data implications.
- Paging is **additive**: clients that ignore `nextCursor` behave as before, except they see one
  page. Rollback is reverting PR B.
- Debounce is frontend-only; rollback is reverting PR C.
- **No migration.** No schema change is needed — keyset paging rides the existing primary key.

## Test plan

- **Restructure:** the existing 55 backend and 22 frontend tests pass **unmodified** (namespace
  changes aside, which must be visible in the diff). That is the entire safety argument for PR A.
- **Paging, store level (Sqlite):** page boundaries exact, no overlap and no gap across pages, last
  page emits a null cursor, and a seeded 1000-row table proves at most `pageSize + 1` rows are
  fetched.
- **Paging, endpoint level:** defaults applied; `pageSize=0`, `pageSize=101` and a malformed cursor
  each `400`; flag off still `404`.
- **Paging, deletion mid-page:** deleting a row between page fetches must not skip an unrelated row
  — the case `OFFSET` gets wrong and keyset gets right. Worth an explicit test since it is the
  reason for the design.
- **Debounce (Angular, `fakeAsync`):** one request for a burst of keystrokes; the newer term wins
  over a slower older response; an empty term issues nothing. No real timers, so no flake.
- **Manual (owner):** add enough favourites to cross a page boundary, scroll/load more, then
  search-as-you-type against the live iTunes API and confirm it neither lags nor rate-limits.
- **Gates:** `checks`, `dotnet`, `frontend` (both legs), `images` (both legs) and `golden-tasks`
  stay green; the eval gate's `/health` and `RollForward` invariants still hold after files move.
