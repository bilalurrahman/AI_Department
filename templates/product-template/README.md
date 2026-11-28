# <Product name>

Created from `templates/product-template`. A new product in the AI Department.

> This is a **skeleton** (Phase 0 scaffold). Files marked `TODO`/`stub` need real implementation
> when the product and cloud exist.

## Stack

- Backend: .NET 8 (minimal API), SQL Server, containerised
- Frontend: Angular
- CI/CD: GitHub Actions · Cloud: Azure (Bicep) · Secrets: Azure Key Vault

## Layout

```text
backend/    .NET solution (src + tests), feature flags, structured logging
frontend/   Angular app
db/          versioned SQL migrations + apply script
infra/       Bicep (staging + production), stub
.github/     CI + CD (staging auto, production = manual GATE)
```

## Commands

```bash
# backend
cd backend && dotnet restore && dotnet build && dotnet test
# frontend
cd frontend && npm ci && npm run lint && npm run build && npm test
# db
./db/apply-migrations.sh        # needs ConnectionStrings__Default
```

## First steps when creating a real product

1. Copy this folder to a new repo (or `products/<name>/` in the department repo); rename `<Product name>`.
2. Rename the backend project to the product: `App.csproj`/`App.Tests.csproj` → `<Name>.csproj`,
   the `namespace App` in `Program.cs`/`FeatureFlags.cs`, and the `App.Tests` test namespace.
   Then **delete `backend/App.sln`** (it hard-codes the old names) and regenerate it with
   `dotnet new sln && dotnet sln add ...` if you want one — `dotnet test` and CI don't need it.
3. Fill `CLAUDE.md` (purpose, exact commands) and the README.
4. Write the first spec in `docs/specs` (department repo) and get it approved (GATE).
5. Configure GitHub environments `staging` and `production` (production = required reviewers).
6. Set up Azure OIDC federation + Key Vault; add `AZURE_*` and DB connection secrets.

> The csproj files set `RollForward=Major` so tests run on a newer-only .NET runtime, and `/health`
> returns a JSON string (not `Results.Ok(object)`) so it works under the in-memory TestServer.
