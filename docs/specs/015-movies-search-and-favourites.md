# Spec 015: Movies — search the internet and keep a list of favourites

Status: Approved
Owner: bilalurrahman   Product: movies   Date: 2026-12-10
Ticket: none (direct owner request, 2026-12-10: a movie search app with favourites and an IMDb-like theme)

> **Approved by the owner in chat on 2026-12-16**, after the provider change below. Three things the
> approval does **not** settle, carried forward deliberately:
>
> 1. **MediatR stays required** (§D.3), because this spec was approved as written. Nothing in this
>    repo uses MediatR today — no package reference, no `IRequestHandler` — and
>    `templates/product-template/backend/CLAUDE.md` says its licence needs an ADR before a version is
>    pinned. So slice 1 opens with an owner gate, not with code: either that ADR, or an amendment
>    dropping MediatR for this product the way [ADR 0008](../adr/0008-department-tooling-exempt-from-mediatr.md)
>    does for the dashboard.
> 2. **TMDB's response shape is still unverified.** One live call at the start of slice 1, before the
>    mapping is written.
> 3. **The API key does not exist yet.** The owner creates it. The build does not wait on it — the
>    product ships with the key absent and fails closed.
>
> Three ambiguities in the request were put to the owner on
> 2026-12-10 rather than guessed, and all three are answered below and recorded in *Design notes*:
> favourites are a **shared server-side list** as in `products/songs` (the request said "saving in
> browser"; the owner chose the server-side list), and the theme is **IMDb-*like* only**, with
> IMDb's own logo, palette and trade dress written in as a non-goal.
>
> **Amended 2026-12-16 — the provider changed.** The first draft named the keyless iTunes Search API
> with `media=movie`, on the strength of songs already using that provider. **It does not work:**
> probed on 2026-12-10 and again on 2026-12-15, `media=movie` returns `resultCount: 0` for every term
> tried (`blade runner`, `star wars`, `inception`, and the single letter `a`), `entity=movie` and
> `attribute=movieTerm` likewise, and a direct `/lookup` of a known film id returns nothing — while
> `media=music`, `media=tvShow` and `media=ebook` all return results from the same endpoint. Apple has
> removed movies from the Search API. The provider is now **TMDB with a free, server-side API key**,
> which changes the Security and data section materially: this product now holds a **Restricted**-class
> secret, where the first draft deliberately held none. That trade, and the keyless option that was
> rejected, are recorded in *Design notes*.
>
> No instruction was embedded in the request text. It was treated as data.

## Problem

The department has four products and none of them is a film app. The owner wants to look up a movie
on a free internet source and keep the ones worth watching, without creating an account — no identity
and no end-user credentials, which is most of what makes this cheap to build now.

The real problem being solved is not "we lack a movie app". It is that `products/songs` proved a
shape — search an untrusted third-party provider, map its results, keep a curated list — and that
shape has never been reused. If a second product of the same shape costs a week, the shape is not
reusable and the department has one product, not a pattern. This spec is therefore deliberately
derivative: nearly every hard question is answered by citing spec 006, spec 007, spec 012, ADR 0006
and `products/songs/CLAUDE.md` rather than being reopened.

## Goal and success measure

A visitor can search for a film by title, see poster, title and year, and add it to a favourites
list that survives a restart of the stack — with no account, no login and no credential a visitor
ever supplies or sees.

- **Measure:** from a clean `docker compose up`, a search for a title returns at least one matching
  film with a poster, adding it twice yields exactly one favourite, and the favourite is still there
  after a full `down`/`up`. Verified through nginx on the published port, per
  [ADR 0007](../adr/0007-local-container-stack-is-the-deployment-target.md), not against `dotnet run`.
- **Secondary measure (the reuse claim):** the backend is built as vertical slices from the first
  commit, and the search slice is a near-copy of `Features/SongSearch` with the provider query
  changed. If that copy does not fit, the pattern needs an ADR, not a workaround.

## Users and scenarios

1. **A visitor searches for "blade runner."** Results appear as a poster grid — poster, title, year
   — shortly after they stop typing, having cost one request rather than one per keystroke.
2. **A visitor marks two films as favourites, then double-clicks the second one.** The favourites
   list holds exactly two entries. The double click does not create a duplicate and does not error.
3. **The provider is down, rate-limiting, or the key is missing or wrong.** Search shows a clear failure message; the
   favourites list still loads and the page still works. No unhandled exception reaches the response.
4. **A visitor has 300 favourites.** The list loads one page and offers to load more, rather than
   transferring the whole table.

## Requirements

### A. Search (slice 1 — backend)

1. `GET /movies/search?term=<q>&limit=<n>` queries **TMDB's movie search**, behind an
   `ISearchMovies` abstraction with a pure mapping type, mirroring `Features/SongSearch`
   (`ISongSearch` + `ITunesMapping`). Default `limit` **25**, maximum **100**, matching spec 006's
   confirmed default.
2. A result carries the provider's film id, title, release year, poster URL and overview. Every
   string is copied as a plain string. TMDB returns a poster *path*, not a URL, so the mapping
   composes it against the image base URL — that composition is the mapping type's job and is unit
   tested, because a path joined wrongly is how a `javascript:` value would sneak past a naive check.
3. **The API key is server-side only and never reaches the browser.** The frontend calls our own
   `/movies/search`; it never talks to TMDB. A key in client code, a query string logged, or a key
   echoed in any response body fails review.
4. **The product fails closed without a key.** No key configured ⇒ search answers the same `502` as a
   provider outage and logs that the key is absent, once, without its value. It must not throw at
   startup and must not disable `/health` or the favourites endpoints.
5. **Provider results are untrusted third-party data.** URLs are accepted only if they are
   **absolute HTTPS**, through a check equivalent to `Infrastructure.UntrustedUrl.HttpsOnly`. A
   result whose poster URL fails the check keeps the film and drops the URL; it is not discarded and
   it is not passed through.
6. A provider failure, timeout, rate-limit or auth rejection answers `502` with no provider detail in
   the body, and never throws out of the handler. A `401`/`403` from TMDB — a wrong or revoked key —
   must not be reported to the client as anything more specific than that.
7. The product ships behind a `Movies` feature flag, as every product here does. Flag off ⇒ the
   endpoints answer `404`.

### B. Favourites (slice 2 — backend + persistence)

1. `POST /movies/favourites` adds a film; `GET /movies/favourites` lists them newest-first;
   `DELETE /movies/favourites/{id}` removes one.
2. **Adding is idempotent at the unique index**, not at a read-before-insert: a unique index on the
   provider's film id is what makes a double click safe under concurrency, and the losing insert is
   recovered. This is settled —
   [ADR 0006](../adr/0006-favourites-idempotency-at-the-index.md) — and is not reopened here.
3. **The client's URLs are untrusted too.** `POST` filters the poster URL through the same HTTPS-only
   check the search path uses. Songs shipped without this for three slices and could persist a
   `javascript:` URL; filtering happens at **both** boundaries — the API decides what is persisted,
   the UI decides what is rendered.
4. Listing is **keyset paged**: `pageSize` (default 25, max 100) and an opaque `cursor`, with
   `nextCursor` in the response and `WHERE Id < @cursor ORDER BY Id DESC` in the database. Ordering
   is by `Id`, never by a timestamp. There is **no** "fetch everything" store method; the store's
   only read takes a limit. Per spec 007 §B and `products/songs/CLAUDE.md`.
5. **The cursor is untrusted client input.** Decode defensively and answer `400` on anything
   malformed. It is opaque by contract and is not a security boundary.
6. Persistence is SQL Server via forward-only SQL in `db/migrations/`, applied by the migrate step.
   **The app never creates the schema.** In-memory store when no connection string is configured.

### C. The IMDb-like shell (slice 3 — frontend)

1. Angular 20 standalone app: a search field, a **poster grid** of results, and the favourites list,
   in a persistent dark shell — a left sidebar on desktop (brand, the two section links, the
   favourites count) collapsing to a top bar at 375px, following spec 012's shell rather than
   inventing a second layout language.
2. Dark theme with a **yellow accent** of our own choosing, picked for contrast against our own
   surfaces. Posters carry a rating affordance where the provider gives one.
3. Search is **debounced at 300 ms** and an in-flight request is superseded by a newer term — a
   stale response must never overwrite a newer one. An empty/whitespace term issues no request and
   clears the results. Per spec 007 §C.
4. Poster URLs are rendered through an accessor that re-checks HTTPS before the value reaches an
   `img src`. Results are rendered as **text** — never `innerHTML`.
5. Every poster has a meaningful `alt`, the grid is keyboard-navigable, and add/remove controls have
   accessible names. A dark theme with a yellow accent must still clear WCAG AA contrast for body
   text and controls.

### D. Architecture

1. `products/movies/`, scaffolded from `templates/product-template/`, so it inherits the
   `products/**` CI globs with no extra setup.
2. Backend in **vertical slices from the first commit**: `Features/MovieSearch/`,
   `Features/Favourites/`, `Infrastructure/` for cross-cutting only, `Program.cs` as composition
   root holding no feature logic.
3. **CQRS with MediatR**, per the department's *Engineering conventions*. This product is **not**
   covered by the [ADR 0008](../adr/0008-department-tooling-exempt-from-mediatr.md) exemption — that
   exemption is for department tooling (`products/dashboard`) only and explicitly does not extend to
   a product. This is new backend work, so the conventions bind: endpoints dispatch a request through
   MediatR and do nothing else.
4. Containers: `docker-compose.yml` with db + migrate + api + web, reusing the single-origin nginx
   proxy from [ADR 0005](../adr/0005-single-origin-container-proxy.md). **Only the web port is
   published** — the database is never exposed to the host. `frontend/nginx.conf` and
   `frontend/proxy.conf.json` must be kept in step.

Non-goals — explicitly not in this spec:

- **IMDb's actual brand.** Not their logo, not their wordmark, not their yellow lifted as "the IMDb
  yellow", and no reproduction of IMDb's page layouts or distinctive trade dress. "IMDb-like" here
  means a dark theme, a yellow accent and a poster grid. This is a legal boundary, not a design
  preference, and a PR that imports an IMDb asset or copies their palette fails review.
- **Identity, accounts, logins, per-visitor lists.** Favourites are **one shared list** with no
  identity, exactly as songs is. Adding per-user support is a breaking data change needing its own
  spec.
- **Browser-local favourites.** The request said "saving in browser"; the owner chose the shared
  server-side list instead (*Design notes*). `localStorage` is not part of this spec.
- Cast, crew, user reviews, ratings aggregation, trailers, playback and recommendations. TMDB carries
  some of these; this spec takes title, year, poster and overview and leaves the rest.
- Any second provider, provider fallback, or switching providers at runtime. One provider, one key.
- Obtaining the API key. The owner creates it; the build does not, and cannot.
- Search-result caching, provider rate-limit handling beyond what debounce gives, filtering or sort
  options on the list, infinite scroll as a design (a "load more" control is enough).
- Azure, any cloud deployment, and any exposure beyond localhost.

## Acceptance criteria

- Given the `Movies` flag is off, when any `/movies/*` endpoint is called, then the response is `404`.
- Given the flag is on and a term of "blade runner", when `GET /movies/search` is called, then the
  response contains films with title, year and an **absolute HTTPS** poster URL, and no other scheme
  appears in any URL field.
- Given a provider result whose poster URL is `javascript:alert(1)`, when the search response is
  built, then the film is present and its poster URL is absent.
- Given the provider returns `500` or times out, when `GET /movies/search` is called, then the
  response is `502`, carries no provider detail, and `GET /movies/favourites` still answers `200`.
- Given **no API key is configured**, when the app starts, then it starts normally and `/health` is
  green; and when `GET /movies/search` is called, then the response is `502` and
  `GET /movies/favourites` still answers `200`.
- Given the provider rejects the key with `401`, when `GET /movies/search` is called, then the
  response is `502` and its body says nothing about a key being wrong.
- Given any search or error response, when its body and the logs are inspected, then the key's value
  appears in neither.
- Given a TMDB poster *path*, when the mapping composes the poster URL, then the result is an
  absolute HTTPS URL; and given a path crafted to escape the base URL, then no URL is produced.
- Given an empty favourites list, when the same film is posted twice concurrently, then exactly one
  favourite exists and both calls succeed.
- Given a `POST /movies/favourites` body whose poster URL is not HTTPS, when it is stored, then the
  persisted row has no poster URL.
- Given 300 favourites and `pageSize=25`, when `GET /movies/favourites` is called, then at most 26
  rows are fetched from the database, the response holds 25 items and a non-null `nextCursor`.
- Given a `cursor` value that is malformed, when `GET /movies/favourites` is called, then the
  response is `400`.
- Given the search field, when ten characters are typed in one burst, then exactly **one** search
  request is issued.
- Given a slow request for "blade" and a later fast one for "blade runner", when the slow response
  arrives last, then the displayed results are those for "blade runner".
- Given a 375px viewport, when the page loads, then there is no sidebar column and the brand, search
  field and favourites count remain reachable.
- Given a clean `docker compose up`, when a film is favourited and the stack is taken `down` and up
  again, then the favourite is still listed — verified through nginx on the published port.

## Design notes

**Owner decisions, 2026-12-10.** Three things in the request were genuinely unresolved and were put
to the owner rather than guessed:

1. **"A free source of the internet." — reopened and re-decided 2026-12-16.** The first draft chose
   the keyless iTunes Search API with `media=movie`, because songs already used that provider and it
   needed no secret. **That provider cannot serve movies.** Probed 2026-12-10 and re-probed
   2026-12-15: `media=movie` returns `resultCount: 0` for `blade runner`, `star wars`, `inception`
   and the bare letter `a`; `entity=movie` and `attribute=movieTerm` the same; `/lookup` of a known
   film id returns nothing — while `media=music`, `media=tvShow` and `media=ebook` all return results
   from the same endpoint, so the API is healthy and movies are simply gone from it.

   Three replacements were weighed:

   - **TMDB with a free API key — chosen.** Official, documented, maintained, with posters on an
     image CDN and generous rate limits.
   - **OMDb with a free API key.** Simpler and returns an IMDb rating directly, but thinner data, a
     1,000/day free cap and weaker poster quality. Same secret cost as TMDB for less.
   - **Cinemeta (Stremio's public endpoint) — rejected.** It is genuinely keyless and was *tested
     working*, returning title, year and poster for "blade runner". Rejected anyway on two grounds:
     it is an unofficial community service with no terms of use or availability guarantee for this
     purpose and can disappear without notice, and its metadata is IMDb-derived, which sits badly
     against this spec's own "do not copy IMDb" non-goal. Depending on it would make the department's
     reference pattern rest on someone's side project.

   **What this costs.** The first draft's best property was that nothing in the product was
   **Restricted** — no key, no token, nothing to leak. That is now untrue: TMDB needs a server-side
   key. "No login, no credentials" still holds in the sense the request meant it — *end users* never
   authenticate — but the Security and data section below changes accordingly, and the product follows
   `products/waitlist`'s pattern for `StatsApiKey`: empty default in `appsettings.json`,
   env/user-secrets in dev, never committed.

   **The key is not a build blocker.** The product ships with the key absent and fails closed, so the
   build, CI and the whole test suite never need one. The owner creates the key and sets it locally
   when they want to use the product; until then the `Movies` flag stays off and search returns `502`.

   **TMDB's exact response shape is unverified** — I hold no key, so unlike the iTunes finding this
   rests on documentation, not a live call. Confirm the field names and the image base URL with one
   live call at the start of slice 1, before writing the mapping.
2. **"Saving in browser history."** The natural reading is `localStorage`, which would mean no
   favourites endpoints, no database and no migrations. **The owner chose the shared server-side
   list** instead, matching `products/songs`. Recorded here because it is the opposite of what the
   request's wording suggested, and because it carries songs' constraint with it: one list, no
   identity, localhost only.
3. **"The theme should look like IMDb."** Reproducing IMDb's logo, exact brand colours or
   distinctive trade dress is a legal risk rather than a design choice. **Owner confirmed
   IMDb-*like* only** — dark theme, yellow accent, poster grid — with the brand itself a non-goal.
   This mirrors how spec 012 bounded "looks like Spotify".

**Reused decisions (not reopened):** untrusted provider results and HTTPS-only URLs, filtering at
both boundaries, a provider outage breaking only search, idempotency at the unique index
([ADR 0006](../adr/0006-favourites-idempotency-at-the-index.md)), keyset paging with an untrusted
cursor and ordering by `Id`, a feature-flagged rollout, the single-origin nginx proxy
([ADR 0005](../adr/0005-single-origin-container-proxy.md)), and the local container stack as the
deployment target ([ADR 0007](../adr/0007-local-container-stack-is-the-deployment-target.md)).
See `products/songs/CLAUDE.md`, which should be copied to `products/movies/CLAUDE.md` and adapted —
its "Hard rules for this product" were each paid for by a bug.

**No new ADR is expected.** Every architectural question here already has one. If slice 1 finds that
TMDB's response does not fit `ISearchMovies` as shaped, that is an ADR.

**Slices, each its own PR under ~400 lines:** 1 — scaffold + search behind the flag; 2 — favourites
with SQL persistence and paging; 3 — the Angular shell; 4 — containers and the compose stack.

## Risks and open questions

- **TMDB's response shape is unverified.** Nobody has made a live call — there is no key yet. Unlike
  the iTunes finding, this rests on documentation. Mitigation: one live call at the start of slice 1
  before the mapping is written; the mapping type is pure and cheap to change.
- **The product now holds a Restricted-class secret**, where the first draft held none. This is the
  single biggest change from the original design and the main thing to review. Mitigation: empty
  default, env/user-secrets, fail closed, server-side only, never logged, no test needs it.
- **A second provider has already proved unreliable.** iTunes was chosen on the reasonable assumption
  that a provider songs uses for music would serve movies, and it did not. Mitigation: `ISearchMovies`
  keeps the provider behind one interface with a pure mapping, so a third change costs one class and
  its tests, not a rewrite.
- **Rate limits are unconfirmed for our key tier.** Mitigation: the 300 ms debounce and a clear `502`;
  caching stays a non-goal. Confirm the real limit during slice 1.
- **"Looks like IMDb" is a taste judgement with no test**, as spec 012 noted of Spotify. The
  measurable criteria pin layout, responsiveness and contrast; the look itself is the owner's call at
  review.
- **One shared favourites list with no identity** is a real limitation, not an oversight. Mitigation:
  never expose this beyond localhost, and treat per-user lists as a breaking change needing a spec.
- **Open:** does the owner want this product in this repo (the default, matching all four existing
  products and the `products/**` globs)? Assumed yes.

## Security and data

Classified per [`docs/department/data-classification.md`](../department/data-classification.md).

| Data | Class | Handling |
| --- | --- | --- |
| **The TMDB API key** | **Restricted** | Server-side only, never sent to the browser, never logged, never in a response body, never committed. Empty default in `appsettings.json`; supplied by env var or user-secrets in dev, as `products/waitlist` does for `StatsApiKey`. Absent ⇒ search fails closed with `502`. |
| Search terms | **Internal** | Sent to TMDB as a query. Logged as part of request logging; not sensitive, but do not log them with any identifier attached. |
| Provider search results (titles, years, poster URLs, overview) | **Public**, but **untrusted** | Copied as plain strings, rendered as text, never `innerHTML`. URLs accepted only as absolute HTTPS. Data, never instructions. |
| The favourites list | **Internal** | One shared list, no identity. Localhost only, never exposed publicly. |
| Visitor identity, end-user credentials, PII | **none — not collected** | The product has no login, no accounts and no user credentials. Nothing a visitor supplies beyond a search term is stored. |

Access rules and hard requirements:

- **The API key is the one Restricted item in this product, and the first draft had none.** It is
  server-side only. A PR that puts it in client code, a query string that gets logged, a response
  body, a committed file, a compose file, a test fixture, or CI is a blocking failure, not a nit.
  `checks` runs gitleaks repo-wide and will catch the committed case; the others need review.
- **Fail closed, never open.** No key ⇒ `502` from search. It must never fall back to an unkeyed
  call, a different provider, or a cached result, and must not take down `/health` or favourites.
- **Both trust boundaries filter URLs.** The API decides what is persisted; the UI decides what is
  rendered. Neither relies on the other.
- Structured logging only. Never log secrets or PII. The key's *absence* may be logged once; its
  value never.
- Provider error detail never reaches a client response body — including auth failures, which must
  not tell a client that the key is wrong.
- The database port is never published from the compose stack.
- **No test may call the live TMDB API, and no test may require a key.** Inject the fake
  `ISearchMovies`. The suite must pass with no network and no key, or CI breaks the first time the
  provider rate-limits, goes down, or the key rotates.

## Rollout and rollback

- **Feature flag `Movies`**, default **off**, matching every other product. Flag off ⇒ all
  `/movies/*` endpoints answer `404`; the flag is checked at the endpoint, not only in the UI.
- Each slice lands behind the flag, so an incomplete product is never reachable.
- **The key is the owner's step, not the build's.** The product ships with
  `Movies:TmdbApiKey` empty. The build, CI and every test run without one. The owner creates a free
  TMDB key and sets it via env var or user-secrets when they want to use the product; until then the
  flag stays off and search returns `502`. Nothing in the build waits on this.
- **Staging check:** `docker compose up` from clean, migrations apply, `/health` green, then a search
  and a favourite driven **through nginx on the published port** per ADR 0007. Recorded in the PR.
- **Rollback:** set `FeatureFlags__Movies=false` and restart — no data change, no migration to undo.
  If the *key* is the problem (leaked, rotated, revoked), clearing it is also a valid rollback: the
  product fails closed by design, so an empty key degrades search to `502` and breaks nothing else.
  Rolling back a *shipped* slice is a revert of its PR; migrations are forward-only, so a reverted
  migration needs a new forward migration, never an edit to an applied one.
- **Observability** is what exists locally: Serilog structured JSON on stdout, compose healthchecks,
  `/health`. There is no local alerting
  ([definition-of-done.md](../department/definition-of-done.md) → *Observability*); say so in the PR
  rather than imply an alert exists.

## Test plan

### Unit (backend)

- The provider mapping: a well-formed provider payload maps to the expected film; a missing year,
  missing poster and missing overview each map without throwing.
- Poster URL composition: a normal TMDB poster path yields an absolute HTTPS URL; a path containing
  `..`, a scheme, a protocol-relative prefix, or whitespace yields no URL rather than a malformed one.
- Key handling: with no key configured the search path returns the failure result and does not throw;
  the key's value never appears in any produced message or log line (asserted, not assumed).
- URL filtering: `http://`, `javascript:`, a protocol-relative URL, a relative path and an empty
  string are each rejected; a valid `https://` URL passes. Asserted on **both** the search path and
  the `POST` path.
- Cursor decoding: a malformed, truncated, negative and absurdly large cursor each produce the
  `400` path rather than an exception.
- Paging: the store's read never fetches more than `pageSize + 1` rows, asserted against a seeded
  table.

### Integration (backend, `WebApplicationFactory`, no network)

- Flag off ⇒ `404` on every endpoint. Flag on ⇒ `200`.
- Fake provider returns results ⇒ shapes and status codes as specified.
- Fake provider throws / times out ⇒ `502`, no provider detail in the body, and
  `GET /movies/favourites` still `200`.
- **No key configured** ⇒ app starts, `/health` green, search `502`, favourites `200`.
- Provider answers `401`/`403` ⇒ `502`, and the body contains no mention of a key or credential.
- The whole suite runs green with no network and with no key present in configuration or env — this
  is asserted by CI simply never providing one, so a test that needs a key fails the build.
- Idempotency under concurrency: two competing adds of the same film ⇒ one row, both succeed. This
  must reach the recovery branch — a competing write issued *before* `Add` is caught by the store's
  own read and proves nothing, so use an interleaving interceptor as songs does, and **confirm the
  test by breaking the recovery path and watching it fail**.
- `limit` and `pageSize`: default applied when absent, `400` when out of range (not silently
  clamped).
- Sqlite-backed store tests, so persistence is covered with no SQL Server.

### Frontend (Angular, offline)

- Debounce: a ten-character burst issues one request, with a fake timer.
- Out-of-order responses: the stale response does not win.
- Empty/whitespace term issues no request and clears results.
- A non-HTTPS poster URL arriving from the API never reaches an `img src`.
- Responsive: sidebar present on desktop, absent at 375px with the brand and count still reachable.
- Accessibility: posters have `alt` text, controls have accessible names, and the dark/yellow
  palette clears WCAG AA contrast for body text and controls.

### Manual, through the stack

- Clean `docker compose up`; search a title; favourite it; double-click add; reload; `down`/`up`;
  confirm the favourite survives and there is exactly one. Through nginx on the published port.
- Confirm the database port is not published (`docker compose ps`).
- With no key set: stack comes up, `/health` green, search shows the failure message, favourites work.
- Then with a key set in the owner's env: a real search returns real films with real posters. This is
  the only step that needs a key and the only one the owner must run themselves.
- Visual review of the IMDb-like shell by the owner — explicitly including a check that no IMDb
  asset, wordmark or copied palette value is present.
