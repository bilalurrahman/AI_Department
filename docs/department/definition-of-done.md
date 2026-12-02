# Definition of Done (feature)

A feature is **done** only when all of these are true:

- [ ] Spec approved, acceptance criteria met and demonstrated
- [ ] Tests added and passing, coverage not reduced
- [ ] CI green (build, tests, lint, dependency scan, secret scan, static analysis)
- [ ] Review done (agent + owner), no open blocking comments
- [ ] Security checks passed, no new high or critical findings
- [ ] Docs, ADR, and runbook updated where relevant
- [ ] Feature flag in place, rollback plan written
- [ ] Deployed and verified — see *Deployment target* below
- [ ] Observability exists for the new behaviour — see *Observability* below
- [ ] Release notes drafted

> This is the authoritative DoD referenced by `CLAUDE.md`, the PR template, and PLAYBOOK section 10.

## Deployment target

Until Azure exists, the deployment target is the product's **local container stack**
([ADR 0007](../adr/0007-local-container-stack-is-the-deployment-target.md)). "Deployed and verified"
means `docker compose up` brings the whole stack up from a clean state, migrations apply, and the
new behaviour is exercised **through the stack** — through nginx on the published port, not against
`dotnet run` and not only in tests. Record the verification in the PR.

CI does start each stack on every PR — the `smoke` job brings it up, waits for `/health` and drives
a request through nginx to the API and the database — so the basics are gated rather than asserted.
Deployment itself is still manual: CI deploys nothing, and a smoke test proves the stack runs, not
that your change behaves. Exercise the new behaviour yourself and record it. Azure remains
production and stays owner-gated (`GO-LIVE.md` §2–3).

## Observability

Locally this means what actually exists: Serilog structured JSON on stdout
(`docker compose logs`), compose healthchecks, and `/health`.

**Alerts are deferred to Azure.** There is no local alerting. Tick this line for logs and health
only, and say so — a feature that would need an alert in production should say that in its PR
rather than imply one exists.
