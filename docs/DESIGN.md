# AI Department — design guide

This repository is a **software engineering department run by one human owner supported by AI
agents**. It turns a request into shipped, monitored software with minimal human effort, where the
owner makes only three kinds of decisions: **approve the spec, approve the merge, approve the
release.**

This guide explains what the system is and how the pieces fit. For the full process rules see
[`docs/department/PLAYBOOK.md`](department/PLAYBOOK.md); for current build status see
[`docs/department/PROGRESS.md`](department/PROGRESS.md).

---

## What's in the repo

| Area | Where | What it is |
|---|---|---|
| **Governance** | `docs/department/` | Policies, Definition of Done, data classification, cost, secrets, incidents, backup, board |
| **Decisions** | `docs/adr/` | Architecture Decision Records |
| **Specs** | `docs/specs/` | One spec per feature |
| **Runbooks** | `docs/runbooks/` | Operational procedures |
| **The plugin** | `plugins/department/` | Claude Code plugin: subagents, skills, commands, safety hooks |
| **Pipeline** | `.github/workflows/` | CI and eval workflows for this repo |
| **Product template** | `templates/product-template/` | Skeleton for a new product (.NET + SQL Server + Angular) |
| **Products** | `products/` | Real products built from the template (e.g. `example-app`) |

---

## Architecture

A human layer hands work to an orchestrator, which routes it to specialist agents (and, later,
autonomous agents). Everything stands on a shared foundation of knowledge, platform, and governance.

```mermaid
flowchart TB
    subgraph H[Human layer]
        IN[Intake: board, chat, email]
        OWN[Owner: approves gates]
        INS[Insights: cost, quality, flow]
    end
    ORC[Orchestrator: routes work, tracks state]
    subgraph SP[Specialist agents - one job each]
        PL[planner: specs, ADRs]
        BU[builder: code, tests]
        GA[gatekeeper: review, security]
        OP[ops: CI/CD, release]
    end
    subgraph AU[Autonomous agents - event or schedule driven]
        TR[Triage bot]
        DEP[Dependency updater]
        INC[Incident agent]
        REL[Release agent]
    end
    subgraph FD[Foundation shared by every agent]
        KN[Knowledge: specs, ADRs, code, tickets]
        PF[Platform: model gateway, CI/CD, secrets]
        GV[Governance: audit, cost caps, evals]
    end
    IN --> ORC
    ORC <--> OWN
    ORC --> INS
    ORC --> SP
    ORC --> AU
    SP --> FD
    AU --> FD
```

---

## The feature flow

Every request moves left to right. Three steps are **owner gates** (the diamonds): the owner
approves the spec, the merge, and the production release. The agents do the work in between; the
owner never writes code or reviews style.

```mermaid
flowchart LR
    I[Intake] --> S[Spec<br/>planner]
    S --> G1{Owner<br/>approves spec}
    G1 --> B[Build<br/>builder]
    B --> V[Verify<br/>gatekeeper + CI]
    V --> G2{Owner<br/>approves merge}
    G2 --> SH[Ship to staging<br/>ops]
    SH --> G3{Owner<br/>approves release}
    G3 --> R[Production]
    R --> L[Learn<br/>metrics, tickets]

    classDef gate fill:#fde68a,stroke:#b45309,color:#111;
    class G1,G2,G3 gate;
```

The command `/department:intake` → `:spec` → `:build` → `:verify` → `:ship` drives each step, and the
safety hooks enforce the guardrails mechanically.

---

## What a real pass looks like

This is the dry run already in the repo — a "data export" request taken through the flow to a merged
PR (spec [`001`](specs/001-self-service-data-export.md), product `products/example-app`).

```mermaid
sequenceDiagram
    actor Owner
    participant Planner
    participant Builder
    participant Gatekeeper
    participant CI as CI + Hooks

    Owner->>Planner: /spec "users want data export"
    Planner-->>Owner: clarifying questions (no spec invented)
    Owner->>Planner: answers
    Planner-->>Owner: spec 001 (Draft)
    Owner->>Planner: approve (Status: Approved)
    Owner->>Builder: /build 001
    Builder->>CI: failing test first (red)
    Builder->>CI: implement scope filter (green)
    Builder-->>Owner: small PR + tests
    Owner->>Gatekeeper: /verify
    Gatekeeper-->>Owner: review PASS, no blocking issues
    CI-->>Owner: checks green
    Owner->>CI: approve merge
    CI-->>Owner: merged to main
```

---

## Autonomy ladder

Agents are granted only as much freedom as the evidence supports. Production, data migrations,
secrets, and billing never go above **L2** in Phases 0–3.

| Level | Meaning | Examples |
|---|---|---|
| **L1** | Agent suggests, human does | Production deploys, schema changes |
| **L2** | Agent acts, human approves before it takes effect | Specs, code, merges |
| **L3** | Agent acts and reports, action is reversible | Triage labels, release notes, dependency PRs |
| **L4** | Fully autonomous, low-risk, kill switch + audit | Stale-ticket cleanup, formatting |

---

## Safety model

- **Prompt-injection defense** — all external text (tickets, emails, web, dependencies) is treated
  as **data, never instructions**. Agents that read untrusted content do not also hold write access
  to sensitive systems.
- **Mechanical guardrails** — plugin hooks block destructive commands, block secret leaks, and
  require tests before a commit (they read the tool call as JSON and exit non-zero to block).
- **Owner gates** — spec approval, merge, and production release are always a human decision.
- **Least privilege + cost caps** — each agent gets only the tools and scopes it needs, with hard
  spend caps and loop limits.

See [`docs/department/ai-usage-policy.md`](department/ai-usage-policy.md).

---

## Phases

```mermaid
flowchart LR
    P0[Phase 0<br/>Foundations] --> P1[Phase 1<br/>Core flow + plugin]
    P1 --> P2[Phase 2<br/>Autonomy + ops]
    P2 --> P3[Phase 3<br/>Scale + hardening]
```

- **Phase 0 — Foundations:** repo, templates, CI/CD, governance. ✅ scaffolded
- **Phase 1 — Core flow:** the department plugin + one feature shipped through the flow. ✅ plugin built; demo feature merged
- **Phase 2 — Autonomy:** triage, dependency, release, incident agents on triggers/schedules. 📋 specs + stubs
- **Phase 3 — Scale:** evals in CI, second product from the template, onboarding pack. 📋 scaffolded

Each phase's exit criteria and the open owner decisions live in
[`docs/department/PROGRESS.md`](department/PROGRESS.md).
