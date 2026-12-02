# Spec 004: Waitlist referral leaderboard

Status: Shipped
Owner: bilal   Product: Waitlist   Date: 2026-11-29
Ticket: none (direct owner request, 2026-11-29)

> **Approved by the owner on 2026-11-29; shipped.** Builds on the shipped Waitlist vertical
> (spec 002, PRs #12–#16) and the owner-auth stats endpoint. No cloud, no new secret, no schema
> change — reuses the existing `Waitlist:StatsApiKey` owner key. `GET /waitlist/stats` now returns
> `topReferrers` alongside `total`; the store gained `IWaitlistStore.TopReferrers(limit)` on both
> implementations ([ADR 0004](../adr/0004-waitlist-top-referrers-store-method.md)), covered by store
> unit tests (in-memory + Sqlite) and endpoint integration tests.

## Problem

The owner can see the *total* number of people waiting (`GET /waitlist/stats`) but not **who is
driving referrals**. Referrals are the waitlist's growth engine, yet the owner has no view of which
referral codes are converting — so they cannot spot their best advocates, reward them, or tell
whether the referral mechanic is working at all. The data already exists in the store (every entry
carries a `Referrals` count); it is simply not exposed.

## Goal and success measure

The owner can retrieve a ranked list of the top referrers in one owner-authenticated call.

- **Measure (buildable now):** `GET /waitlist/stats` returns, alongside `total`, a `topReferrers`
  array ordered by referral count (descending), limited to the top N, containing only entries with
  at least one referral — asserted in integration tests.

## Users and scenarios

- **Owner (authorized)** calls `GET /waitlist/stats` with the owner key → receives `total` plus a
  `topReferrers` leaderboard (opaque code, referral count, queue position), highest referrers first.
- **Owner, empty/no-referral list** → `topReferrers` is an empty array (never an error).
- **Unauthorized / no key configured** → unchanged from today: `401` (wrong/absent key) or `404`
  (no key configured). The leaderboard is never exposed anonymously.
- **Public user** → unaffected; no new public surface. Join and status-by-code behave exactly as now.

## Requirements

1. `GET /waitlist/stats` (owner-only, existing auth) returns `topReferrers`: a list of the entries
   with the **most referrals**, ordered by `Referrals` **descending**, tie-broken by `Position`
   **ascending** (earlier joiners rank first on a tie), limited to a configurable **N** (default
   **10**).
2. Only entries with **`Referrals >= 1`** appear. With no referrals anywhere, `topReferrers` is `[]`.
3. Each leaderboard item exposes **only** the opaque referral `code`, the `referrals` count, and the
   `position` — **no email** and no other PII.
4. The leaderboard honours the **same owner authentication** as `total` (fail-closed: `404` when no
   key is configured, `401` on a wrong/absent key). It adds **no** new unauthenticated surface.
5. The cap **N** is read from configuration (`Waitlist:LeaderboardSize`, default `10`); an absent,
   non-numeric, or non-positive value falls back to the default.
6. Both store implementations (in-memory and `SqlWaitlistStore`) produce the same ordering and
   limiting for the same data.

Non-goals: time-windowed or "recent joins" counts (needs a join timestamp column + migration — a
later slice), pagination/cursors, a public leaderboard, exposing joiner emails, referral fraud
detection, and any UI (the Angular surface for this is a separate slice if wanted).

## Acceptance criteria

- Given several entries with differing referral counts and the owner key, when the owner calls
  `GET /waitlist/stats`, then `topReferrers` lists them by referrals descending, position ascending
  on ties, capped at N, and excludes zero-referral entries.
- Given no entry has any referrals, when the owner calls stats, then `topReferrers` is `[]` and
  `total` is still correct.
- Given more than N referrers, when the owner calls stats, then exactly N items are returned (the
  highest), and each item has only `code`, `referrals`, and `position` (no `email`).
- Given a wrong or absent owner key, when stats is called, then the response is `401` (or `404` when
  no key is configured) and no leaderboard data is returned.
- Given the in-memory store and the SQL store with identical data, when stats is called against each,
  then the leaderboards are identical.

## Design notes

- **Store contract:** add `IReadOnlyList<WaitlistEntry> TopReferrers(int limit)` to `IWaitlistStore`.
  - *In-memory:* under the existing lock, `_rows.Where(r => r.Referrals >= 1)
    .OrderByDescending(r => r.Referrals).ThenBy(r => r.Position).Take(limit)` → snapshots.
  - *SQL (`SqlWaitlistStore`):* `_db.Entries.Where(x => x.Referrals >= 1)
    .OrderByDescending(x => x.Referrals).ThenBy(x => x.Position).Take(limit)` → snapshots. No schema
    change; reads existing columns, backed by the natural index usage (full scan acceptable at MVP
    scale; a covering index is a later hardening note).
  - This is the one real design decision (a new contract method on both stores) — record it in a short
    **ADR** when built, consistent with ADR 0003.
- **Endpoint:** extend the existing `GET /waitlist/stats` handler. After the auth checks, read
  `Waitlist:LeaderboardSize` (default 10), call `store.TopReferrers(n)`, and project each entry to
  `new { code = e.ReferralCode, referrals = e.Referrals, position = e.Position }` — **dropping the
  email**. Response becomes `{ total, topReferrers: [...] }`.
- **PII:** the projection deliberately omits `WaitlistEntry.Email`. The opaque code is already
  owner-visible and is not PII; referral count and position are not PII.
- **Config:** `Waitlist:LeaderboardSize` added to `appsettings.json` with a documented default.

## Risks and open questions

- **Contract change touches both stores and their tests** — low risk, fully covered by unit +
  integration tests; mirrors the ADR 0003 pattern.
- **Accidental PII exposure** — mitigated by projecting an explicit anonymous shape that omits email;
  an integration test asserts no `email` field appears in the leaderboard.
- **Unbounded scan at scale** — acceptable at MVP volume; `Take(limit)` bounds the payload. A covering
  index on `Referrals` is noted for a later hardening slice, not this one.
- **Tie ordering** — defined (position ascending) so results are deterministic and testable.
- **Open (owner):** should the leaderboard also surface in the Angular owner view? Out of scope here;
  a follow-up UI slice if wanted.

## Security and data

- Data touched: existing `Referrals`, `Code`, and `Position` columns — **no email** leaves the
  endpoint. No new data stored.
- Access: owner-only, reusing `OwnerAuth` and the `Waitlist:StatsApiKey` secret (Key Vault in prod;
  never committed, never logged). No new secret.
- Classification (`data-classification.md`): leaderboard output is non-PII (opaque codes + counts).

## Rollout and rollback

- No new feature flag required: the leaderboard is part of the already-owner-gated stats endpoint,
  which is invisible unless `Waitlist` is on **and** an owner key is configured. If a flag is
  preferred, it can ship behind the existing `Waitlist` flag with no extra surface.
- Rollback: revert the PR — `GET /waitlist/stats` returns just `total` again, as today. No data
  migration, so rollback is clean.

## Test plan

- **Unit:** store `TopReferrers(limit)` — ordering (referrals desc, position asc tie-break), the
  `Referrals >= 1` filter, the `limit` cap, and empty input → empty list; for both stores (SQLite for
  `SqlWaitlistStore`, as in the existing SQL store tests).
- **Integration (`WebApplicationFactory`):** owner-authorized stats returns `total` + a correctly
  ordered, capped leaderboard; zero-referral data → `[]`; each item carries `code`/`referrals`/
  `position` and **no** `email`; wrong/absent key → `401`/`404` with no leaderboard.
- **Manual (owner):** with the owner key, join a few entries with referrals and confirm the
  leaderboard ranks them as expected.
