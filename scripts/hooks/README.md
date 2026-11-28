# Safety hook scripts

Starting points referenced by PLAYBOOK Appendix E and `docs/department/secrets-and-rotation.md`.

| Script | Intent |
|---|---|
| `scan-secrets.sh` | Fail if a changed file contains key patterns, tokens, or connection strings. Used as a pre-commit hook and the Phase 1 `PostToolUse` (Edit/Write) hook. |
| `block-destructive.sh` | Block `rm -rf` on dangerous paths, force pushes, production CLI commands, DB drop/truncate. Used as the Phase 1 `PreToolUse` (Bash) hook. |

**Phase 1** wires these into `.claude/settings.json` (hooks) and a git pre-commit hook. Verify the
exact hook schema against current Claude Code docs before wiring — the Appendix E snippet is a
starting point, not a source of truth.

Make them executable: `chmod +x scripts/hooks/*.sh` (and use a Windows-compatible shell or WSL on this machine).
