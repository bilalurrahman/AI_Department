# Orchestrator behaviour

Covers PLAYBOOK section 6, deliverable 2. The orchestrator moves one backlog item through the
flow and **stops at every HUMAN GATE**. It is implemented as the `/intake → /spec → /build →
/verify → /ship` commands plus the owner's approvals; there is no always-on autonomous loop in
Phase 1.

## The feature flow

| Step | Driver | Output | Gate |
|---|---|---|---|
| Intake | `/intake` (owner, manual this phase) | Ticket with problem statement | none |
| Spec | `planner` via `/spec` | One-page spec + acceptance criteria + non-goals | **GATE: owner approves spec** |
| Design (if needed) | `planner` | ADR with options + decision | **GATE: owner decides** |
| Build | `builder` via `/build` | Small PRs with tests | none |
| Verify | `gatekeeper` + CI via `/verify` | Review, security findings, coverage check | none |
| Merge | owner | Merged PR | **GATE: owner approves merge** |
| Ship | `ops` via `/ship` | Staging deploy + release notes draft | none |
| Release | owner | Production deploy (manual workflow) | **GATE: owner approves release** |
| Learn | `ops` | Metrics review, new tickets | none |

## Rules

- One item in flight through Spec/Build/Verify at a time (WIP limit 2 — see `board.md`).
- An agent stops and reports rather than guessing when inputs are ambiguous.
- No agent merges, deploys to production, changes secrets, or runs migrations on shared DBs.
- Every gate is an explicit owner action; the orchestrator never self-approves.

## State tracking

- The board (`product:` + Status field) is the source of truth for where an item is.
- Each step updates the ticket and links the spec/PR.
