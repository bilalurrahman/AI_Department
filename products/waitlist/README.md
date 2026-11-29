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

All behind the `Waitlist` feature flag (off → every endpoint `404`).

- `POST /waitlist` body `{ "email": "a@x.com", "ref": "<optional code>" }` →
  `201 { position, referralCode, referrals }`. Idempotent per email; invalid email → `400`.
- `GET /waitlist/{code}` → `200 { position, referrals }` (no PII), or `404` if unknown.
- `GET /waitlist/stats` → `200 { total }` (owner view; a bare count).
- `GET /health` → `200`.

## Status

MVP backend shipped per spec 002 with unit + integration tests. SQL persistence is wired via EF Core
(`WaitlistDbContext` + `SqlWaitlistStore`, selected when `ConnectionStrings:Default` is set; schema
in `db/migrations/0001_init.sql`), verified on CI against Sqlite. Referral codes are position-derived
(enumerable) in the MVP, so the public status endpoint exposes no PII; opaque codes, owner-auth for
stats, and the Angular UI are later slices (see the spec's risks/non-goals).
