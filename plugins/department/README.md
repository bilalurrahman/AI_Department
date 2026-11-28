# department plugin

The Claude Code plugin that runs the AI Department's core flow (PLAYBOOK Phase 1).

## What's inside

- **Subagents** (`agents/`): `planner`, `builder`, `gatekeeper`, `ops`
- **Skills** (`skills/`): `write-spec`, `write-adr`, `review-pr`, `release-checklist`
  → invoked as `/department:write-spec`, etc.
- **Commands** (`commands/`): `/department:intake`, `:spec`, `:build`, `:verify`, `:ship`
- **Hooks** (`hooks/hooks.json`): block secret leaks, block destructive commands, require tests
  before commit (PLAYBOOK Appendix E)

## Install (local)

```bash
claude plugin validate ./plugins/department
claude plugin marketplace add ./          # this repo is a marketplace (.claude-plugin/marketplace.json)
claude plugin install department@ai-department
```

## Notes

- A plugin's root `CLAUDE.md` is **not** loaded by Claude Code — all agent behaviour lives in the
  agent and skill bodies here, and the department rules live in the repo's own `CLAUDE.md`.
- Hooks read the tool call as JSON on stdin and exit `2` to block. They shell out to `bash`; on a
  machine without Git Bash, set `"shell": "powershell"` and port the scripts, or install Git Bash.
- Model aliases (`opus`, `sonnet`) are valid in agent frontmatter.
- Autonomy: these agents operate at **L2** (act, owner approves before it takes effect). Production,
  secrets, migrations, and billing never go above L2 in Phases 0–3.
