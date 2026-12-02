#!/usr/bin/env python3
"""Agent trace index — PLAYBOOK Phase 2, "agent traces stored and searchable".

Builds a local full-text index over Claude Code session transcripts so the owner can answer, after
the fact, *what did an agent do, when, and in which repo* — the question an autonomous agent makes
urgent and nobody can answer by scrolling 36 MB of JSONL.

    python scripts/traces/traces.py index
    python scripts/traces/traces.py search "dependabot"
    python scripts/traces/traces.py search "DROP DATABASE" --tool Bash
    python scripts/traces/traces.py show <session-id-prefix>
    python scripts/traces/traces.py stats

Privacy, deliberately:
  * The index lives OUTSIDE the repo (~/.config/ai-department/traces.db) and is never committed.
    It contains everything typed into these sessions.
  * `thinking` blocks are skipped unless --include-thinking is passed. They are the agent's
    reasoning, which is the most useful "why" and the most sensitive thing stored.
  * Nothing is uploaded. There is no webhook and no network call in this file, on purpose — the
    same stance as the ponytail ledger.

shortcut: reads Claude Code's own transcript layout, upgrade to a real agent-run log when
autonomous agents emit one (Phase 2 proper).
"""
from __future__ import annotations

import argparse
import json
import os
import sqlite3
import sys
from pathlib import Path

PROJECTS = Path.home() / ".claude" / "projects"
DEFAULT_DB = Path(os.environ.get("AI_DEPT_TRACES_DB", Path.home() / ".config" / "ai-department" / "traces.db"))
# A tool_result can be a whole file; a transcript can be 36 MB. Index a searchable head, not all.
SNIP = 2000


def connect(db: Path) -> sqlite3.Connection:
    db.parent.mkdir(parents=True, exist_ok=True)
    c = sqlite3.connect(db)
    c.executescript(
        """
        CREATE TABLE IF NOT EXISTS events (
          id INTEGER PRIMARY KEY, project TEXT, session TEXT, ts TEXT,
          role TEXT, kind TEXT, tool TEXT, target TEXT, branch TEXT, body TEXT
        );
        CREATE VIRTUAL TABLE IF NOT EXISTS events_fts USING fts5(body, content=events, content_rowid=id);
        -- lines already read per transcript, so re-indexing a 36 MB file is cheap
        CREATE TABLE IF NOT EXISTS sources (path TEXT PRIMARY KEY, lines INTEGER NOT NULL);
        CREATE INDEX IF NOT EXISTS events_session ON events(session);
        """
    )
    return c


def target_of(tool: str, inp: dict) -> str:
    """The one field that says what a tool call acted on."""
    for k in ("command", "file_path", "path", "pattern", "url", "prompt", "skill"):
        v = inp.get(k)
        if isinstance(v, str) and v.strip():
            return v.strip()[:300]
    return ""


def index(db: Path, only_project: str | None, include_thinking: bool) -> None:
    if not PROJECTS.is_dir():
        sys.exit(f"no transcript store at {PROJECTS}")
    con = connect(db)
    added = 0
    for transcript in sorted(PROJECTS.glob("*/*.jsonl")):
        project = transcript.parent.name
        if only_project and only_project not in project:
            continue
        key = str(transcript)
        done = con.execute("SELECT lines FROM sources WHERE path = ?", (key,)).fetchone()
        skip = done[0] if done else 0
        seen = 0
        with transcript.open(encoding="utf-8", errors="replace") as fh:
            for seen, line in enumerate(fh, start=1):
                if seen <= skip:
                    continue
                try:
                    o = json.loads(line)
                except json.JSONDecodeError:
                    continue  # a transcript being written to can end mid-line
                if o.get("type") not in ("user", "assistant"):
                    continue
                msg = o.get("message") or {}
                blocks = msg.get("content")
                if isinstance(blocks, str):
                    blocks = [{"type": "text", "text": blocks}]
                if not isinstance(blocks, list):
                    continue
                for b in blocks:
                    if not isinstance(b, dict):
                        continue
                    kind = b.get("type")
                    if kind == "thinking" and not include_thinking:
                        continue
                    tool = target = ""
                    if kind == "tool_use":
                        tool = b.get("name") or ""
                        target = target_of(tool, b.get("input") or {})
                        body = f"{tool} {target}"
                    elif kind == "tool_result":
                        c = b.get("content")
                        body = c if isinstance(c, str) else json.dumps(c)[:SNIP]
                    else:
                        body = b.get("text") or b.get("thinking") or ""
                    if not body:
                        continue
                    cur = con.execute(
                        "INSERT INTO events(project,session,ts,role,kind,tool,target,branch,body)"
                        " VALUES(?,?,?,?,?,?,?,?,?)",
                        (project, o.get("sessionId", ""), o.get("timestamp", ""), o.get("type"),
                         kind, tool, target, o.get("gitBranch", ""), body[:SNIP]),
                    )
                    con.execute("INSERT INTO events_fts(rowid, body) VALUES(?,?)",
                                (cur.lastrowid, body[:SNIP]))
                    added += 1
        con.execute("INSERT INTO sources(path,lines) VALUES(?,?)"
                    " ON CONFLICT(path) DO UPDATE SET lines=excluded.lines", (key, seen))
        con.commit()
    total = con.execute("SELECT COUNT(*) FROM events").fetchone()[0]
    print(f"indexed {added} new event(s); {total} total in {db}")


