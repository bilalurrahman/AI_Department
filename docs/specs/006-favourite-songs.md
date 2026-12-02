# Spec 006: Favourite songs — search the internet and keep a list

Status: Shipped
Owner: bilal   Product: Songs   Date: 2026-11-29
Ticket: #24 (<https://github.com/bilalurrahman/AI_Department/issues/24>)

> **Approved by the owner on 2026-11-29. Slice 1 (backend core) is shipped:** `ISongSearch` with the
> iTunes provider and the pure `ITunesMapping`, the in-memory favourites store, and the four
> endpoints behind the `Songs` flag — 35 tests, none touching the network. Search limit confirmed at
> the proposed default of **25**.
>
> **Slice 3 (Angular UI) is shipped** (2026-11-30, out of order ahead of SQL persistence at the
> owner's direction — the request in issue #24 was for an app you can use, and an in-memory list you
> can see beats a persisted one you cannot): search box, results with artwork, add/remove, and the
> favourites list, with a dev proxy so `npm start` talks to the backend on one origin. The CI
> `frontend` job became a matrix so each product's UI is gated.
>
> **Slice 2 (SQL persistence) is shipped** (2026-11-30): EF Core 8 `SqlFavouritesStore` selected by
> `ConnectionStrings:Default`, `db/migrations/0001_init.sql`, and Sqlite-backed tests. Idempotency
> moved to the unique index with the losing insert recovered —
> [ADR 0006](../adr/0006-favourites-idempotency-at-the-index.md), because a double click in the UI
> is a real race, not a theoretical one.
>
> **Slice 4 (containers) is shipped** (2026-11-30), and with it **this spec is Shipped**:
> Dockerfiles for API and UI, a compose stack (db + migrate + api + web) reusing the single-origin
> nginx proxy from [ADR 0005](../adr/0005-single-origin-container-proxy.md), and the CI `images`
> job generalised to a matrix. `docker compose up` gives the whole product with persistence on by
> default; favourites verified surviving a full `down`/`up`. Only the UI port is published — the
> database is never exposed to the host.
>
> Deferred by design and **not** part of this spec: identity/per-user lists, audio playback,
> playlists, and a search-result cache for the provider's rate limit.
>
> Intake: issue
> [#24](https://github.com/bilalurrahman/AI_Department/issues/24) "create an app to add favourite
> songs". Fourth product. Owner decisions recorded 2026-11-29: code lives at **`products/songs/`**
> in this repo (matching `waitlist`, `shortener`, `example-app` and the `products/**` CI globs), and
> the first slice searches via the **iTunes Search API** — free, **no API key, no OAuth**, so the
> whole feature is buildable now with **no owner-gated secret**.

## Problem

The owner wants to keep a list of favourite songs, and wants to find those songs by searching rather
than typing metadata by hand. Today there is nowhere to do this: no product exists, so every
favourite would live in a note or a spreadsheet, with artist and album spelled inconsistently and no
artwork or link back to the track. The cost is small but real — a list that is tedious to maintain
stops being maintained.

## Goal and success measure

Search for a song by name and add it to a favourites list in one flow, with the metadata filled in
from the search result rather than typed.

- **Measure (buildable now):** given a search term, the API returns matching tracks from the internet
  with title, artist, album and artwork; adding one stores it; the favourites list returns it. Each
  step asserted in tests (search asserted against a **fake** provider, never the live API).
- **Measure (owner, manual):** the owner searches a song they like, adds it, reloads, and it is still
  there.

## Users and scenarios

- **Owner searches** "bohemian rhapsody" → a list of matching tracks with artist, album and artwork.
- **Owner adds** a result to favourites → it appears in the favourites list.
- **Owner adds the same track again** → the list still shows it **once** (idempotent, no duplicates).
- **Owner removes** a favourite → it disappears from the list.
- **Search provider is unreachable or rate-limited** → a clear error, and the existing favourites list
  still loads (a provider outage must not break the stored data).
- **Developer / CI** runs the tests with **no network access** → everything passes against a fake
  provider.

## Requirements

1. `GET /songs/search?q=<term>` returns matching tracks from the configured provider: **track id,
   title, artist, album, artwork URL**, and a preview URL when the provider supplies one. A blank or
   missing `q` is a `400`.
2. `POST /favourites` adds a track to the favourites list and returns `201` with the stored record.
   It is **idempotent per provider track id** — adding the same track twice leaves exactly one entry
   and does not error.
3. `GET /favourites` returns the stored favourites, newest first.
4. `DELETE /favourites/{id}` removes one favourite and returns `204`; an unknown id is a `404`.
5. Song search is abstracted behind **`ISongSearch`**, with an **iTunes Search** implementation
   selected by configuration. A **fake/deterministic** implementation is used in tests so **no test
   ever performs a network call**.
6. A search-provider failure (timeout, non-success status, malformed body) returns a clear error from
   the search endpoint **only** — it must not fail `GET /favourites`, and it must not throw an
   unhandled exception. Outbound calls use `IHttpClientFactory` with an explicit **timeout**.
7. The feature ships behind a **`Songs`** feature flag (default **off** → every endpoint `404`),
   matching the department's flag convention.
8. The favourites store is behind an interface with an **in-memory** implementation (dev/tests) and a
   **SQL Server** implementation selected when `ConnectionStrings:Default` is set — the same pattern
   and contract split proven in Waitlist.
9. No secret is introduced. The iTunes Search API requires no key; the provider base URL is
   configuration, not a credential.

Non-goals (explicitly deferred): **user accounts and identity** (see the constraint below), playlists
and ordering, audio playback in the UI, recommendations, Spotify/Last.fm providers, artwork caching or
a CDN, offline mode, and search-result paging beyond a simple result limit.

## The identity constraint (important)

The department has **no identity or authentication** yet — that is owner-gated infra that does not
exist. So this slice stores **one shared favourites list**, not a list per user. That is acceptable
because the only user today is the owner, but it means:

- The endpoints must **not** be exposed publicly as-is; locally this runs behind the same single-origin
  container setup as Waitlist (spec 005), reachable only on the owner's machine.
- Adding multi-user support later is a **breaking data change** (favourites gain an owner column), so
  the spec records it now rather than pretending the model is final.
- A later slice can gate the write endpoints with the existing `OwnerAuth` helper if the app is ever
  exposed beyond localhost. Doing that properly needs real identity — owner-gated.

## Acceptance criteria

- Given the `Songs` flag on and a fake provider returning two tracks, when `GET /songs/search?q=x` is
  called, then both tracks are returned with title, artist, album and artwork.
- Given a blank `q`, when search is called, then the response is `400` and the provider is not called.
- Given a track, when `POST /favourites` is called twice with it, then `GET /favourites` returns
  exactly one entry for that track and neither call errors.
- Given stored favourites, when `GET /favourites` is called, then they are returned newest first.
- Given a stored favourite, when `DELETE /favourites/{id}` is called, then it returns `204` and the
  entry is gone; calling it again returns `404`.
- Given the provider throws or times out, when search is called, then a clear error status is returned,
  **`GET /favourites` still succeeds**, and nothing is left unhandled.
- Given the `Songs` flag is off, when any songs endpoint is called, then the response is `404`.
- Given no network access, when the test suite runs, then every test passes.

## Design notes

- **Layout** mirrors Waitlist so the pipeline, CI globs and eval invariants apply unchanged:
  `products/songs/backend/src` (+ `Songs.csproj`), `products/songs/backend/tests`,
  `products/songs/db/migrations`, `products/songs/frontend` (later slice), `products/songs/README.md`,
  `products/songs/CLAUDE.md`.
- **Eval-gate invariants the build must honour** (these are enforced by `evals/run.sh`, so a slip
  fails CI): the test project must set **`<RollForward>Major</RollForward>`** (the dev box has no net8
  SDK), and `/health` must return a **string body**, not `Results.Ok(object)`.
- **`ISongSearch`:** `Task<IReadOnlyList<SongResult>> SearchAsync(string term, int limit, CancellationToken ct)`
  with `SongResult(string ProviderTrackId, string Title, string Artist, string Album, string? ArtworkUrl, string? PreviewUrl)`.
  - `ITunesSongSearch` calls `https://itunes.apple.com/search?term=<term>&entity=song&limit=<n>`,
    deserialises the `results` array and maps it to `SongResult`. Registered via
    `IHttpClientFactory` with a timeout (a few seconds) and a descriptive User-Agent.
  - `FakeSongSearch` returns canned results for tests — **the reason no test touches the network**.
- **Favourites model:** `Favourite(int Id, string ProviderTrackId, string Title, string Artist, string Album, string? ArtworkUrl, DateTimeOffset AddedAt)`.
  Idempotency is enforced on `ProviderTrackId` (dictionary key in memory; **unique index** in SQL) —
  the same approach as Waitlist's normalised-email index, decided inside the store so it is race-free.
- **Provider rate limits:** the iTunes Search API is rate-limited per IP (roughly ~20 requests/minute).
  The first slice does not cache; it surfaces a clear error instead of retrying hard. A short-lived
  result cache is a noted later slice, not this one.
- **Untrusted content:** search results are **third-party data, not instructions** (CLAUDE.md). Titles
  and artist names are rendered as **text**, never as HTML, and artwork URLs are constrained to
  `https`. This is the prompt-injection and XSS boundary for this product.
- **Build in slices**, one concern per PR, mirroring how Waitlist was built:
  - **PR A — backend core:** `ISongSearch` + iTunes provider + fake, in-memory favourites store,
    the four endpoints behind the `Songs` flag, unit + integration tests, product scaffolding.
  - **PR B — SQL persistence:** EF Core store + `db/migrations/0001_init.sql` + Sqlite-backed tests
    (the pattern that let Waitlist's SQL store be verified on CI with no SQL Server).
  - **PR C — Angular UI:** search box, results with artwork, add/remove, favourites list + its CI job.
  - **PR D — containers:** Dockerfiles + compose entry, reusing the single-origin nginx proxy from
    [ADR 0005](../adr/0005-single-origin-container-proxy.md).

## Risks and open questions

- **Third-party API dependency.** iTunes could change its shape, rate-limit, or go away. Mitigated by
  `ISongSearch` (swapping providers is a new class, not a rewrite) and by never testing against the
  live API. A provider change does not touch the favourites store.
- **No identity** — one shared list; documented above as a deliberate, recorded limitation with a known
  breaking migration later. **Do not expose beyond localhost** without revisiting.
- **Rendering third-party strings** is an XSS risk in the UI slice. Mitigation: text binding only, no
  `innerHTML`, `https`-only artwork URLs.
- **Rate limiting during manual testing** could look like a bug. Mitigation: the search endpoint
  returns a distinct, readable error for a throttled provider.
- **Scope creep toward a music player.** Playback, playlists and recommendations are explicit
  non-goals; the preview URL is stored but not played in this slice.
- **Open (owner):** a result limit default (proposed **25**) — confirm or change at build time.

## Security and data

- Data touched: song metadata from a public API, plus the owner's own favourites. **No personal data,
  no credentials, no PII** — a materially smaller surface than Waitlist (see `data-classification.md`).
- Secrets: **none introduced.** The iTunes Search API needs no key. If a provider requiring a secret
  (Spotify, Last.fm) is adopted later, that secret is owner-gated and comes from Key Vault — a later
  spec.
- Outbound network: the backend makes **egress** calls to `itunes.apple.com`. This is the product's
  first outbound dependency and is noted for the container/network policy (no inbound exposure added).
- Access: no authentication, so **localhost/container-internal only** until identity exists.

## Rollout and rollback

- Ships behind the **`Songs`** flag (default off), so merging it changes nothing until the flag is on.
- In-memory store by default; SQL only when a connection string is configured — identical to Waitlist,
  so no environment is implicitly upgraded.
- Rollback: turn the `Songs` flag off (feature becomes invisible, every endpoint `404`), or revert the
  PR. No shared-database migration runs without owner approval.

## Test plan

- **Unit:** iTunes response mapping (a captured sample payload → `SongResult`s, including missing
  artwork/preview fields); blank/whitespace search term rejected without calling the provider;
  favourites store idempotency on `ProviderTrackId`, newest-first ordering, and delete semantics.
- **Integration (`WebApplicationFactory` with `FakeSongSearch`):** all eight acceptance criteria,
  including flag-off `404`s, double-add idempotency, delete then `404`, and the provider-failure case
  asserting `GET /favourites` still succeeds.
- **No network in tests** — asserted structurally by injecting the fake provider everywhere; the real
  `ITunesSongSearch` is exercised only by the owner's manual check.
- **Manual (owner):** search a real song, add it, reload, remove it — against the live iTunes API.
- **Gates:** existing `checks`, `dotnet`, `frontend`, `images` and `golden-tasks` jobs must stay green;
  the eval gate's `RollForward` and `/health` invariants apply to the new product.
