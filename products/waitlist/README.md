# waitlist

Third product in the AI Department, built from `templates/product-template` and the first from an
approved spec: [`docs/specs/002-waitlist-mvp.md`](../../docs/specs/002-waitlist-mvp.md). Lets a
prospective customer join a product waitlist, get a position and a referral code, and check status.

> Backend and Angular UI are working and tested, with an optional SQL Server store. The whole stack
> runs locally in containers (spec 005). Azure infra is still the template's Bicep stub — cloud
> deployment is owner-gated.

## Stack

.NET 8 (minimal API), SQL Server via EF Core (selected when a connection string is set; in-memory
otherwise), Angular 19, Docker Compose for local deployment, Azure (Bicep stub), GitHub Actions.

## Build & test

```bash
cd backend/tests && dotnet test
```

## Endpoints

All behind the `Waitlist` feature flag (off → every endpoint `404`). New joiners also get a
confirmation email when the `WaitlistEmails` flag is on (spec 003); the default sender logs and sends
nothing, and a real provider is an owner-gated step.

- `POST /waitlist` body `{ "email": "a@x.com", "ref": "<optional code>" }` →
  `201 { position, referralCode, referrals }`. Idempotent per email; invalid email → `400`.
- `GET /waitlist/{code}` → `200 { position, referrals }` (no PII), or `404` if unknown. Codes are
  opaque (80-bit random), so they are not enumerable.
- `GET /waitlist/stats` → `200 { total, topReferrers: [{ code, referrals, position }] }` —
  **owner only**. Requires `Authorization: Bearer <key>` or `X-Api-Key: <key>` (config
  `Waitlist:StatsApiKey`). Fail closed: no key configured → `404`; wrong/absent key → `401`.
  `topReferrers` ranks entries by referrals (desc, position tie-break), capped at
  `Waitlist:LeaderboardSize` (default 10), excluding zero-referral entries; no PII (opaque codes
  only). Spec 004.
- `GET /health` → `200`.

## Run the whole stack locally (Docker)

Runs the UI, the API and **real SQL Server** in containers — no Azure, no cloud account (spec 005).
Needs Docker with ~2 GB free RAM for the SQL Server container.

```bash
cd products/waitlist
cp .env.example .env     # then edit .env — it is gitignored, never commit it
docker compose up --build
```

Then open <http://localhost:8080>. To stop, `docker compose down`; add `-v` to also drop the
database volume (otherwise entries persist across restarts).

What happens on `up`: SQL Server starts and is health-checked, a one-shot `migrate` service creates
the database and applies `db/migrations/*.sql` (already-applied versions are skipped), then the API
starts, and finally nginx serves the UI. The API only starts once migrations have succeeded, so the
first run is not a race.

Notes:

- **Only the UI is published** (port `WEB_PORT`, default 8080). The API and SQL Server are reachable
  only on the compose network — the database is never exposed to the host.
- nginx serves the SPA *and* proxies `/waitlist` + `/health` to the API, so everything is one origin
  and no CORS config exists. See [ADR 0005](../../docs/adr/0005-single-origin-container-proxy.md).
  Adding a brand-new top-level API path prefix means adding a matching `location` block in
  `frontend/nginx.conf`; anything under `/waitlist` is already covered.
- Set `WAITLIST_STATS_API_KEY` in `.env` to use the owner endpoints; left empty,
  `/waitlist/stats` stays hidden (`404`).
- This stack is **local development only** — single-replica SQL Server, no HA, no backups, no TLS.
- `dotnet run` against the in-memory store still works exactly as before; containers are additive.

## Status

MVP backend shipped per spec 002 with unit + integration tests, plus a full vertical: SQL
persistence via EF Core (`WaitlistDbContext` + `SqlWaitlistStore`, selected when
`ConnectionStrings:Default` is set; schema in `db/migrations/0001_init.sql`, verified on CI against
Sqlite), the Angular customer-facing UI (`frontend/`), and the hardening slice — opaque referral
codes and owner-authenticated stats — and the owner referral leaderboard on `GET /waitlist/stats`
(spec 004). The public status endpoint still exposes no PII.
