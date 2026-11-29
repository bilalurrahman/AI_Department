# Board (GitHub Projects)

A single board drives all work across products.

## Columns

`Intake → Triaged → Spec → Build → Verify → Ship → Done`

| Column | Enters when | Leaves when |
|---|---|---|
| Intake | A request arrives (board, chat, email) | It has a clear problem statement |
| Triaged | Problem stated, labelled, prioritised | An owner approves starting a spec |
| Spec | Planner drafts a one-page spec | **GATE**: owner approves the spec |
| Build | Builder implements in small PRs | PRs opened with tests |
| Verify | Gatekeeper + CI review | **GATE**: owner approves the merge |
| Ship | Ops deploys to staging, drafts release notes | **GATE**: owner approves production release |
| Done | Released and verified | — |

## Labels

- `product:<name>` — which product the item belongs to (required).
- `priority:p1..p4` — see incident severity mapping for p1/p2.
- `work type:feature | bug | chore | spike` — the board field is named **`work type`**, not `type`:
  GitHub reserves `Type` for its built-in issue type, so a project field called `type` is rejected.
- `blocked` — waiting on a gate or external dependency.
- `injection-flag` — untrusted content tried to instruct an agent (raise to owner).

## WIP limit

**Maximum 2 items in flight** (Spec + Build + Verify combined). This protects the owner's
review bandwidth — see PLAYBOOK section 12, "Review bandwidth".

## Setup

**Done — 2026-11-29.** The board is live at
<https://github.com/users/bilalurrahman/projects/1>, configured as below. It is a **user-level**
project on purpose, so it can track issues from every product repo, not just one.

1. A GitHub Project (Board layout) named "AI Department".
2. The columns above as a single-select `Status` field, each option carrying its entry/exit rule.
3. Single-select fields: `product` (department, waitlist, shortener, example-app, songs),
   `work type` (feature, bug, chore, spike), `Priority` (p1–p4).
4. Set a WIP reminder (Projects has no hard WIP cap; enforce via the Monday triage ritual).
