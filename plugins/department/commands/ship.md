---
description: Deploy a merged change to staging, draft release notes, and hand the production release to the owner gate. Via the ops agent.
argument-hint: "[release tag or PR]"
allowed-tools: Read, Grep, Glob, Edit, Write, Bash
---

Use the **ops** agent and the `release-checklist` skill to ship: **$ARGUMENTS**

- Confirm merged + CI green.
- Deploy to **staging only**; run the smoke test; report the result.
- Verify the Definition of Done; draft release notes; update affected runbooks.

**GATE:** production deploy is a manual owner action (`cd-production` workflow). Do not deploy to
production. Report the exact gate step for the owner.
