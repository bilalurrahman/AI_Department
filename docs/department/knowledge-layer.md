# Knowledge layer v1

Covers PLAYBOOK section 6, deliverable 3. Every agent queries the **same source of truth**.

## v1 scope (start simple)

Index, as plain files plus code search:

- Specs (`docs/specs`)
- ADRs (`docs/adr`)
- Runbooks (`docs/runbooks`)
- Tickets (exported/synced from the board)
- The codebase (product repos)

## How agents access it

- v1 uses the built-in **Read / Grep / Glob** tools over the repo — no external service required.
- Optionally expose a thin **MCP search server** so every agent (and a second-model reviewer)
  hits one interface. Interface sketch:
  - `search(query, kind?)` → ranked file excerpts (kind ∈ spec|adr|runbook|ticket|code)
  - `get(path)` → full document
- Keep the knowledge **in the repo** so it is versioned and reviewable (section 9.5).

## When to add embeddings / vector store

**Only if evals show plain search misses relevant context.** Record the evidence in an ADR before
adding a vector store (PLAYBOOK section 6, deliverable 3; section 8). Candidate upgrades, in order:
better chunking → reranking → embeddings + vector store.

## Hygiene (section 9.5)

- ADR for every non-trivial decision; runbook for every recurring operation; spec for every feature.
- Monthly cleanup: remove stale docs, fix contradictions.
- If it is not written down, agents and the future senior engineer cannot use it.
