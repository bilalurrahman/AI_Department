# waitlist

Third product in the AI Department, built from `templates/product-template` and the first from an
approved spec: [`docs/specs/002-waitlist-mvp.md`](../../docs/specs/002-waitlist-mvp.md). Lets a
prospective customer join a product waitlist, get a position and a referral code, and check status.

> Backend feature is working and tested, with an optional SQL Server store; the Angular frontend
> and infra are the template's stubs (fill in as the product grows — see the spec's later slices).

## Stack

.NET 8 (minimal API), SQL Server via EF Core (selected when a connection string is set; in-memory
otherwise), Angular (stub), Azure (Bicep stub), GitHub Actions.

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

## Status

MVP backend shipped per spec 002 with unit + integration tests, plus a full vertical: SQL
persistence via EF Core (`WaitlistDbContext` + `SqlWaitlistStore`, selected when
`ConnectionStrings:Default` is set; schema in `db/migrations/0001_init.sql`, verified on CI against
Sqlite), the Angular customer-facing UI (`frontend/`), and the hardening slice — opaque referral
codes and owner-authenticated stats — and the owner referral leaderboard on `GET /waitlist/stats`
(spec 004). The public status endpoint still exposes no PII.
