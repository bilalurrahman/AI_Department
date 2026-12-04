# Waitlist frontend (Angular)

Customer-facing UI for the Waitlist product: join the waitlist (email + optional referral code),
see your position and referral code, and check status by code. Talks to the backend
(`products/waitlist/backend`) over same-origin relative URLs (`/waitlist`, `/waitlist/{code}`,
`/waitlist/stats`).

Angular 20, standalone components. The feature is gated server-side by the `Waitlist` flag; when it
is off every endpoint returns 404 and the UI surfaces a friendly error.

## Commands

```bash
npm ci            # install (uses the committed package-lock.json)
npm run build     # production build -> dist/
npm start         # dev server on http://localhost:4200
npm test          # headless unit tests (Karma + Jasmine, ChromeHeadlessNoSandbox)
```

## Dev against the backend

Run the backend (`cd ../backend/src && dotnet run`, with `FeatureFlags:Waitlist=true`) and proxy the
API to it, e.g. add `proxy.conf.json` mapping `/waitlist` to the backend origin and run
`ng serve --proxy-config proxy.conf.json`. Kept out of the MVP slice to stay focused.

## Structure

- `src/app/waitlist.service.ts` — typed HttpClient calls to the API.
- `src/app/app.component.*` — the join form + status lookup.
- `*.spec.ts` — unit tests mock HTTP with `provideHttpClientTesting` (no backend needed).

## Later slices (per spec 002)

Opaque referral codes, an owner-authenticated stats view, and richer validation live in later
slices — see `docs/specs/002-waitlist-mvp.md`.
