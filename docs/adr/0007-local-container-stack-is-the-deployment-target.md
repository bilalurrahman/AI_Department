# ADR 0007: the local container stack is the deployment target, Azure is production later

Status: Accepted
Date: 2026-11-30

## Context

The Definition of Done requires *"Deployed to staging and verified"* and *"Monitoring and alerts
exist for the new behaviour."* Both were written assuming a cloud environment, and
`docs/department/GO-LIVE.md` lists an Azure subscription, OIDC federation and a real
`infra/main.bicep` as the owner actions that would provide one.

None of that exists. The consequence was not a missing checkbox but a misreported one: four
products shipped through specs, CI and PRs while two DoD lines stayed permanently unmet, and Phase 1
exit criterion 1 ("one real feature shipped through **every** step") sat at `[~]` with no path to
`[x]`. It read as cloud work pending. In practice it meant the DoD had a clause nothing could
satisfy, so it was quietly skipped on every feature rather than failed on any.

Meanwhile a real deployment target did get built and is in daily use: `docker compose` stacks
(`db` → `migrate` → `api` → `web`) with real SQL Server, forward-only SQL migrations applied by a
container, and nginx serving the Angular build on one origin ([ADR 0005](0005-single-origin-container-proxy.md)).
Both `waitlist` and `songs` run this way, survive `down`/`up` with their data, and are exercised by
the `images` CI job on every PR.

The owner's decision (2026-11-30): **deployment is local for now; Azure is for production, later.**
This ADR records what that means for the DoD, so the gap stops being implicit.

## Options considered

1. **Leave the DoD as written and keep both lines unmet.** Honest, and what was happening. But a
   standard that cannot be met is not a standard — it gets skipped silently, which is how these two
   lines came to be ignored on nine PRs without anyone deciding to ignore them. Rejected.
2. **Delete the two lines until Azure exists.** Simple, and removes the false signal. Also removes
   the only prompt to verify a change actually runs, which is the step that caught a 500 against
   real SQL Server when CI was green. Rejected: the check has earned its place.
3. **Define the local stack as the deployment target and say exactly what that does and does not
   prove.** Keeps both lines meetable and truthful, and leaves one clearly-marked step for Azure
   rather than a vague cloud dependency spread across the DoD. **Chosen.**

## Decision

Until Azure exists, **the local container stack is the deployment target** for the purposes of the
Definition of Done.

- **"Deployed and verified"** means: `docker compose up` brings the product's whole stack up from a
  clean state, migrations apply, and the new behaviour is exercised **through the stack** — through
  nginx on the published port, not against `dotnet run` and not only in tests. The verification is
  recorded in the PR.
- **"Monitoring"** means what is actually available locally: Serilog structured JSON logs on
  stdout (`docker compose logs`), compose healthchecks on the containers that have them, and the
  `/health` endpoint. **Alerts are explicitly deferred to Azure** and marked as such — there is no
  local alerting and pretending otherwise is the failure this ADR exists to stop.
- **Published ports bind `127.0.0.1`.** No product has authentication yet and some store PII, so a
  local deployment is reachable from the host only. Pinned by the `INV-compose-localhost` eval
  invariant.
- **Azure stays production.** `GO-LIVE.md` sections 2 and 3 are unchanged and still owner-gated.
  This ADR narrows the dependency to real production deployment rather than to the DoD as a whole.

### What this deliberately does not claim

- **It is not continuous deployment.** CI builds both images on every PR; nothing deploys them. The
  owner runs one command. GitHub-hosted runners cannot reach a developer machine, so Phase 0's exit
  criterion *"a trivial change goes PR → staging fully through CI with no manual steps"* cannot be
  met by a local target and is reworded rather than ticked.
- **It is not a production-like environment.** One host, no TLS, no identity, no scale, no
  failover, one shared database. A change that works here can still fail in Azure.
- **It did not test the stack automatically.** When this ADR was written no CI job started a
  compose stack, so "deployed and verified" was a human step. **Resolved:** the `smoke` job in
  `ci.yml` now starts each product's stack, waits for `/health`, and drives a request through nginx
  to the API and the database on every PR. "Deployed and verified" is a gate rather than a claim.
  What it still does not prove is anything beyond those few requests.

## Consequences

- Two DoD lines become meetable, so a feature can genuinely reach "done" before Azure. Phase 1 exit
  criterion 1 gets a real path to `[x]`.
- The owner carries a manual step per release. Acceptable at one owner and four products; it is the
  first thing to automate when Azure lands.
- "Verified" was a human claim until the `smoke` job existed, and the gatekeeper review of
  2026-11-30 showed how weak that is: the container slice shipped with self-verification as its
  only record, and a published port bound to every interface for days while three comments in its
  own files said localhost-only. The smoke job closes the first gap;
  `INV-compose-localhost` closes the second.
- **Revisit when:** an Azure subscription exists (then staging moves there and this ADR is
  superseded), a second person needs to deploy, or a product gains authentication and the
  localhost-only constraint can be relaxed.
