# Backup and disaster recovery

Covers PLAYBOOK section 9.8 and the Phase 0 "tested restore" item.

## Policy

- **Automated backups** for all databases.
- **Restore test each quarter.** Record recovery time (RTO) and recovery point (RPO).
- Infrastructure is reproducible from code (Bicep). Document how to rebuild from scratch.

## Targets (set real values with owner)

| Metric | Target | Last measured |
|---|---|---|
| RPO (max data loss) | ≤ 15 min | **not measured — unbounded locally** (see below) |
| RTO (time to restore) | ≤ 1 hour | **1 s** — Waitlist, 4 rows, 2026-12-02 |

**RPO is unbounded on the local stack and that is not a measurement problem.** Nothing schedules a
backup: the only backups that exist are the ones `restore-test.sh` takes while it runs, and it
deletes them when it finishes. Maximum data loss is therefore everything since the operator last
took one by hand. A real RPO needs scheduled backups with retention, which is an Azure item
(`GO-LIVE.md` §2) — do not read the ticked box below as meaning data is safe.

## Restore test (Phase 0 exit criterion — **done 2026-12-02**)

Scripted and repeatable: [`products/waitlist/db/restore-test.sh`](../../products/waitlist/db/restore-test.sh).

```sh
cd products/waitlist && docker compose up -d && ./db/restore-test.sh
```

It takes a `COPY_ONLY` backup of the live database, restores it into `Waitlist_RestoreTest` with
the data files relocated, then asserts the schema version, the row count and a lookup by `Code`
(the query `GET /waitlist/{code}` runs) all survived. It drops the scratch copy and deletes the
backup file on exit, guarded so a mistyped `MSSQL_DB` cannot aim the cleanup at the live database.

**First run, 2026-12-02:** schema `0001_init`, 4 rows, backup 1 s, **restore 1 s, PASS.**

Verified by mutation: with the expected row count changed to a wrong value, both assertions fail and
the script exits 1. A restore test that cannot fail is not a test.

### What this does and does not prove

- **Proves:** the backup is restorable, and the schema and every row survive the round trip.
- **Does not prove:** an in-place recovery of a corrupted database. The live database is never
  dropped — that needs a maintenance window, so it belongs with Azure.
- **The 1 s figure is honest but nearly meaningless as an RTO.** Four rows restore instantly;
  this measures the mechanism, not the duration at any real data size. Re-measure when there is
  real data, and record it here.

## Break-glass (section 9.9)

- Credentials recoverable through a documented break-glass process (sealed, audited).
- The owner is a single point of failure; keep decisions in ADRs and procedures in runbooks.
