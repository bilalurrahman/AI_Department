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

1. Copy this folder to a new repo; rename `<Product name>`.
2. Fill `CLAUDE.md` (purpose, exact commands).
3. Write the first spec in `docs/specs` (department repo) and get it approved (GATE).
4. Configure GitHub environments `staging` and `production` (production = required reviewers).
5. Set up Azure OIDC federation + Key Vault; add `AZURE_*` and DB connection secrets.
