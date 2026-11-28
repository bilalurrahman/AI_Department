# example-app

First product created from `templates/product-template`, used to demonstrate the department flow.
Implements spec [`001-self-service-data-export`](../../docs/specs/001-self-service-data-export.md).

## Slice status (small PRs per the builder discipline)

- [x] **Slice 1** — JSON export **scope filter** (a user's export contains only their own records) + unit tests.
- [x] **Slice 2** — `GET /export` HTTP endpoint behind the `SelfServeExport` feature flag + integration tests.
- [x] **Slice 3** — CSV format via `?format=csv` (RFC 4180 escaping) + unit & integration tests.
- [x] **Slice 4** — async job + time-limited (24h) blob delivery (in-memory simulation) + tests.
- [x] **Slice 5** — step-up re-auth (replaces `X-User-Id`) + audit logging + tests. **Spec 001 complete.**

## Layout

```text
backend/
  src/     Export library (scope filter, serialization, step-up tokens, blob store, audit log)
  Api/     ASP.NET minimal API (auth/step-up, export endpoints, credentials stub)
  tests/   xUnit unit + WebApplicationFactory integration tests (20 tests)
```

## Build & test

```bash
cd backend/tests && dotnet test
```

(The test csproj targets net8.0 with RollForward=Major so it also runs on a net10-only dev box.)

### The endpoints

Authentication (slice 5): the caller re-authenticates to get a short-lived **step-up token**; the
export endpoints derive the user id from that token, so it cannot be spoofed.

- `POST /auth/step-up` body `{ "userId", "password" }` → `200 { token, expiresInSeconds }` (5 min);
  bad credentials → `401`. Then send `Authorization: StepUp <token>` on export calls.

Synchronous (slices 2–3):

- `GET /export` → `200` with the token owner's records as JSON.
- `GET /export?format=csv` → `200` `text/csv` (RFC 4180 quoting). Default is JSON.

Asynchronous (slice 4 — the spec's model):

- `POST /export[?format=csv]` → `202` with `{ jobId, status }` and a `Location` header.
- `GET /export/jobs/{id}` → `{ status, downloadUrl }` (`downloadUrl` set once `Ready`).
- `GET /export/download/{token}` → the file; `410 Gone` once the 24h link has expired.

Shared gates: flag off (default) → `404`; missing/invalid/expired step-up token → `401`. Every
step-up and export is written to an audit log (who, when, format, row count).

> **Simulations:** the async flow (queue + worker + blob + signed URL), the step-up token store, and
> the credential check are in-memory. A real deployment uses Azure Blob Storage and an identity
> provider (OIDC step-up); **`SelfServeExport` must stay off until that IdP wiring replaces the
> seeded credential stub.** Expiry (download links and step-up tokens) is clock-injected and tested.
