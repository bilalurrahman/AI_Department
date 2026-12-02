# Spec 005: Local container deployment (Docker Compose + Kubernetes)

Status: Approved
Owner: bilal   Product: Waitlist   Date: 2026-11-29
Ticket: #21 (<https://github.com/bilalurrahman/AI_Department/issues/21>)

> **Approved by the owner on 2026-11-29.** **PR A (Docker Compose) is shipped:** both Dockerfiles,
> the nginx single-origin proxy ([ADR 0005](../adr/0005-single-origin-container-proxy.md)), the
> compose stack with SQL Server + automatic migrations, `.env.example`, and the CI image-build job.
> **PR B (Kubernetes manifests) is still to do**, which is why this spec is Approved rather than
> Shipped. Owner's open question for PR B: which local Kubernetes flavour to target.
>
> Intake: issue
> [#21](https://github.com/bilalurrahman/AI_Department/issues/21) "Local Docker/k8s deployment".
> Closes the Phase 0/1 exit criterion *"a change goes PR → deployed with no manual steps"* **without
> Azure, a subscription, or any cloud spend** — the owner already runs Docker, SQL Server, and
> Kubernetes locally. No application code changes are required.

## Problem

The Waitlist product is built, tested, and merged, but **nobody can open it in a browser**. The only
deployment path in the repo is Azure Bicep stubs (`products/waitlist/infra/main.bicep`), which needs
an owner-gated subscription, identity, and secrets that do not exist. There are **no Dockerfiles, no
compose file, and no Kubernetes manifests** anywhere in the repo.

The cost: the department's own exit criterion — a change flowing from PR to a running deployment with
no manual steps — has been blocked since Phase 0, so the pipeline has never been proven end to end.
The owner cannot demo the product, cannot click through it against real SQL Server, and cannot verify
that the migrations, the API, and the Angular UI actually work together outside of tests.

## Goal and success measure

One command brings the whole stack up locally — Angular UI, .NET API, and SQL Server with migrations
applied — reachable in a browser.

- **Measure (buildable now):** from a clean checkout, `docker compose up` yields a browser-reachable
  UI at `http://localhost:8080` where a joiner can join the waitlist, get a position and referral
  code, and look their status up again — data persisted in SQL Server, not in memory.
- **Measure (CI):** every PR builds both container images, so a broken image fails the PR.
- **Measure (Kubernetes):** `kubectl apply -k` brings the same stack up on the local cluster with
  readiness/liveness probes passing.

## Users and scenarios

- **Owner, local demo** runs one command and clicks through the real product against real SQL Server.
- **Owner, Kubernetes** applies the manifests to the local cluster and gets the same stack with health
  probes, so the k8s path is proven before any cloud exists.
- **Developer / CI** opens a PR; CI builds both images and fails the PR if either breaks.
- **Developer, net8-free dev box** builds and runs the product even though the host has only a newer
  .NET SDK — the build happens inside the SDK image.

## Requirements

1. A **multi-stage `Dockerfile` for the backend**: build with the .NET 8 SDK image, run on the ASP.NET
   8 runtime image. The final image contains no SDK and no source.
2. A **multi-stage `Dockerfile` for the frontend**: build the Angular production bundle with Node, then
   serve the static output with **nginx**.
3. The frontend's nginx **reverse-proxies the API** (`/waitlist`, `/waitlist/*`, `/health`) to the
   backend container, so the app is served from a **single origin**. The Angular service already uses
   same-origin relative URLs — **no frontend code change, and no CORS configuration.**
4. A **`docker compose` stack** with: `db` (SQL Server 2022 Linux container), a one-shot **`migrate`**
   service that applies `db/migrations/*.sql` via the existing `db/apply-migrations.sh`, `api`, and
   `web`. The UI is reachable on a documented host port (**8080**).
5. **Startup ordering is enforced**: `api` does not serve until SQL Server is healthy and migrations
   have been applied (compose healthcheck + `depends_on` conditions), so first-run is not a race.
6. The API runs against **SQL Server** in this stack (`ConnectionStrings__Default` set), exercising
   `SqlWaitlistStore` — not the in-memory store.
7. **Kubernetes manifests** for the same stack: namespace, Deployment + Service for `api` and `web`,
   SQL Server with a **PersistentVolumeClaim**, a migration **Job**, and an Ingress (or documented
   port-forward). `api` and `web` declare **liveness and readiness probes against `/health`**.
8. **No secrets are committed.** Local values (SQL `sa` password, `Waitlist__StatsApiKey`) come from a
   gitignored `.env`; a committed **`.env.example`** documents every variable with placeholders only.
   Kubernetes reads them from a `Secret` created by a documented `kubectl create secret` command —
   never from a committed manifest.
9. **CI builds both images on every PR** (build only — no registry push, since no registry exists).
10. The product README documents both paths: compose up/down and the Kubernetes apply, including how
    to set the owner key and how to reach the UI.

Non-goals: pushing images to any registry, TLS/HTTPS certificates, Azure or any cloud deploy,
production secret management (Key Vault), horizontal autoscaling, a monitoring/metrics stack,
Helm charts, and multi-replica SQL Server or high availability. Promoting this to a real cloud
environment stays **owner-gated** and is a later spec.

## Acceptance criteria

- Given a clean checkout and a configured `.env`, when the owner runs `docker compose up`, then the UI
  is reachable at `http://localhost:8080`, a join returns a position and referral code, and looking up
  that code returns the same position.
- Given the stack is running, when the owner restarts it (`docker compose down && up`, volume kept),
  then previously joined entries are still present — proving SQL persistence, not in-memory state.
- Given a first-ever run against an empty database, when the stack starts, then migrations apply
  automatically and the API serves successfully without any manual step.
- Given the owner key is set, when the owner calls `/waitlist/stats` through the proxy with that key,
  then stats and the referral leaderboard are returned; without the key the response is `401`.
- Given a PR that breaks either Dockerfile, when CI runs, then the image-build job fails the PR.
- Given the local Kubernetes cluster, when the manifests are applied, then both Deployments reach
  Ready with probes passing and the UI is reachable.
- Given the repository, when it is scanned, then **no real secret value is committed** — only
  `.env.example` placeholders.

## Design notes

- **Single-origin proxy** is the key decision. `waitlist.service.ts` calls relative URLs
  (`/waitlist`), so serving the SPA and proxying the API from the same nginx keeps the browser on one
  origin: no CORS, no environment-specific API base URL, no frontend change. This mirrors how a real
  ingress would front both. Worth a short **ADR**.
- **Backend image:** `mcr.microsoft.com/dotnet/sdk:8.0` → publish → `mcr.microsoft.com/dotnet/aspnet:8.0`.
  Building inside the SDK image means the net8 build does not depend on the host SDK (the dev box is
  net10-only) — a real benefit beyond deployment.
- **Frontend image:** Node build (`npm ci && npm run build -- --configuration production`) → copy the
  browser output into `nginx:alpine` with a small `nginx.conf` doing SPA fallback (`try_files … /index.html`)
  plus the `/waitlist` and `/health` proxy passes to `api`.
- **Migrations:** a one-shot service on `mcr.microsoft.com/mssql-tools18` (provides `sqlcmd`) running
  the existing `db/apply-migrations.sh`, which already records applied versions in `SchemaVersions` and
  skips ones already applied — so it is safe to re-run on every `up`.
- **Ordering:** `db` gets a `healthcheck` (sqlcmd probe); `migrate` uses
  `depends_on: db: condition: service_healthy`; `api` uses
  `depends_on: migrate: condition: service_completed_successfully`.
- **Config:** the API reads `ConnectionStrings__Default`, `FeatureFlags__Waitlist`,
  `Waitlist__StatsApiKey`, and `Waitlist__PublicBaseUrl` from the environment, so no appsettings change
  is needed — the existing configuration binding already covers it.
- **Kubernetes:** plain manifests under `k8s/` with a `kustomization.yaml` (no Helm — fewer moving
  parts, and `kubectl apply -k` is one command). SQL Server as a single-replica Deployment with a PVC;
  explicitly documented as **local-development only, not an HA database**.
- **Suggested layout:** `products/waitlist/backend/Dockerfile`,
  `products/waitlist/frontend/Dockerfile`, `products/waitlist/frontend/nginx.conf`,
  `products/waitlist/docker-compose.yml`, `products/waitlist/.env.example`,
  `products/waitlist/k8s/*.yaml`.
- **Build in two PRs** to respect the ~400-line limit and keep one concern per PR:
  - **PR A — Compose:** both Dockerfiles, nginx.conf, docker-compose.yml, `.env.example`, the CI
    image-build job, README, ADR. Delivers a browser-reachable stack.
  - **PR B — Kubernetes:** `k8s/` manifests + kustomization, secret-creation docs, README section.

## Risks and open questions

- **SQL Server container is heavy** (~2 GB RAM, requires `ACCEPT_EULA=Y` and a strong `sa` password).
  Mitigation: documented in the README with the memory requirement stated up front; the owner already
  runs SQL locally so the constraint is known.
- **Secret leakage** is the main risk of adding env files. Mitigation: `.env` is gitignored, only
  `.env.example` with placeholders is committed, k8s Secrets are created by command and never
  committed, and the repo's gitleaks job gates every PR.
- **First-run races** (API starting before the schema exists). Mitigation: explicit healthcheck +
  `service_completed_successfully` ordering, covered by an acceptance criterion.
- **CI cost/time** for building two images on every PR. Mitigation: build-only (no push) with layer
  caching; the frontend image build overlaps work the existing `frontend` job already does.
- **Local Kubernetes flavour varies** (Docker Desktop / minikube / kind) — ingress differs. Mitigation:
  manifests target plain Services + an optional Ingress, with `kubectl port-forward` documented as the
  universal fallback.
- **Not a production deployment.** This proves the pipeline locally; it does **not** replace the
  owner-gated cloud environment, and the manifests are explicitly labelled local-only.
- **Known false positive in the department's own `scan-secrets` hook.** Its `Server=.*Password=`
  pattern matches the compose file's `ConnectionStrings__Default`, even though the value is a
  `${MSSQL_SA_PASSWORD}` variable reference and provably not a secret. Verified: the hook exits 2 on
  `docker-compose.yml`. This blocks an *agent* from editing that file (it does not affect CI, commits,
  or humans). The hook was deliberately **not** weakened in this slice — narrowing it to ignore
  `${VAR}` placeholders while still catching literal passwords is a **precision improvement to a
  safety control and therefore owner-gated**, and a separate concern from this spec. Tracked as a
  follow-up.
- **Open (owner):** which local Kubernetes flavour to target first for the documented path?

## Security and data

- Data touched: real joiner emails land in a **local** SQL Server (personal data —
  `data-classification.md`). This is a development database on the owner's machine; it must not be
  seeded with real customer data.
- Secrets: the SQL `sa` password and `Waitlist__StatsApiKey` are secrets. Never committed — gitignored
  `.env` locally, `kubectl`-created `Secret` in Kubernetes, Key Vault when a cloud environment exists
  (owner-gated). Never logged.
- Access: no new application endpoints and no new public surface. The owner stats/leaderboard route
  stays owner-key gated and fails closed exactly as today.
- The containers expose only the documented ports; SQL Server is reachable **only** on the internal
  compose/cluster network, never published to the host by default.

## Rollout and rollback

- Purely additive: new container/manifest files plus one CI job. **No application code changes**, so
  the existing in-memory local workflow (`dotnet run`) keeps working untouched.
- The feature flags still gate behaviour (`FeatureFlags__Waitlist` must be on in the compose env for
  the UI to function).
- Rollback: `docker compose down` / `kubectl delete -k`, or revert the PR. Nothing in the running
  product depends on these files.

## Test plan

> **Verified end to end on 2026-11-29** against real Docker: UI served at `http://localhost:8080`,
> join → position 1 + opaque code, case-insensitive rejoin idempotent, referral credited, stats
> `401` without the owner key and `200` with it (leaderboard present, **no email in the payload**),
> and **data survived a full `down`/`up`** (`total: 2` and the referral code still resolving after
> restart) — proving real SQL persistence. Two defects were found and fixed in the process: the
> `mssql-tools18:latest` image does not exist (migrations now reuse the SQL Server image, which
> already ships `sqlcmd`), and the db healthcheck only proves *master* is up, so on a restart the
> user database could still be RECOVERING and migrations failed — `migrate` now waits for the target
> database to be connectable. CI gained an image-existence check, since `compose config` validates
> syntax only and never resolves image references.

- **CI (automated):** both images build on every PR, and every referenced image is checked to exist;
  a broken Dockerfile or image reference fails the job. Existing `dotnet`, `frontend`, `checks`, and
  `golden-tasks` jobs continue to gate as today.
- **Manual (owner, scripted in the README) — the real verification for this spec:**
  1. `docker compose up` → UI reachable at `http://localhost:8080`.
  2. Join with an email → position `1` + a referral code returned.
  3. Look up that code → same position.
  4. `docker compose down && docker compose up` (volume kept) → the entry is still there.
  5. Call `/waitlist/stats` with the owner key → `200` with the leaderboard; without it → `401`.
  6. `kubectl apply -k` → both Deployments Ready, probes passing, UI reachable.
- **Secret scan:** the existing gitleaks job must pass, proving no real credential was committed.
- No new unit tests: this slice adds no application code. The product's 75 backend + 10 frontend tests
  continue to gate every PR unchanged.
