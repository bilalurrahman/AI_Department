# Metrics dashboard (Phase 2)

Covers PLAYBOOK section 7 (dashboard) and section 11 (metrics). Shows **failures and anomalies**,
not just averages (section 9.4).

## Panels

- **Flow** — lead time (request → prod), PR cycle time, WIP (cap 2), throughput.
- **Quality** — change failure rate, defects escaped, rework rate, test coverage.
- **Agents** — acceptance rate of agent output, owner override rate, eval pass rate.
- **Cost** — cost per feature, cost per agent, monthly spend vs cap (alert lines at 50% / 80%).
- **Reliability** — incident count, time to recover, backup restore time.

## Sources

- Flow/quality: GitHub (PRs, deployments, Actions) + the board.
- Agents/cost: agent traces (section 9.4) — one record per run with tokens + cost.
- Reliability: incident tickets + backup job results.

## Build (owner action)

- [ ] Choose a surface (Grafana / a simple static report generated in CI / provider dashboards).
- [ ] Emit agent traces to a store the dashboard can query.
- [ ] Wire cost alerts to the same place as the billing caps.

> Not built in Phase 0/1. Agent-trace schema is defined in `observability.md`.
