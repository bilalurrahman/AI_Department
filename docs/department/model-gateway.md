# Model gateway

Covers PLAYBOOK sections 2 (Platform) and the Phase 0 "model access through one gateway" item.

## Principle

All model access goes through **one configuration point** — provider, model, keys, rate caps,
and cost caps in a single place. **Swapping provider must be a config change**, not a code change.

## Shape (documented; not provisioned in Phase 0)

```text
config/model-gateway.yaml   (example — do not put real keys here)
  provider: anthropic
  default_model: claude-opus-4-8          # see claude-api skill for current ids
  keys_from: vault://model/anthropic      # resolved at runtime from the vault
  rate_limit_rpm: <n>
  monthly_cost_cap_usd: <n>               # hard cap; see cost-control.md
  fallback:
    provider: <second provider>           # optional cross-check reviewer (section 6.6)
```

## Rules

- No hard dependency on one UI or auth path (section 12, "Provider policy changes").
- Keys come from the vault, never the repo (`secrets-and-rotation.md`).
- Re-check provider terms before Phase 1 and Phase 2; record in an ADR (section 13).

## Owner action

- [ ] Choose gateway implementation (provider SDK behind a config layer, or a gateway service).
- [ ] Set rate and cost caps.
