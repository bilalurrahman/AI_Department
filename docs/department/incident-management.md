# Incidents and on-call

Covers PLAYBOOK section 9.6.

## Severity levels

| Sev | Meaning | Response |
|---|---|---|
| **Sev1** | Customers down or data at risk | Page owner immediately |
| **Sev2** | Major feature degraded | Page owner |
| **Sev3** | Minor issue | Next business day |
| **Sev4** | Cosmetic | Backlog |

Map to board labels: Sev1→`priority:p1`, Sev2→`priority:p2`, etc.

## Flow

1. Alert fires → **incident agent** opens an incident ticket and gathers logs/context.
2. Sev1–2 → **page the owner**.
3. The incident agent **may**: gather logs, open tickets, suggest runbook steps.
   It **does not** change production.
4. Owner diagnoses and mitigates (using the relevant runbook).
5. Every Sev1–2 gets a **postmortem within 3 working days**, with an action list added to the backlog.

## Until a second engineer exists

- Define explicitly what can wait until morning and what cannot.
- Default: Sev1 = wake the owner; Sev2 = handle same day; Sev3–4 = next business day.

## Postmortem template

```text
# Postmortem: <incident> (<date>)
Severity: <Sev>   Duration: <start>–<end>   Author: <name>
## Impact
## Timeline
## Root cause
## What went well / what didn't
## Action items (added to backlog)
```
