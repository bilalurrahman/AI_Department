---
description: Draft a spec (and ADR if needed) from a ticket via the planner agent. Stops at the owner approval gate.
argument-hint: "[ticket id or description]"
allowed-tools: Read, Grep, Glob, Write
---

Use the **planner** agent and the `write-spec` skill to draft a spec for: **$ARGUMENTS**

- Follow `docs/specs/000-template.md`.
- Ask clarifying questions if anything essential is unclear — do not invent requirements.
- If a real design decision exists, also draft an ADR (`write-adr`).
- Leave the spec `Status: Draft`.

**GATE:** stop and ask the owner to approve the spec (set `Status: Approved`) before `/department:build`.
