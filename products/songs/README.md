# songs

Fourth product in the AI Department, built from an approved spec:
[`docs/specs/006-favourite-songs.md`](../../docs/specs/006-favourite-songs.md). Search songs on the
internet and keep a list of favourites.

> **Slice 1 (backend core) shipped.** Search + favourites with an in-memory store, behind the `Songs`
> flag. SQL persistence, the Angular UI, and containers are later slices.

## Stack

.NET 8 (minimal API), iTunes Search API for song lookup (**no API key, no OAuth**), in-memory store
for now (SQL Server next slice), Angular (later slice), GitHub Actions.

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

## Status

Slice 1 shipped: `ISongSearch` with the iTunes provider, pure mapping, in-memory favourites store,
and the four endpoints — 35 tests, all offline. Next: SQL persistence, then the Angular UI, then
containers (reusing the single-origin nginx proxy from
[ADR 0005](../../docs/adr/0005-single-origin-container-proxy.md)).
