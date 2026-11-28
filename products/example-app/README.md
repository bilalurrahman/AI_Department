# example-app

First product created from `templates/product-template`, used to demonstrate the department flow.
Implements spec [`001-self-service-data-export`](../../docs/specs/001-self-service-data-export.md).

## Slice status (small PRs per the builder discipline)

- [x] **Slice 1** — JSON export **scope filter** (a user's export contains only their own records) + unit tests.
- [x] **Slice 2** — `GET /export` HTTP endpoint behind the `SelfServeExport` feature flag + integration tests.
- [x] **Slice 3** — CSV format via `?format=csv` (RFC 4180 escaping) + unit & integration tests.
- [ ] Slice 4 — async job + time-limited blob delivery.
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

- `GET /export` with header `X-User-Id: <id>` → `200` with the caller's own records as JSON.
- `GET /export?format=csv` → `200` `text/csv` (same scope; RFC 4180 quoting). Default is JSON.
- Flag `SelfServeExport` off (default) → `404` (feature invisible). No `X-User-Id` → `401`.
