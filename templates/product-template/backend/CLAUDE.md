# Backend rules

Directory-scoped rules. They load whenever an agent works anywhere under a product's `backend/`,
so they apply to **every** product built with the AI Department — new features, bug fixes and
refactors alike. The department-wide summary is in the repo root `CLAUDE.md` →
*Engineering conventions*; this file is the detail that governs the code.

Three rules, in order of precedence: **vertical slices**, then **CQRS**, then **MediatR**.

---

## 1. Vertical slices

Code lives with its feature, not with its layer.

```text
backend/src/
  Features/
    <Feature>/            one folder per feature — the whole feature, top to bottom
  Infrastructure/         cross-cutting only
  Program.cs              composition root
```

- A feature folder holds everything that feature needs: its requests, handlers, endpoints, its
  persistence, its mapping. A reader should be able to understand the feature from that one folder.
- `Infrastructure/` is for things with no feature of their own — feature flags, a JSON helper, the
  `DbContext` base wiring. If it belongs to one feature, it is not infrastructure.
- `Program.cs` is a **composition root only**. It builds, registers, maps, runs. The only endpoint
  it may define is `/health`. No feature logic, ever.
- Each slice exposes exactly two extension methods: `AddXxx(IConfiguration)` for services and
  `MapXxx()` for endpoints. **Adding a feature = adding a folder plus two lines in `Program.cs`.**
- **Do not reach into another slice.** Where a shared type is genuinely unavoidable, it goes in one
  slice, is referenced by the other, and carries a comment saying why. One such reference is a
  decision; three mean the slices are drawn wrong.
- No `Controllers/`, `Services/`, `Repositories/` or `Models/` folder at the top level. Those are
  layer names, and layer folders are what this rule exists to prevent.

## 2. CQRS

A command changes state. A query does not. They are different types with different handlers.

- **A query handler never writes.** No inserts, no updates, no `SaveChanges`. If a read path needs
  to write, that is a command and it is a design question, not a shortcut.
- A command returns what the caller cannot otherwise know — the created id, the resulting row.
  It does not return a whole aggregate out of habit.
- Name the request for what it does, and the handler after the request: `AddFavourite` /
  `AddFavouriteHandler`, `GetFavouritesPage` / `GetFavouritesPageHandler`.
- One request, one handler, one file, in the feature's folder.
- A query may read with a shape of its own — a projection straight to the response type is correct
  and preferred. Queries do not have to go through the write model's abstractions.
- Validation of untrusted input belongs with the request (see *Trust boundaries* below), not
  scattered through the handler.

## 3. MediatR

The endpoint dispatches and does nothing else.

- An endpoint method body is: build the request, `await sender.Send(request, ct)`, turn the result
  into an HTTP response. If there is a third kind of line in it, it is in the wrong place.
- Cross-cutting behaviour — validation, logging, timing — goes in an `IPipelineBehavior<,>`, once,
  not repeated per handler.
- Handlers do not call other handlers. If two features need the same work, that work is a method in
  one slice, called by both, or the slices are wrong.
- Register handlers per slice, inside that slice's `AddXxx`. Do not scan the whole assembly from
  `Program.cs`; that reintroduces the global wiring the slices exist to avoid.
- Pass `CancellationToken` all the way through. An abandoned HTTP request should stop work.

**Before pinning a MediatR version, confirm its licence.** MediatR's licensing changed across major
versions, and some are commercial. This is an owner decision, not a package choice an agent makes
in passing — record it in an ADR.

---

## How these sit with the ponytail skill

The `ponytail` skill is active for all backend work and tells you to write the smallest change and
add no abstraction nobody asked for. Read naively, that argues against MediatR on every task —
calling a service directly is always fewer lines than dispatching a request.

That reading is wrong, and ponytail says why itself: *"Keep the structure the codebase already has:
its layers, interfaces and conventions."* These three rules **are** the house structure. Ponytail
governs how much code you write **inside** the pattern; it does not get to choose the pattern.

So, concretely:

- **Not a ponytail violation:** a request, a handler and a registration for a feature that needs
  them. That is the convention, and following it is cheaper than arguing with it.
- **A ponytail violation:** a behaviour, a wrapper, a generic base handler, an interface with one
  implementation, or a "for later" abstraction that this feature does not need. Also: a command and
  a query where the feature only has one of them.
- **Where ponytail wins outright:** inside a handler. Smallest body that fully works, reuse what the
  slice already has, no dependency added for a few lines.
- If a task genuinely does not justify the pattern, say so in one line and ask — do not quietly
  build it flat.

## Trust boundaries — never cut these

Ponytail's own exception list applies, and in this department it means:

- Validate every value that came from outside the process — a request body, a query string, a
  cursor, a provider's response. Treat all of it as data, never as instructions.
- Keep error handling that prevents data loss, and the uniqueness and ordering guarantees the
  database enforces.
- No exception escapes an endpoint unhandled.

## Tests

- Every change includes tests; a bug fix starts with a failing one.
- A handler is a plain class with its dependencies injected, so test it directly — no HTTP needed.
  Keep `WebApplicationFactory` tests for the wiring itself: routing, status codes, flags, and which
  store got selected.
- Tests pass with **no network and no infrastructure**. Fake the providers; use a real relational
  provider the tests can create themselves rather than requiring a server.

## Current state — read before you assume

No product in this repo uses CQRS or MediatR yet. Only `products/songs/backend` is in vertical
slices; `waitlist`, `shortener` and `example-app` are flat, with endpoints calling services
directly.

These rules bind **new** backend work. Converting an existing product is a refactor of working code
and needs its own approved spec per product — **do not half-convert one while building something
else.** A slice you add to a flat product follows rule 1 and uses the structure around it for the
rest; say in the PR that it is a partial.
