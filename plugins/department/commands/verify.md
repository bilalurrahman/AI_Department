---
description: Review a PR via the gatekeeper agent plus CI results. Produces a pass/fail recommendation; owner approves the merge.
argument-hint: "[PR number or branch]"
allowed-tools: Read, Grep, Glob, Bash
---

Use the **gatekeeper** agent and the `review-pr` skill to verify: **$ARGUMENTS**

- Review correctness, security, tests, size/scope, and standards (read-only).
- Summarise CI results (build, tests, lint, dependency scan, secret scan, static analysis).
- Output blocking issues, non-blocking suggestions, and a **pass/fail** recommendation.

**GATE:** the owner decides and approves the merge. Do not merge.
Next step: `/department:ship`.
