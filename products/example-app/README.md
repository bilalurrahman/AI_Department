# example-app

First product created from `templates/product-template`, used to demonstrate the department flow.
Implements spec [`001-self-service-data-export`](../../docs/specs/001-self-service-data-export.md).

## Slice status (small PRs per the builder discipline)

- [x] **Slice 1** — JSON export **scope filter** (a user's export contains only their own records) + unit tests.
- [x] **Slice 2** — `GET /export` HTTP endpoint behind the `SelfServeExport` feature flag + integration tests.
- [x] **Slice 3** — CSV format via `?format=csv` (RFC 4180 escaping) + unit & integration tests.
- [x] **Slice 4** — async job + time-limited (24h) blob delivery (in-memory simulation) + tests.
- [ ] Slice 5 — step-up re-auth (replaces the `X-User-Id` header) + audit logging.

## Layout

```text
backend/
  src/     Export library (scope filter, serialization)
  Api/     ASP.NET minimal API (GET /health, GET /export behind the flag)
  tests/   xUnit unit + WebApplicationFactory integration tests
```

## Build & test

```bash
cd backend/tests && dotnet test
```

(The test csproj targets net8.0 with RollForward=Major so it also runs on a net10-only dev box.)

### The endpoint

Synchronous (slices 2–3):

- `GET /export` with header `X-User-Id: <id>` → `200` with the caller's own records as JSON.
- `GET /export?format=csv` → `200` `text/csv` (same scope; RFC 4180 quoting). Default is JSON.

Asynchronous (slice 4 — the spec's model):

- `POST /export[?format=csv]` → `202` with `{ jobId, status }` and a `Location` header.
- `GET /export/jobs/{id}` → `{ status, downloadUrl }` (`downloadUrl` set once `Ready`).
- `GET /export/download/{token}` → the file; `410 Gone` once the 24h link has expired.

All paths share the same gates: flag off (default) → `404`; no `X-User-Id` → `401`.

> The async flow is an **in-memory simulation** — a real deployment uses a queue + background worker
> writing to Azure Blob Storage with a time-limited signed URL. Expiry is clock-injected and tested.
