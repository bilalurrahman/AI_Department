# Spec 002: Waitlist MVP

Status: Shipped
Owner: bilal   Product: Waitlist   Date: 2026-11-29
Ticket: none (direct owner request, 2026-11-29)

> Approved by the owner on 2026-11-29 (first real product, PLAYBOOK §14 Q4). This is the first
> feature taken through the department pipeline end to end.

## Problem

Before a product launches, the owner has no way to capture interested customers or gauge demand.
Prospective customers who hear about the product have nowhere to register interest, and the owner
has no ranked list of early users to invite first. Ad-hoc email collection loses people and order.

## Goal and success measure

A visitor can join the waitlist and get a confirmed position in under one request, and the owner can
see how many people are waiting. **Success:** 100% of valid joins return a stable position and a
referral code; duplicate joins never inflate the count.

## Users and scenarios

- **Prospective customer** hears about the product, submits their email, and immediately sees their
  position and a referral code to share.
- **Returning visitor** re-submits the same email and sees the *same* position (no surprise jump).
- **Referrer** shares their code; when someone joins with it, the referrer's referral count goes up.
- **Owner** checks the total number of people waiting.

## Requirements

1. `POST /waitlist` with `{ "email": "...", "ref": "<optional referral code>" }` adds the email and
   returns `{ position, referralCode, referrals }`. Joining is **idempotent per email**: the same
   email always returns the same position and code and never increments the count.
2. Email is validated; an invalid email returns `400` and is not added.
3. `GET /waitlist/{code}` returns `{ position, referrals }` for that referral code, or `404`. It
   returns **no email or other PII** (codes are not secret in the MVP).
4. A join that includes a valid `ref` increments that referrer's `referrals` by one (self-referral
   and unknown codes are ignored; a duplicate join grants no new referral credit).
5. `GET /waitlist/stats` returns `{ total }` for the owner. It requires an owner key
   (`Authorization: Bearer <key>` or `X-Api-Key: <key>`); unauthenticated in the first MVP cut,
   owner-auth added in the hardening slice.
6. The whole feature sits behind the `Waitlist` feature flag; with the flag off every endpoint
   returns `404` (feature invisible).

Non-goals: accounts/authentication, email verification or sending, moving people up the list by
referrals, an admin UI, and persistence beyond the in-memory store (SQL is a later slice). The
Angular frontend is a later slice; this spec is the backend vertical.

## Acceptance criteria

- Given the flag is on, when I POST a valid new email, then I get `201` with `position = N+1`.
- Given I already joined, when I POST the same email again, then I get the same position and code and
  the total is unchanged.
- Given an invalid email, when I POST it, then I get `400` and the total is unchanged.
- Given a referral code `C`, when someone joins with `ref = C`, then `C`'s `referrals` increases by 1.
- Given an unknown code, when I GET `/waitlist/{code}`, then I get `404`.
- Given the flag is off, when I call any waitlist endpoint, then I get `404`.

## Design notes

- `IWaitlistStore` / `InMemoryWaitlistStore` (thread-safe): join order is the position; a referral
  code is derived deterministically from the position; lookups by email (idempotency) and by code.
- Minimal API endpoints in `Program.cs`, responses via `Results.Content(JsonSerializer…)` (string
  body — runtime-robust under the in-memory TestServer, per `EVALS.md`).
- `EmailValidation` is a light structural check (one `@`, a dotted domain) — not full RFC 5322.
- In-memory store swaps for SQL + the `db/` migrations in a later slice.

## Risks and open questions

- ~~**Enumerable referral codes** (position-derived) are guessable.~~ **Resolved (hardening slice,
  #16):** codes are now opaque, 80-bit random Base32 (`ReferralCode.NewOpaque`), not derived from
  position, so they are not enumerable.
- ~~`GET /waitlist/stats` is unauthenticated in the MVP.~~ **Resolved (hardening slice, #16):** stats
  now requires an owner key (`Authorization: Bearer` / `X-Api-Key`, constant-time compare). Fail
  closed — with no key configured the endpoint returns `404`; a wrong/absent key returns `401`.
- ~~In-memory store resets on restart.~~ **Resolved (SQL slice, #13):** `SqlWaitlistStore` (EF Core)
  persists when a connection string is configured; in-memory remains the default for dev/tests.

## Security and data

- Data touched: email address (personal data — see `data-classification.md`). Stored in memory only;
  never logged (structured logging, no PII). Not exposed through the public status endpoint.
- Access: public join/status (by design); stats is a count only. No secrets involved.

## Rollout and rollback

- Ships behind the `Waitlist` flag (default off). Enable in staging, smoke-test join → status, then
  enable in production (owner **GATE**). Rollback = turn the flag off; the feature disappears (404).

## Test plan

- Unit: email validation; store idempotency, positions, referral credit, code lookup.
- Integration (`WebApplicationFactory`): join → 201 with position; duplicate join idempotent; invalid
  email → 400; status by code → 200/404; referral increments; flag-off → 404; stats total; `/health`.
- Manual (once staging exists): join from the browser, share a code, confirm the count moves.
