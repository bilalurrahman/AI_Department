# ADR 0003: Waitlist store signals new-vs-existing on join

Status: Accepted
Date: 2026-11-29

## Context

Spec 003 (join confirmation email) needs to email a joiner **only on their first join**, never on an
idempotent rejoin. Today `IWaitlistStore.Join` returns a `WaitlistEntry` for both cases, so the
endpoint cannot tell whether a row was created or an existing one was returned. We need a reliable,
race-free signal, decided inside the store where the idempotency check already happens — not
reconstructed in the endpoint (e.g. comparing `Count()` before/after, which is racy).

## Options considered

1. **Return a `JoinOutcome(Entry, IsNew)` from `Join`.** Pros: the store is the single source of
   truth; no extra round-trip; the flag is set exactly where the new-vs-existing branch is decided.
   Cons: changes the interface return type; callers that read `.Position`/`.ReferralCode` directly
   would break unless mitigated.
2. **Add `bool TryJoin(email, ref, out WaitlistEntry)` alongside `Join`.** Pros: no change to
   existing `Join`. Cons: two methods doing nearly the same thing; easy to call the wrong one; the
   "convenience" `Join` hides the signal callers usually want.
3. **Infer in the endpoint** by checking existence or count around the call. Pros: no store change.
   Cons: racy under concurrency, duplicates the store's idempotency logic, and can email twice or
   never. Rejected.

## Decision

Option 1. `Join` returns `JoinOutcome` — a `readonly record struct { WaitlistEntry Entry; bool IsNew }`
— with passthrough properties (`Position`, `ReferralCode`, `Referrals`) delegating to `Entry`, so
existing callers that read those members compile unchanged. The endpoint uses `IsNew` to gate the
confirmation email and `Entry` for the response.

## Consequences

- The confirmation trigger has a correct, race-free signal computed where idempotency is already
  decided; both stores (in-memory and SQL) implement it identically.
- Passthrough properties keep the change small — no churn in the existing store tests.
- Future callers get newness for free (e.g. metrics on new vs returning joins) without another API.
- Revisit if the store grows more outcome states (e.g. "created", "updated", "rate-limited"); at that
  point an enum result may read better than a bool.
