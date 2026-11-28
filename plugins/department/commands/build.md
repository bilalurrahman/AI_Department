---
description: Implement an approved spec in small PRs with tests via the builder agent.
argument-hint: "[spec id]"
allowed-tools: Read, Grep, Glob, Edit, Write, Bash
---

Use the **builder** agent to implement spec: **$ARGUMENTS**

- Confirm the spec `Status: Approved` first. If not, **stop and ask** — write no code.
- Small PRs (one concern, under ~400 lines). Tests with the code; bug fixes start with a failing test.
- Risky behaviour behind a feature flag. Follow `CLAUDE.md` and relevant ADRs.
- Never merge, deploy, change secrets, or run shared-DB migrations.
- Stay within the spec; file a new ticket for unrelated work found along the way.

Next step: `/department:verify`.
