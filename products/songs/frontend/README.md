# Songs frontend (Angular)

The UI for the Songs product: search for a song, add it to your favourites, remove it again. Talks
to the backend (`products/songs/backend`) over same-origin relative URLs (`/songs/search`,
`/favourites`, `/favourites/{id}`). Built from approved spec
[`docs/specs/006-favourite-songs.md`](../../../docs/specs/006-favourite-songs.md) — slice 3.

Angular 19, standalone components, no routing and no state library: one screen, two lists.

## Commands

```bash
npm ci            # install (uses the committed package-lock.json)
npm run build     # production build -> dist/product-frontend/browser
npm start         # dev server on http://localhost:4200, API proxied (see below)
npm test          # headless unit tests (Karma + Jasmine, ChromeHeadlessNoSandbox)
```

## Dev against the backend

Two terminals. The backend first, with the feature flag on and a fixed port:

```bash
cd ../backend/src
ASPNETCORE_URLS=http://localhost:5080 FeatureFlags__Songs=true dotnet run
```

Then this app:

```bash
npm start
```

`npm start` reads `proxy.conf.json`, which forwards `/songs` and `/favourites` to
`http://localhost:5080`. That keeps the browser on a single origin, so **there is no CORS
configuration anywhere** — the same arrangement the container slice gets from nginx
([ADR 0005](../../../docs/adr/0005-single-origin-container-proxy.md)). If the flag is off, every API
call returns 404 and the UI says the feature is turned off on the server.

## Handling untrusted provider content

Search results come from a third party, so they are **data, not instructions**
(`products/songs/CLAUDE.md`):

- Titles, artists and albums are bound as text (`{{ }}`). There is no `innerHTML` in this app.
- Artwork goes through `artwork()`, which returns the URL **only if it is absolute HTTPS**;
  anything else (`http:`, protocol-relative, `javascript:`, `data:`) renders a placeholder instead.
  The backend filters its own results the same way — this is the second half of the same boundary,
  because a favourite stored by some earlier client could still carry anything.

Both rules are covered by tests, including one that feeds a title containing `<img onerror=…>` and
asserts no element is created.

## Behaviour worth knowing

- **Adding is idempotent.** The server returns the entry that already exists, so a double click (or
  adding a song you already have) leaves exactly one row. The UI keys off the returned id rather
  than assuming the click was the first.
- **A search outage does not touch your favourites.** A `502` from the provider shows a search-only
  error and says so; the stored list stays on screen. This is asserted in a test.
- **A stale delete is not an error.** If the server answers `404`, the row is simply dropped.

## Structure

- `src/app/songs.service.ts` — typed HttpClient calls; the only place a URL is written.
- `src/app/app.component.*` — search box, results, favourites list.
- `*.spec.ts` — unit tests mock HTTP with `provideHttpClientTesting`, so **no backend and no
  network** is needed to run them.

## Not in this slice

Audio preview playback, playlists, per-user lists (the department has no identity yet — see the
spec's identity constraint), and the container image, which lands with the Dockerfile + compose
slice.
