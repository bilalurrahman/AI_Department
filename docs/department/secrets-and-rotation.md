# Secrets and rotation

Covers PLAYBOOK sections 9.1 and the Phase 0 "secrets in a vault" item.

## Rules

- **Vault only.** No secrets in repos, prompts, logs, or CI definitions.
- Secret scanning runs **in CI** and as a **pre-commit hook** (`scripts/hooks/scan-secrets.sh`).
- CI reads secrets from the platform secret store (GitHub Actions secrets / Azure Key Vault),
  injected at runtime, never written to disk or logs.

## Vault choice (owner action)

- Default: **Azure Key Vault** (matches the Azure cloud assumption), with GitHub Actions secrets
  as the CI-side store that pulls from Key Vault via OIDC (no long-lived cloud creds in GitHub).

## What is stored

| Secret | Store | Rotation |
|---|---|---|
| Model provider API keys | Key Vault | 90 days, or immediately on suspected leak |
| Database connection strings | Key Vault | On credential change; prefer managed identity |
| CI → cloud federation (OIDC) | GitHub OIDC + Azure federated credential | No static secret to rotate |
| Third-party integration tokens | Key Vault, least scope | 90 days |

## Rotation plan

1. Rotate on a 90-day schedule and immediately on any suspected exposure.
2. Automate where possible (Key Vault rotation policies).
3. After rotation, confirm staging still deploys (smoke test) before closing the task.
4. Record each rotation (date, secret, reason) in an ops log.

## Leak response

- Secret scanner fails the build and blocks the commit.
- If a secret reaches a remote: revoke it at the provider **first**, then rotate, then purge history.
