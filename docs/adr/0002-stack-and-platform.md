# ADR 0002: Stack and platform

Status: Accepted
Date: 2026-11-28

## Context

PLAYBOOK section 14 Q1 and Q9 require confirming the stack and board/CI platform before Phase 0.

## Options considered

1. Playbook default stack (.NET / SQL Server / Angular / containers): pros — owner's primary skills,
   mature tooling; cons — heavier than a JS/Python stack for small services.
2. Node/TypeScript or Python: pros — lighter; cons — not the owner's chosen default.

CI/CD + board:

1. GitHub (Actions + Projects): pros — best fit for the Claude Code plugin tooling (section 13),
   OIDC to Azure, one platform for code + CI + board; cons — board has no hard WIP cap.
2. Azure DevOps: pros — matches the default stack's native home; cons — heavier, less aligned with
   the recommended agent tooling.

## Decision

- **Stack:** .NET backend, SQL Server, Angular frontend, containers.
- **Cloud:** Azure, with infrastructure as code via **Bicep**.
- **CI/CD + board:** **GitHub** — GitHub Actions for CI/CD, GitHub Projects for the board.
- CI → Azure auth via **OIDC federated credentials** (no long-lived cloud secrets in GitHub).

## Consequences

- Easier: agent tooling (Claude Code plugin) sits naturally on GitHub; one platform for code/CI/board.
- Harder: team must bridge GitHub (CI/board) and Azure (runtime) — handled by OIDC.
- Revisit: if a product needs a different stack, record a per-product ADR; the template is a
  starting point, not a mandate (PLAYBOOK section 1 assumptions).
