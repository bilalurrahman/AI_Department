# Observability

Covers PLAYBOOK sections 9.4 and the Phase 0 "logs, metrics, error tracking" item.

## Application observability (wired into the product template)

- **Structured logging** — JSON logs with correlation ids (backend: Serilog; see template).
- **Metrics** — request rate, latency, error rate (OpenTelemetry → Azure Monitor).
- **Error tracking** — unhandled exceptions captured with context.
- These are **config stubs** in the template; wire to real sinks when the cloud exists.

## Agent observability (section 9.4)

Trace **every agent run**:

- trigger, inputs, tools called, outputs, tokens, cost, duration, result.
- Keep audit logs for every write action (PRs, comments, deployments, config changes).
- Dashboard shows **failures and anomalies**, not just averages.

## Dashboard (Phase 2 deliverable)

Flow, quality, and cost metrics — see PLAYBOOK section 11. Not built in Phase 0.

## Owner action

- [ ] Choose sinks (Azure Monitor / Application Insights assumed).
- [ ] Set alert thresholds for error rate and latency.
