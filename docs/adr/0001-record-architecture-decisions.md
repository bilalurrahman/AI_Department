# ADR 0001: Record architecture decisions

Status: Accepted
Date: 2026-11-28

## Context

The department depends on one owner plus AI agents with no persistent memory between sessions.
Decisions must be written down so agents and the future senior engineer can rely on them
(PLAYBOOK sections 9.5, 12 "Context drift").

## Options considered

1. ADRs in the repo (`docs/adr`): pros — versioned, reviewable, close to code; cons — discipline needed.
2. Decisions in a wiki/notion: pros — easy editing; cons — drifts from code, not in the knowledge layer.

## Decision

Record every non-trivial decision as an ADR in `docs/adr/NNNN-title.md` using `0000-template.md`.
ADRs are part of the knowledge layer and are read before changing architecture.

## Consequences

- Easier: onboarding, agent context, avoiding re-litigation.
- Harder: requires the habit of writing an ADR per decision.
- Revisit: during the quarterly department review.
