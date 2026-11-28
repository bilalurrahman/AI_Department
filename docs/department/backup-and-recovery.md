# Backup and disaster recovery

Covers PLAYBOOK section 9.8 and the Phase 0 "tested restore" item.

## Policy

- **Automated backups** for all databases.
- **Restore test each quarter.** Record recovery time (RTO) and recovery point (RPO).
- Infrastructure is reproducible from code (Bicep). Document how to rebuild from scratch.

## Targets (set real values with owner)

| Metric | Target | Last measured |
|---|---|---|
| RPO (max data loss) | ≤ 15 min | TBD |
| RTO (time to restore) | ≤ 1 hour | TBD |

## Restore test procedure (owner action — Phase 0 exit criterion)

1. Provision a scratch database instance.
2. Restore the latest backup into it.
3. Run smoke checks (schema version, row counts, a known query).
4. **Record the restore time** here and in `PROGRESS.md`.
5. Tear down the scratch instance.

> This test cannot run in the Phase 0 scaffold (no live DB). It is an owner action and a
> Phase 0 exit criterion.

## Break-glass (section 9.9)

- Credentials recoverable through a documented break-glass process (sealed, audited).
- The owner is a single point of failure; keep decisions in ADRs and procedures in runbooks.
