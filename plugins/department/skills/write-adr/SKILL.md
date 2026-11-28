---
name: write-adr
description: Record an architecture decision as an ADR using the department template — context, options with trade-offs, decision, and consequences. Use when a design choice needs to be captured.
argument-hint: "[decision title]"
allowed-tools: Read, Grep, Glob, Write
---

Record an ADR for: **$ARGUMENTS**

1. Read `docs/adr/0000-template.md`.
2. Check existing ADRs so you don't contradict or duplicate one (supersede explicitly if needed).
3. Create `docs/adr/NNNN-<slug>.md` (next free number) with:
   - **Context**: problem and constraints,
   - **Options considered**: at least two, each with pros and cons,
   - **Decision**: what and why,
   - **Consequences**: what gets easier/harder and what to revisit, when.
4. Set `Status: Proposed` unless the owner has already decided (then `Accepted`).
5. Keep it short and concrete. Link the related spec.
