# Spec 003: Waitlist join confirmation email

Status: Shipped
Owner: bilal   Product: Waitlist   Date: 2026-11-29
Ticket: none (direct owner request, 2026-11-29)

> Approved by the owner on 2026-11-29. Builds on the shipped Waitlist vertical (spec 002, PRs #12–#16).
> **Shipped (no-cloud slice):** `IEmailSender` + logging sender, the `WaitlistConfirmation` composer,
> the new-vs-rejoin store signal ([ADR 0003](../adr/0003-waitlist-join-outcome-signal.md)), and the
> join trigger behind the `WaitlistEmails` flag — all tested. **Still owner-gated:** choosing and
> wiring a real provider + its secret, from-address, and domain/SPF/DKIM (see GO-LIVE.md).
> **GATE:** actually sending mail needs an email provider + an API secret, which is owner-gated
> infra. The behaviour and composition in this spec are fully buildable and testable now behind an
> `IEmailSender` abstraction (a logging/no-op sender is the default); the real provider is wired in a
> later, owner-gated step — the same pattern used for SQL and Azure.

## Problem

When a prospective customer joins the waitlist they get an HTTP response and nothing else. There is
no durable record in their inbox, no reliable way back to their status page, and nowhere to find
their referral link again. A joiner who closes the tab loses their referral code, which costs the
owner referrals and re-engagement — the two things the waitlist exists to create.

## Goal and success measure

Every new joiner receives one confirmation email with their position and a link back to their
status/referral page, shortly after joining.

- **Measure (buildable now):** of successful *new* joins while the feature is enabled, the share that
  trigger exactly one confirmation send = ~100% (asserted in tests with a spy sender).
- **Measure (owner, once a provider exists):** delivery rate of sent confirmations.

## Users and scenarios

- **New joiner** joins with a valid email → receives a confirmation email with their position and a
  referral/status link.
- **Returning joiner** submits the same email again (idempotent rejoin) → receives **no** second
  email (no duplicate spam).
- **Invalid email** → no email, `400` as today.
- **Developer / CI** runs with no provider configured → emails are logged (no-op), nothing is sent,
  and tests stay deterministic and offline.

## Requirements

1. On a successful **new** join (valid email, not an idempotent rejoin), the system sends one
   confirmation email to the joiner containing their **position** and a **referral/status link**
   built from their opaque code.
2. An idempotent rejoin sends **no** email; an invalid email sends **no** email.
3. Email sending is abstracted behind `IEmailSender`. The default is a **logging/no-op** sender
   (dev, CI, and any environment with no provider configured); a real provider sender is selected
   only when its configuration is present.
4. Email is **best-effort and non-blocking**: a send failure (or a throwing sender) never fails the
   join — the endpoint still returns `201`. Failures are logged **without** the email address.
5. The behaviour is gated by a **`WaitlistEmails`** feature flag (default **off**), independent of
   the `Waitlist` flag. With `WaitlistEmails` off, no email is attempted.
6. The joiner's email address is **never written to logs**, and the message body is not logged
   verbatim (PII; see `data-classification.md`).

Non-goals: double opt-in / email verification, HTML template design, unsubscribe/preference
management, a durable outbox with retries/queueing, notifications on later position changes, and
provider-specific features. Choosing and wiring a real provider (and its secret, from address, and
domain/SPF/DKIM setup) is **owner-gated infra**, not part of the buildable slice.

## Acceptance criteria

- Given both flags on and a sender configured, when a new valid email joins, then exactly one
  confirmation email is sent to that address and it contains the position and the referral link.
- Given an email that already joined, when it joins again, then no email is sent.
- Given an invalid email, when it joins, then no email is sent and the response is `400`.
- Given `WaitlistEmails` is off, when a new valid email joins, then no email is attempted and the
  join still returns `201`.
- Given the sender throws, when a new valid email joins, then the join still returns `201` and the
  failure is logged without the address.

## Design notes

- **Abstraction:** `IEmailSender { Task SendAsync(EmailMessage msg, CancellationToken ct); }` with
  `EmailMessage(string To, string Subject, string TextBody)`. Default `LoggingEmailSender` records a
  structured "would send" event with a **masked** recipient (e.g. `a***@example.com`) and sends
  nothing. A real provider sender (SMTP / Azure Communication Services / SendGrid — TBD by the owner)
  is registered only when its config is present; it is out of the buildable slice.
- **Composer:** a pure `WaitlistConfirmation.Build(position, referralCode, baseUrl)` returning the
  `EmailMessage` (subject + plain-text body with the position and the `/?ref=<code>` link). Pure and
  unit-testable; no I/O.
- **New-vs-rejoin signal:** today `IWaitlistStore.Join` returns the entry for both a new row and an
  idempotent rejoin. The endpoint must know which happened so it only emails new joiners — so the
  store contract gains a signal (e.g. `Join` returns `(WaitlistEntry Entry, bool IsNew)`, or a
  `bool TryJoin(..., out WaitlistEntry)`). Both stores (in-memory + SQL) implement it; this is the
  one real design decision and should be recorded in a short **ADR** when built.
- **Trigger:** in the `POST /waitlist` handler, after a successful new join and when `WaitlistEmails`
  is on, build the message and call the sender inside a `try/catch` that logs failures without PII;
  the `201` is returned regardless of send outcome.
- **Link base:** `Waitlist:PublicBaseUrl` from config, falling back to the request origin.

## Risks and open questions

- **Store API change** (new-vs-rejoin signal) touches both stores and their tests — low risk, fully
  covered by unit + integration tests.
- **Email is PII in logs** — mitigated: the address is never logged; only a masked form appears, and
  bodies are not logged verbatim.
- **No outbox/retry** — a transient provider failure drops that one confirmation. Accepted for this
  slice; the join still succeeds. A durable outbox with retries is a later slice.
- **Abuse** — someone could join many addresses to make the service send mail. Mitigated by the flag
  (off by default) and provider-side rate limits; a join rate limit is a later slice.
- **Open (owner):** which provider, and the from-address/domain + SPF/DKIM? (owner-gated — becomes an
  ADR at wiring time.)

## Security and data

- Data touched: the joiner's email address (personal data — `data-classification.md`). When a real
  provider is configured, the address is shared with that provider (a data processor). Never logged;
  never exposed via any public endpoint.
- Secret: the provider API key / SMTP credential is a secret — from Key Vault, never committed, never
  logged (owner-gated).
- Access: no new endpoints; the email is triggered internally on join.

## Rollout and rollback

- Ships behind the **`WaitlistEmails`** flag (default off), independent of `Waitlist`. Dev, CI, and
  staging use the logging sender (nothing sent). Production uses the real provider — enabling it
  needs the provider + secret (owner **GATE**) and then the flag on.
- Rollback = turn `WaitlistEmails` off. Joins keep working exactly as today; no email is sent.

## Test plan

- **Unit:** `WaitlistConfirmation.Build` — subject/body contain the position and the `/?ref=<code>`
  link; `LoggingEmailSender` records a masked event and sends nothing; the recipient-masking helper.
- **Integration (`WebApplicationFactory` with a spy `IEmailSender`):** new join → exactly one send
  with the right recipient, position, and link; rejoin → no send; invalid email → no send + `400`;
  `WaitlistEmails` off → no send, still `201`; sender throws → still `201` and a PII-free failure log.
- **Manual (owner, once a provider + staging exist):** a real confirmation email arrives and its link
  opens the status/referral page.
