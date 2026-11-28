# example-app

First product created from `templates/product-template`, used to demonstrate the department flow.
Implements spec [`001-self-service-data-export`](../../docs/specs/001-self-service-data-export.md).

## Slice status (small PRs per the builder discipline)

- [x] **Slice 1** — JSON export **scope filter** (a user's export contains only their own records) + unit tests.
- [ ] Slice 2 — HTTP endpoint behind the `SelfServeExport` feature flag.
- [ ] Slice 3 — CSV format (one file per entity).
- [ ] Slice 4 — async job + time-limited blob delivery.
- [ ] Slice 5 — step-up re-auth + audit logging.

## Build & test

```bash
cd backend/tests && dotnet test
```

(The csproj targets net8.0 with RollForward=Major so it also runs on a net10-only dev box.)