def search(db: Path, query: str, tool: str | None, limit: int) -> None:
    con = connect(db)
    sql = ("SELECT e.ts, e.session, e.tool, e.branch, snippet(events_fts,0,'>>','<<','…',12)"
           " FROM events_fts f JOIN events e ON e.id = f.rowid WHERE events_fts MATCH ?")
    args: list = [query]
    if tool:
        sql += " AND e.tool = ?"
        args.append(tool)
    sql += " ORDER BY e.ts DESC LIMIT ?"
    args.append(limit)
    rows = con.execute(sql, args).fetchall()
    if not rows:
        print("no match")
        return
    for ts, session, tl, branch, snip in rows:
        print(f"{ts[:19]:19}  {session[:8]}  {branch or '-':24.24}  {tl or '-':12.12}  "
              f"{' '.join(snip.split())[:110]}")
    print(f"\n{len(rows)} match(es)")


def show(db: Path, prefix: str, limit: int) -> None:
    con = connect(db)
    rows = con.execute(
        "SELECT ts, kind, tool, target FROM events WHERE session LIKE ? AND kind='tool_use'"
        " ORDER BY ts LIMIT ?", (prefix + "%", limit)).fetchall()
    if not rows:
        print(f"no tool calls for session {prefix}*")
        return
    for ts, _kind, tool, target in rows:
        print(f"{ts[:19]:19}  {tool:14.14}  {' '.join(target.split())[:100]}")
    print(f"\n{len(rows)} tool call(s)")


def stats(db: Path) -> None:
    con = connect(db)
    print("sessions:")
    for project, session, n, first, last in con.execute(
        "SELECT project, session, COUNT(*), MIN(ts) AS first, MAX(ts) AS last FROM events"
        " GROUP BY session ORDER BY last DESC LIMIT 20"
    ):
        print(f"  {session[:8]}  {n:6} events  {first[:16]} -> {last[:16]}  {project[:40]}")
    print("\ntop tools:")
    for tool, n in con.execute(
        "SELECT tool, COUNT(*) FROM events WHERE tool <> '' GROUP BY tool ORDER BY 2 DESC LIMIT 12"
    ):
        print(f"  {n:6}  {tool}")


def main() -> None:
    p = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    p.add_argument("--db", type=Path, default=DEFAULT_DB)
    sub = p.add_subparsers(dest="cmd", required=True)
    i = sub.add_parser("index", help="index new transcript lines")
    i.add_argument("--project", help="substring of the project folder name")
    i.add_argument("--include-thinking", action="store_true",
                   help="also index the agent's reasoning blocks (off by default)")
    s = sub.add_parser("search", help="full-text search")
    s.add_argument("query")
    s.add_argument("--tool")
    s.add_argument("--limit", type=int, default=20)
    sh = sub.add_parser("show", help="tool calls for one session")
    sh.add_argument("session")
    sh.add_argument("--limit", type=int, default=200)
    sub.add_parser("stats", help="per-session and per-tool counts")
    a = p.parse_args()
    if a.cmd == "index":
        index(a.db, a.project, a.include_thinking)
    elif a.cmd == "search":
        search(a.db, a.query, a.tool, a.limit)
    elif a.cmd == "show":
        show(a.db, a.session, a.limit)
    else:
        stats(a.db)


if __name__ == "__main__":
    main()
