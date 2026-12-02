# Spec 001: Self-service data export

Status: Approved
Owner: <owner>   Product: example-app   Date: 2026-11-28
Ticket: none (template demonstration spec, no request behind it)
Approved: 2026-11-28 by owner (dry run). Build in small PRs; slice 1 = scoped JSON export behind the flag.

## Problem

Users have no way to get their own data out of the app. Today they file support requests and the
owner exports data manually — slow for users, a recurring time cost for the owner.

## Goal and success measure

A signed-in user can download their own data unaided.
**Success:** ≥90% of data-export support requests are replaced by self-service within one month of launch.

## Users and scenarios

1. A user wants a backup of everything they created before closing their account.
2. A user needs a CSV of their records to work with in a spreadsheet.
3. A privacy-conscious user wants to see exactly what data the app holds about them.

## Requirements

1. Export **all records the requesting user created**, scoped to that user only.
2. Offer **JSON** (full fidelity) and **CSV** (per entity type).
3. Require the user to **re-authenticate** immediately before an export is generated.
4. **Log** every export (who, when, format, row counts) for audit.
5. Generate asynchronously; notify the user when the file is ready; link expires after 24h.

Non-goals:

- Exporting audit/history tables or soft-deleted records.
- Exporting any other user's data or third-party PII.
- Admin/bulk export across users (separate spec if needed).
- Re-import of exported data.

## Acceptance criteria

- Given a signed-in user who re-authenticates, when they request an export, then a job is created
  and they receive a download link for a file containing only their own records.
- Given a chosen format, when the file is generated, then JSON contains all their entities and CSV
  contains one file per entity type.
- Given any export, when it completes, then an audit record (user, timestamp, format, counts) exists.
- Given a download link, when 24h have passed, then the link no longer works.

## Design notes

- Async job (queue + worker) writes to time-limited blob storage; signed URL for download.
- Re-auth via the existing auth flow (step-up), not a new password field.
- Data classification: export is **Confidential** (user's own data); never include Restricted fields
  (secrets, other users' PII). See `docs/department/data-classification.md`.
- Behind a feature flag `SelfServeExport`.
- Candidate ADR: async job + blob storage vs synchronous download — record if the trade-off is real.

## Risks and open questions

- Large accounts could make synchronous export time out → async mitigates (chosen).
- Signed-URL leakage → short expiry + re-auth gate; do not email the file itself.
- CSV flattening of nested data → document the shape per entity.

## Security and data

- Data touched: all entities owned by the requesting user. Classification: Confidential.
- Access rules: user can export only their own data; re-auth required; every export logged.

## Rollout and rollback

- Feature flag `SelfServeExport` off by default; enable in staging, then production behind the gate.
- Rollback: turn the flag off; in-flight jobs finish or expire. No schema rollback needed if the
  audit table is additive.

## Test plan

- Unit: scope filter returns only the user's records; CSV/JSON serializers; link expiry.
- Integration: full request → job → download happy path; re-auth required; audit row written.
- Security: user A cannot export user B's data; expired link rejected.
