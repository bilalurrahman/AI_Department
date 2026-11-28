# Definition of Done (feature)

A feature is **done** only when all of these are true:

- [ ] Spec approved, acceptance criteria met and demonstrated
- [ ] Tests added and passing, coverage not reduced
- [ ] CI green (build, tests, lint, dependency scan, secret scan, static analysis)
- [ ] Review done (agent + owner), no open blocking comments
- [ ] Security checks passed, no new high or critical findings
- [ ] Docs, ADR, and runbook updated where relevant
- [ ] Feature flag in place, rollback plan written
- [ ] Deployed to staging and verified
- [ ] Monitoring and alerts exist for the new behaviour
- [ ] Release notes drafted

> This is the authoritative DoD referenced by `CLAUDE.md`, the PR template, and PLAYBOOK section 10.
