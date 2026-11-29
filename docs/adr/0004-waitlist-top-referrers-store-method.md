# ADR 0004: Waitlist store exposes a top-referrers query

Status: Accepted
Date: 2026-11-29

## Context

Spec 004 (referral leaderboard) needs the owner-only `GET /waitlist/stats` endpoint to return the
entries with the most referrals, ranked. Today `IWaitlistStore` exposes `Join`, `TryGetByCode`, and
`Count` — no way to enumerate or rank entries. The ranking must be computed where the data lives
(the store), identically for the in-memory and SQL implementations, and the SQL version must push the
ordering and limit into the database rather than loading every row into memory.

## Options considered

1. **Add `IReadOnlyList<WaitlistEntry> TopReferrers(int limit)` to the store.** Pros: each store owns
   its own efficient query (LINQ-to-Entities for SQL translates to `ORDER BY ... LIMIT`); the
   endpoint stays thin; a bounded result (`limit`) caps the payload. Cons: widens the interface by
   one method that both stores must implement.
2. **Add a general `IReadOnlyList<WaitlistEntry> All()` / `IQueryable` and rank in the endpoint.**
   Pros: one accessor serves future queries. Cons: `All()` loads the whole table into memory and
   invites unbounded reads; leaking `IQueryable` couples the endpoint to EF and breaks the in-memory
   store's encapsulation (and its lock). Rejected.
3. **Maintain a separate ordered index / materialized leaderboard.** Pros: O(1) reads. Cons: premature
   at MVP scale; extra state to keep consistent under concurrency for no measured need. Rejected.

## Decision

Option 1. `IWaitlistStore` gains `IReadOnlyList<WaitlistEntry> TopReferrers(int limit)`, returning
entries with `Referrals >= 1`, ordered by `Referrals` descending then `Position` ascending (a
deterministic tie-break), capped at `limit`; a non-positive `limit` returns an empty list. The
in-memory store evaluates this under its existing lock; `SqlWaitlistStore` expresses it as a single
LINQ query so the provider does the ordering and limiting server-side. The endpoint projects each
entry to `{ code, referrals, position }`, deliberately dropping `Email` so no PII leaves the API.

## Consequences

- Both stores rank identically; an integration test asserts the two produce the same leaderboard.
- The SQL query is bounded (`Take(limit)`); a covering index on `Referrals` is a noted later-hardening
  option, not needed at MVP volume.
- The projection omits email by construction, keeping the leaderboard PII-free (opaque codes only).
- If future queries need richer slices (time windows, pagination), revisit with a dedicated
  read-model rather than widening this method — time-windowed "recent joins" additionally needs a
  join-timestamp column, which this slice does not add.
