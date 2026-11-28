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

## Unattended billing (Phase 2)

- Use API-key billing with hard spend caps, or the provider's programmatic credit pool.
- **Do not run unattended agents on a personal interactive subscription.**
- Re-check current provider terms before Phase 1 and Phase 2; record in an ADR (section 13).

## Owner action

- [ ] Set real monthly caps for dev key, unattended key, and per product.
- [ ] Wire billing alerts (provider dashboard + email/Slack) at 50% / 80%.
