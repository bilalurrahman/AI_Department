# Agent traces

Covers the Phase 2 checklist item **"agent traces stored and searchable"**
(PLAYBOOK section 9.3). Tool: [`scripts/traces/traces.py`](../../scripts/traces/traces.py).

## Why this exists

An autonomous agent makes one question urgent: **what did it do, when, and in which repo?**
Claude Code already writes a complete record — every prompt, tool call, command and result — to
`~/.claude/projects/<project>/<session>.jsonl`. For this project that is **44 MB across two
sessions**, which is a record nobody can actually read. Stored but not searchable is not an audit
trail; it is a tape in a drawer.

This indexes those transcripts into local SQLite with full-text search, so a question takes a
second instead of an afternoon.

## Use

```sh
python scripts/traces/traces.py index              # incremental; safe to re-run
python scripts/traces/traces.py search "dependabot"
python scripts/traces/traces.py search "DROP DATABASE" --tool Bash
python scripts/traces/traces.py show a1b08713      # every tool call in one session
python scripts/traces/traces.py stats
```

`index` records how many lines of each transcript it has read, so a re-run parses only what is new
— the second run over a 36 MB transcript added 9 events, not 4 253.

Each result line is `timestamp · session · git branch · tool · matching text`, so a search for a
command answers *which branch was I on when I ran this* without opening anything.

## What it will answer

- *When did the Dependabot flood start, and what did I run next?* — `search "dependabot"`
- *Did anything ever run a destructive command?* — `search "DROP DATABASE" --tool Bash`
- *What did the agent actually do in session X?* — `show X`
- *Which tools dominate the work?* — `stats` (816 `Bash`, 262 `Edit`, 225 `Write` so far)

## Privacy — read this before running it

The index contains **everything typed into these sessions**, including anything pasted.

- **It lives outside the repo:** `~/.config/ai-department/traces.db`, matching where the ponytail
  ledger keeps its CSV. Override with `AI_DEPT_TRACES_DB`. `.gitignore` also blocks `*.db` so a
  misdirected override cannot be committed by accident.
- **Reasoning is excluded by default.** `thinking` blocks are skipped unless you pass
  `--include-thinking`. They are the most useful "why" and the most sensitive thing on offer;
  opting in should be a decision, not a default.
- **Nothing leaves the machine.** There is no network call in the script and no webhook option,
  deliberately — the same stance as ponytail's unset `webhookUrl`.
- Indexed text is truncated to 2 000 characters per event, so a tool result that returned a whole
  file is searchable by its head, not stored twice.

## Limits

- It indexes **Claude Code's** transcripts. The four gated autonomous agents (triage, release,
  incident, stale cleanup) are GitHub Actions and would log to Actions, not here. When they run,
  this needs a second source — marked with a `shortcut:` comment in the script.
- Session granularity, not feature granularity. Same limit as the cost measurement in
  [cost-control.md](cost-control.md): one feature per session is a working discipline, not
  something the tooling can reconstruct.
- A transcript being written to can end mid-line; that line is skipped and picked up next run.
- Full-text search is `fts5` over the event body. It finds strings, not intent.
