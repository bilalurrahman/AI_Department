---
name: release-checklist
description: Run the pre-release checklist — verify Definition of Done, draft release notes from merged PRs, and confirm the production deploy is a manual owner gate. Use before shipping.
argument-hint: "[release tag or range]"
allowed-tools: Read, Grep, Glob, Bash(git log *), Bash(gh pr list *)
---

Prepare the release for: **$ARGUMENTS**

1. Verify the **Definition of Done** (`docs/department/definition-of-done.md`) for each included
   change: spec approved, tests passing & coverage held, CI green, review clean, security clear,
   docs/ADR/runbook updated, feature flag + rollback, staging verified, monitoring in place.
2. Draft **release notes** from merged PRs and their specs (grouped: features / fixes / chores).
3. Confirm staging is deployed and smoke-tested.
4. State clearly that **production deploy is a manual HUMAN GATE** (run the `cd-production`
   workflow with owner approval). Do **not** deploy to production yourself.
5. Output: the DoD checklist result, the release notes draft, and the exact gate step for the owner.
