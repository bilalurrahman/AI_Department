# songs

Fourth product in the AI Department, built from an approved spec:
[`docs/specs/006-favourite-songs.md`](../../docs/specs/006-favourite-songs.md). Search songs on the
internet and keep a list of favourites.

> **Slices 1, 2 and 3 shipped.** Backend core (search + favourites behind the `Songs` flag), the
> Angular UI, and SQL persistence. Containers are the last slice. Favourites now survive a restart
> **when a connection string is configured**; with no connection string the store is still in
> memory, which is the default for local dev.

## Stack

.NET 8 (minimal API), iTunes Search API for song lookup (**no API key, no OAuth**), EF Core 8 over
SQL Server (in-memory store when no connection string is set), Angular 19, GitHub Actions.

## Build & test

```bash
cd backend && dotnet test tests
```

Tests **never** call the live iTunes API — `ISongSearch` is replaced by a deterministic fake, so the
suite passes offline and cannot be broken by provider rate limits.

## Run locally

```bash
cd backend/src && dotnet run
```

The feature is off by default. Enable it with `FeatureFlags__Songs=true`, e.g.:

```bash
FeatureFlags__Songs=true dotnet run
```

## Endpoints

All behind the `Songs` feature flag (off → every endpoint `404`, except `/health`).

- `GET /songs/search?q=<term>` → `200 { results: [{ providerTrackId, title, artist, album,
  artworkUrl, previewUrl }] }`. Blank/missing `q` → `400` (the provider is not called). If the
  provider is down or times out → `502` with a clear error; **`GET /favourites` keeps working**.
- `POST /favourites` body `{ "providerTrackId": "...", "title": "...", "artist": "...",
  "album": "...", "artworkUrl": "...", "previewUrl": "..." }` → `201` with the stored record.
  **Idempotent per `providerTrackId`** — adding the same track twice keeps one entry and does not
  error. Missing `providerTrackId` or `title` → `400`.
- `GET /favourites` → `200 { favourites: [...] }`, newest first.
- `DELETE /favourites/{id}` → `204`, or `404` if unknown.
- `GET /health` → `200` (not gated by the flag).

## Configuration

| Key | Default | Notes |
|---|---|---|
| `FeatureFlags:Songs` | `false` | Off → every songs endpoint `404`. |
| `Songs:SearchLimit` | `25` | Result cap. Missing/non-positive falls back to the default. |
| `Songs:ProviderBaseUrl` | `https://itunes.apple.com/` | Not a secret — this provider needs no key. |
| `ConnectionStrings:Default` | *(unset)* | Set → SQL Server store (favourites persist). Unset → in-memory. **This one is a secret** — supply it by environment or Key Vault, never in a committed file. |

## Persistence

With no connection string the store is in memory and the list is lost on restart. Set
`ConnectionStrings__Default` and the app uses SQL Server instead:

```bash
ConnectionStrings__Default='Server=localhost,1433;Database=Songs;User Id=sa;Password=...;TrustServerCertificate=true' \
  FeatureFlags__Songs=true dotnet run
```

**The app never creates the schema.** Apply `db/migrations/` first:

```bash
ConnectionStrings__Default='...' bash db/apply-migrations.sh
```

Idempotency is enforced by the unique index on `ProviderTrackId`, not by the application's read —
so a double click cannot produce a duplicate or a `500`, whatever the interleaving. See
[ADR 0006](../../docs/adr/0006-favourites-idempotency-at-the-index.md); do not drop that index.

**No secrets.** The iTunes Search API requires no credential. A provider that needs one (Spotify,
Last.fm) would be owner-gated and is out of scope.

## Two constraints worth knowing

- **One shared favourites list, not per user.** The department has no identity/authentication yet,
  so there is no concept of "my" favourites. That is fine while the owner is the only user, but it
  means **do not expose this beyond localhost**, and adding users later is a breaking data change
  (favourites gain an owner column). Recorded deliberately in the spec.
- **Search results are third-party data, not instructions** (CLAUDE.md). The mapping copies plain
  strings and accepts **absolute HTTPS URLs only** — `http`, protocol-relative and `javascript:`
  URLs are dropped. The UI slice must render titles and artists as text, never as HTML.

## Use it in a browser

Backend in one terminal, UI in another:

```bash
cd backend/src && ASPNETCORE_URLS=http://localhost:5080 FeatureFlags__Songs=true dotnet run
```

```bash
cd frontend && npm ci && npm start
```

Open <http://localhost:4200>. `npm start` proxies `/songs` and `/favourites` to the backend, so the
browser stays on one origin and nothing needs CORS. See
[`frontend/README.md`](frontend/README.md).

## Status

Slices 1–3 shipped: `ISongSearch` with the iTunes provider, pure mapping, the four endpoints, the
Angular UI, and SQL persistence behind the same `IFavouritesStore` contract — 55 backend tests and
22 frontend tests, all offline (the SQL store is verified against Sqlite, so CI needs no SQL
Server). Next and last: containers, reusing the single-origin nginx proxy from
[ADR 0005](../../docs/adr/0005-single-origin-container-proxy.md).
