# ADR 0008: Department tooling is exempt from MediatR, not from vertical slices or CQRS

Status: Accepted
Date: 2026-12-02

## Context

The standing engineering conventions (department `CLAUDE.md`, owner decision 2026-11-30) require
**every** new backend to use vertical slices, CQRS, and MediatR as the dispatch mechanism between
an endpoint and its handler. That rule was written for products: things with growing feature sets,
cross-cutting concerns worth a pipeline behaviour, and a long life.

Spec 008 adds `products/dashboard` — a local, read-mostly tool over this repository's own files and
the `gh` CLI. It has roughly six read endpoints and two writes (create a draft, promote a draft).
It has no authentication, no tenancy, no transactions, no authorization rules and no audit trail,
because it runs as the owner on localhost.

The rule said to use MediatR. Applying it unexamined, or skipping it quietly, were both available
and both wrong: the first adds code with nothing in it, the second breaks a standing decision
without a record. The owner was asked at the spec gate and chose the exemption.

MediatR's value is the **pipeline**: one place to put validation, logging, authorization,
transactions and retries so that every request gets them without each handler remembering. The
dashboard has no such cross-cutting behaviour to centralise. What it would get is a `Request`
record plus a `Handler` class per endpoint, a package reference, and an indirection between the
route and the code that answers it.

The counter-argument is real and was weighed: a dashboard built with MediatR would be a working
in-repo reference for the CQRS+MediatR refactor that `waitlist`, `shortener` and `example-app`
still need. It was rejected because a reference built on a tool with no cross-cutting concerns
would demonstrate the boilerplate without demonstrating the point, which is the pipeline.

## Options considered

1. **Follow the rule as written (slices + CQRS + MediatR).** Pros: convention unbroken, nothing to
   remember, serves as a reference implementation for the pending refactor. Cons: a package and two
   types per endpoint carrying no behaviour; a reference that shows the ceremony and not the
   benefit; ~8 endpoints' worth of indirection in a tool one person runs.
2. **Exempt the dashboard entirely (no slices, no CQRS either).** Pros: smallest possible code.
   Cons: throws away the two conventions that cost nothing here. Slices are just folders, and
   separating reads from writes is what makes requirement 1 of spec 008 — derived state, never
   stored state — visible in the code: a query handler that cannot write cannot invent a status.
3. **Exempt the MediatR half only, for department tooling, recorded.** Pros: keeps the conventions
   that pay for themselves, drops the one that does not, and the exemption is written down with its
   boundary. Cons: a second shape to understand in the repo; a judgement call someone must later
   re-make for the next tool.

## Decision

**Option 3.** `products/dashboard` uses vertical slices and CQRS. Endpoints call their handlers
directly. MediatR is not referenced.

The exemption is scoped to **department tooling**: an application whose users are the department
itself, which ships no feature to anyone outside it. It does not extend to any product. The four
existing products' pending CQRS+MediatR refactor is unaffected and still needs its own spec each.

Adopting MediatR here later is a local change — endpoints already dispatch to a single handler per
request — so this decision is cheap to reverse.

## Consequences

**Easier:** the dashboard stays small enough to read in one sitting, with no package added for
ceremony. CQRS still does the work that matters: the query side physically cannot write, which is
how spec 008's "derived state, never stored state" requirement is enforced by the type system
rather than by discipline.

**Harder:** the repository now has two backend shapes, and `products/dashboard/CLAUDE.md` must say
which one it is and why, as `products/songs/CLAUDE.md` already does for its missing CQRS. An agent
reading only the department `CLAUDE.md` would reach for MediatR here; the convention's text must
point at this ADR, or the next agent will "fix" the omission.

**Revisit when:** the dashboard grows authentication, multi-user access, or any cross-cutting
behaviour that more than two handlers need — that is the pipeline MediatR exists for, and its
absence would then be the defect. Also revisit if a second department tool appears, since two
exemptions make this a pattern that belongs in `CLAUDE.md` rather than in an ADR.
