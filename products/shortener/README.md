# shortener

Second product in the AI Department, created from `templates/product-template`. Turns a long URL
into a short code and redirects from the code back to the original URL.

> Backend feature is working and tested; the Angular frontend, DB wiring, and infra are the
> template's stubs (fill in when the product grows).

## Stack

.NET 8 (minimal API), SQL Server (not yet wired — in-memory store for now), Angular (stub),
Azure (Bicep stub), GitHub Actions.

## Build & test

```bash
cd backend/tests && dotnet test
```

## Endpoints

- `POST /links` body `{ "url": "https://…" }` → `201 { code, shortUrl }`. Behind the `LinkShortener`
  flag (off → `404`). Invalid/non-http URL → `400`.
- `GET /l/{code}` → `302` redirect to the original URL, or `404` if unknown.
- `GET /health` → `200`.

## Status

First feature (link shorten + resolve) shipped with 5 tests. Created from the template in one pass;
the onboarding friction and the template fixes it produced are in
[`ONBOARDING-NOTES.md`](ONBOARDING-NOTES.md).
