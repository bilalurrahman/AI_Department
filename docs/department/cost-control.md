# Cost control

Covers PLAYBOOK section 9.3. **Budgets are placeholders — set real numbers (section 14, Q6).**

## Caps

- Budget per **agent**, per **product**, per **month**.
- **Hard monthly cap per provider key.** When hit, the key stops; it does not degrade silently.
- Alerts at **50%** and **80%** of each cap.

| Scope | Placeholder cap / month | Alert 50% | Alert 80% | Hard stop |
|---|---|---|---|---|
| Provider key — interactive (dev) | $TBD | ✓ | ✓ | ✓ |
| Provider key — unattended agents | $TBD | ✓ | ✓ | ✓ |
| Per product | $TBD | ✓ | ✓ | — |

## Per-run safety

- **Loop and retry limits on every agent run.** A run exceeding its limit stops and alerts.
- Per-task cost tracked in traces (section 9.4). Review the **top 10 most expensive tasks** monthly.

## Cost per feature — what this department measures

**Owner decision, 2026-11-30: cost per feature is tracked in agent minutes and turns, not in
currency.** This closes PLAYBOOK Phase 1 exit criterion 3.

**Source.** The `ponytail` plugin writes one row per session to
`~/.config/ponytail/band/<project>.csv`, including `turns` and `agent_minutes`. It is local; nothing
leaves the machine (its `webhookUrl` is deliberately unset).

**Why not currency.** The same file has a `cost_usd` column. **Ignore it**, for three reasons:

1. It prices tokens at pay-per-use API list rates. This account is on a flat **Pro** plan with
   extra usage **disabled** and `$0.00` spent, so nobody is billed that figure.
2. It prices cache reads as fresh input. Most tokens in a long session are the same context re-read
   each turn at roughly a tenth the cost, so the number is inflated well beyond the plan mismatch.
3. A figure nobody is charged is worse than no figure: it invites budget decisions on a
   counterfactual.

Agent minutes and turns have none of those problems. They are plan-independent, they are what the
work actually consumed, and they are comparable across features and over time. Currency becomes
meaningful when there is provider billing to read — Azure plus pay-per-use — and this section is
the thing to revisit then.

### First measurement, 2026-11-30

| | |
|---|---|
| Session | 30 turns, 67.8 agent minutes |
| Shipped in it | 9 merged PRs (#38–#42, #59, #78, #90, #91) across two products plus governance |
| Per merged PR | ≈ 3.3 turns, ≈ 7.5 agent minutes |

**Limit, stated plainly.** The ledger row is per *session*, so per-PR is the finest grain available
today, and this session mixed two products with governance work. Getting a true per-*feature* figure
needs one feature per session — a working discipline, not a measurement fix. The repo's existing
rule (small PRs, one concern) already points the same way.

**Review monthly** alongside the top-10 expensive tasks below: a feature costing several times the
per-PR average is worth asking about, whether that is scope, rework, or a spec that was unclear.

## Unattended billing (Phase 2)

- Use API-key billing with hard spend caps, or the provider's programmatic credit pool.
- **Do not run unattended agents on a personal interactive subscription.**
- Re-check current provider terms before Phase 1 and Phase 2; record in an ADR (section 13).

## Owner action

- [ ] Set real monthly caps for dev key, unattended key, and per product.
- [ ] Wire billing alerts (provider dashboard + email/Slack) at 50% / 80%.
