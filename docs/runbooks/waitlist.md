# Runbook: Waitlist is down or misbehaving

Severity: Sev3 (local deployment, no external users yet) · Owner: repository owner
Last tested: 2026-11-30 — smoke test below run against the local stack on `127.0.0.1:8080`

Covers `products/waitlist` on its current deployment target: the local container stack
([ADR 0007](../adr/0007-local-container-stack-is-the-deployment-target.md)). When Azure exists this
runbook needs a second "production" section; it does not have one yet, and nothing here should be
read as describing a cloud deployment.

## When to use

- `http://127.0.0.1:8080/` does not load, or the page loads but joining fails.
- `docker compose ps` shows `web`, `api` or `db` unhealthy or restarting.
- `migrate` exited non-zero, so `api` never started (`service_completed_successfully` gates it).

## Impact

One shared waitlist. If `api` or `db` is down, nobody can join and the owner cannot read stats.
Stored rows are in the `mssql-data` named volume and are **not** lost by a container restart.
Email addresses are PII (`products/waitlist/CLAUDE.md`), so avoid pasting response bodies or
database rows into tickets, chats or PRs.

## Diagnose

Run from `products/waitlist`.

1. **What is up?**

   ```bash
   docker compose ps
   ```

   Expect `db` healthy, `migrate` exited 0, `api` and `web` up.

2. **Is the API alive behind the proxy?**

   ```bash
   curl -s -o /dev/null -w '%{http_code}\n' http://127.0.0.1:8080/health
   ```

   `200` means nginx and `api` are both fine, and the problem is in the browser or the UI build.
   A `502` means nginx is up but `api` is not.

3. **Did migrations run?**

   ```bash
   docker compose logs migrate | tail -30
   ```

   A credentials error here is usually **not** a wrong password: check the password does not
   contain a character the connection string cannot carry. `apply-migrations.sh` takes
   `SQL_PASSWORD` discretely for this reason — see `INV-migrations-password` in `evals/run.sh`.

4. **Is the database reachable and the schema applied?**

   ```bash
   docker compose logs db | tail -30
   ```

   On a restart with an existing volume the user database can still be `RECOVERING`; the migrate
   step waits for it, so a slow first start is expected, not a fault.

5. **Nothing obvious?** `docker compose logs api | tail -50`. Logs are structured JSON on stdout;
   there is no log aggregation and no alerting (ADR 0007).

## Fix or mitigate

Least disruptive first.

1. **Restart just the failing service.** Data is in a volume, so this is safe:

   ```bash
   docker compose restart api        # or web
   ```

2. **Recreate the stack** if ordering or a stale image is suspected:

   ```bash
   docker compose up -d --build
   ```

3. **Turn the feature off** if joining is broken in a way that could store bad data. See
   *Rollback* below — this is the fastest safe move and needs no code change.

4. **Full stop and start**, keeping data:

   ```bash
   docker compose down && docker compose up -d
   ```

   `docker compose down -v` **deletes the database volume and every waitlist row.** Do not use it
   to fix a fault; it is only for deliberately starting clean.

## Rollback

In order of preference. The first option is almost always the right one.

1. **Turn off the feature flag.** Both features are flagged: `FeatureFlags__Waitlist` gates every
   endpoint (they return `404` when off) and `FeatureFlags__WaitlistEmails` gates only the
   confirmation email. Set it in `.env` and `docker compose up -d api`. This needs no deploy, no
   image and no migration, and it is reversible in seconds. Turning `WaitlistEmails` off stops
   sending without touching joining — a provider outage is not a reason to stop taking signups.

2. **Redeploy the previous image.** There is no registry yet, so this means checking out the
   previous commit and rebuilding:

   ```bash
   git checkout <previous-good-sha> -- products/waitlist
   docker compose up -d --build
   ```

   Then revert the checkout. Note this is a local rebuild, not an image rollback — it is slower
   and less exact than a registry tag, which is the first thing to fix when Azure lands.

3. **Migrations do not roll back.** `db/migrations` is forward-only by design: there are no `down`
   scripts, and the app never creates or alters the schema. A bad migration is fixed by writing a
   new forward migration, not by reversing one. Before applying anything new to a database that
   holds rows you care about, back up the volume:

   ```bash
   docker run --rm -v waitlist_mssql-data:/v -v "$PWD":/out alpine \
     tar czf /out/mssql-data-backup.tgz -C /v .
   ```

   A restore from that archive has **not** been tested — it is an open Phase 0 item
   (`GO-LIVE.md` §3), so treat it as untried.

## Verify

Run the smoke test. All of these passed on 2026-11-30 against the local stack:

```bash
B=http://127.0.0.1:8080
curl -s -o /dev/null -w 'health      %{http_code}\n' $B/health          # 200
curl -s -o /dev/null -w 'ui          %{http_code}\n' $B/                # 200
curl -s -X POST $B/waitlist -H 'Content-Type: application/json' \
     -d '{"email":"your-test@example.invalid"}'                         # position + opaque code
curl -s "$B/waitlist/<code-from-above>"                                 # position + referrals
curl -s -o /dev/null -w 'bad email   %{http_code}\n' -X POST $B/waitlist \
     -H 'Content-Type: application/json' -d '{"email":"not-an-email"}'   # 400
curl -s -o /dev/null -w 'bad code    %{http_code}\n' "$B/waitlist/ZZZZZZZZ"   # 404
curl -s -o /dev/null -w 'stats noauth %{http_code}\n' $B/waitlist/stats  # 401
```

Re-posting the same address must return the **same** position and code — joining is idempotent, so
a duplicate is not a new row. Each join writes a permanent row; there is no delete endpoint, so use
an address you are willing to leave in the list.

## Escalate

One owner, no on-call. There is nobody to escalate to and no alerting exists, so a fault is found
by looking. If the cause is not obvious from the five diagnose steps, stop and write it down rather
than guessing at the database.

## Follow-up

- A fault that the smoke test above would not have caught means the smoke test is missing a case —
  add it here.
- A fault caused by something CI could have caught belongs in `evals/run.sh` as an invariant or in
  the product's tests. The `smoke` job in `ci.yml` starts this stack on every PR and drives a
  request through nginx — if a fault would have been caught by starting the stack, that job needs
  the case, not just this runbook.
- Anything that changes how the stack is operated gets an ADR.
