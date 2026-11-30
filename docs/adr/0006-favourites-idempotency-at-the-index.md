# ADR 0006: Favourites idempotency is enforced by the unique index, not by the read

Date: 2026-11-30
Status: Accepted
Context: spec [006](../specs/006-favourite-songs.md), slice 2 (SQL persistence)

## Context

`POST /favourites` is specified as idempotent per `ProviderTrackId`: adding the same track twice
leaves exactly one entry and does not error. The in-memory store gets this for free — one lock
around a dictionary. The SQL store does not.

The obvious implementation is read-then-insert: look for a row with that track id, return it if
present, otherwise insert. Under concurrency that is a check-then-act race. Two requests can both
read "not present" and both insert, and the second insert either creates a duplicate (no unique
index) or throws a constraint violation that reaches the caller as a 500.

This race is not theoretical here. The UI fires `POST /favourites` on a click; a double click, two
browser tabs, or a retried request all produce exactly this interleaving. The feature's single most
visible promise — "adding the same song twice keeps one entry" — is the thing the race breaks.

The existing Waitlist SQL store has the same shape and documents its race as cosmetic (a duplicate
*position* value, while the unique indexes still hold). For favourites the equivalent failure is
not cosmetic: it is either a duplicate row or a failed add.

## Decision

**The unique index on `ProviderTrackId` is the enforcement point. The application's read is an
optimisation, and the losing insert is recovered rather than surfaced.**

Concretely, in `SqlFavouritesStore.Add`:

1. Read by `ProviderTrackId`; if present, return it. This is the common path and avoids a pointless
   insert attempt.
2. Otherwise insert. If `SaveChanges` throws `DbUpdateException`, detach the row that lost, re-read
   by `ProviderTrackId`, and return the row that won.
3. If that re-read finds nothing, the exception was *not* the uniqueness race — rethrow, because
   something genuinely failed and swallowing it would hide a real fault.

`UX_Favourites_ProviderTrackId` in `db/migrations/0001_init.sql` is therefore load-bearing, not
decoration, and the migration says so.

Related, and decided at the same time: `All()` orders by `Id DESC`, not `AddedAt DESC`. `Id` is a
monotonic identity column, so it *is* insertion order and it never ties, whereas two adds in the
same tick share an `AddedAt`. SQLite additionally cannot `ORDER BY` a `DateTimeOffset` at all, so
ordering on `AddedAt` would have worked on SQL Server and thrown on the provider the tests run
against. `AddedAt` is stored for display, not for sorting.

## Alternatives considered

- **Read-then-insert and accept the race** (the Waitlist precedent). Rejected: for favourites the
  loss is a duplicate row or a 500 on an ordinary double click, not a cosmetic field.
- **`MERGE` / upsert in raw SQL.** Atomic and provider-specific. Rejected: it would bypass the EF
  model, and `MERGE` on SQL Server has a long history of concurrency caveats that would need their
  own hints to be safe. The index approach is simpler and provider-portable.
- **A transaction with `SERIALIZABLE` isolation or an application lock.** Correct, but it serialises
  every add to make a rare collision impossible, and it still needs the index as a backstop.
- **Insert first, catch, then read (no pre-read).** Equivalent in correctness and one query shorter
  on the first add, but it makes the ordinary "already a favourite" path throw an exception every
  time, which is both slow and noisy in logs.

## Consequences

- Correct under concurrency: the client cannot produce a duplicate or a 500 by clicking twice,
  whatever the interleaving.
- The index must never be dropped or made non-unique. A migration that did so would turn a
  recovered race into silent duplicate rows. The migration file carries that warning.
- The catch block is deliberately narrow: only a `DbUpdateException` whose re-read finds the row is
  swallowed. Every other failure still surfaces.
- A re-add returns the **stored** row, so newer metadata for the same track id is ignored. That
  matches the in-memory store and the spec's idempotency wording. Refreshing stale metadata would
  be a separate, explicit operation.
- Tested directly, and the tests are verified by mutation. `Interleave`, a test-only EF
  `SaveChangesInterceptor`, lands a competing write from a second `DbContext` inside the store's
  `SaveChanges` — after it has read and decided to insert, before its row reaches the database.
  That window is the only one the recovery path answers, and it cannot be reached from outside
  `SaveChanges`: a competing write issued before `Add` is simply found by the store's own read,
  which takes the ordinary "already there" branch. A second test drives a `DbUpdateException` with
  no winning row behind it and asserts the exception surfaces. Each was confirmed to fail when its
  branch is broken — replacing the recovery with a rethrow fails the first; returning the losing
  row instead of rethrowing fails the second. A third test asserts the database itself rejects a
  duplicate, so the guarantee is also verified where it lives.

  **History.** Until the follow-up PR that added these tests, this bullet claimed the interleaved test existed when it did not. The
  original test committed the competing row *before* calling `Add`, so the store's own read found
  it and returned early; the `catch` block was never entered by any test, and the whole suite
  passed with the recovery path replaced by a `throw`. The code was correct throughout — only its
  coverage, and this ADR, were wrong. Recorded because an ADR that overstates its evidence is
  worse than one that admits a gap: it invites the next reader to simplify the thing it protects.
