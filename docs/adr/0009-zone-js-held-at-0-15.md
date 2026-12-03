# ADR 0009: zone.js is held at 0.15 by version range, because semver cannot express it

Status: Accepted
Date: 2026-12-03

## Context

Dependabot PR #93 bundled four npm updates for the three frontends: `typescript` 5.9.3,
`zone.js` 0.16.3, `jasmine-core` 5.13 and `karma-jasmine-html-reporter` 2.3. It could not be
merged. Two of its four bumps were incompatible with Angular 19, and after spec 009 takes the
frontends to Angular 20, one of them still is:

| Package | Angular 19 allows | Angular 20 allows | Angular 21 allows |
| --- | --- | --- | --- |
| `typescript` | `>=5.5 <5.9` | `>=5.8 <6.0` | — |
| `zone.js` | `~0.15.0` | `~0.15.0` | `~0.15.0 \|\| ~0.16.0` |

So the TypeScript half of #93 is unblocked by Angular 20 and the `zone.js` half is not. `zone.js`
0.16 needs Angular **21**, which is a second framework migration and has no spec.

The repository already has a guard meant to stop exactly this — a framework migration arriving as
a dependency PR:

```yaml
- dependency-name: "*"
  update-types: ["version-update:semver-major"]
```

**It did not fire, and it was not misconfigured.** Under semver, a `0.x` release treats the
leading zero as the major version, so `0.15.0` to `0.16.3` is a **minor** bump. Dependabot
classified it correctly and the rule let it through, correctly. The rule says "no framework
migrations by accident"; semver's answer for a `0.x` package is that this is not a major. Both are
right, and the gap between them is where #93 came from.

This is not a `zone.js` quirk. Every `0.x` dependency in this repository is outside that guard,
and a `0.x` package tightly coupled to a framework — which `zone.js` is, by construction — can
break compatibility on any minor.

## Options considered

1. **Take Angular 21 instead of 20, so `zone.js` 0.16 is allowed.** Pros: #93 merges whole; no
   hold to remember or remove. Cons: two framework majors in one step, with the Angular 20 step
   unverified underneath it; and Angular 21 drops further toward zoneless, so the step is larger
   than it looks. Rejected by the owner on 2026-12-03 in favour of staying on 20.
2. **Widen the existing guard to catch `0.x` minors generally** (`update-types` plus a rule for
   every `0.x` dependency). Pros: closes the class of problem, not the instance. Cons: no such
   rule exists in Dependabot's schema — it would have to be one hand-written `versions:` entry per
   `0.x` package, maintained by hand, and wrong the moment a new one is added. The breadth is an
   illusion.
3. **Hold `zone.js` by version range** (chosen). One explicit entry for the one package where the
   coupling is known to bite.
4. **Do nothing and close #93 each time it reappears.** Rejected: Dependabot reopens weekly, and a
   PR that must always be closed trains whoever is on review to close PRs without reading them.

## Decision

Hold `zone.js` by **version range**, in `.github/dependabot.yml`:

```yaml
- dependency-name: "zone.js"
  versions: [">=0.16.0"]
```

Not by `update-types`. An `update-types` entry would be classified as a minor and ignored, which
is the bug this records.

The entry carries a comment naming the reason and the removal trigger. **It is removed when an
approved spec takes this repository to Angular 21, and not before.**

## Consequences

- `zone.js` stays on `0.15.x` and Dependabot stops proposing 0.16. Patch updates within 0.15 —
  where a security fix would arrive — still come through.
- The repository now carries a hand-maintained hold. If Angular 21 lands and nobody removes it,
  the hold silently blocks a bump that has become safe. The comment and this ADR are the only
  things preventing that; there is no automated check, and adding one would cost more than it
  saves for a single entry.
- Options 2's reasoning stands as a known limitation: **every other `0.x` dependency in this
  repository can still take a framework-breaking minor through the major guard.** Today that is
  theoretical — `zone.js` is the only `0.x` package with this coupling — and it is written down
  here so the next instance is recognised rather than rediscovered.
- #93 itself is closed rather than forced. Spec 009 takes its TypeScript, jasmine-core and
  karma-jasmine-html-reporter bumps directly; the next weekly Dependabot run opens a clean PR for
  whatever remains.

## Links

- Spec 009 — [`docs/specs/009-angular-20-upgrade.md`](../specs/009-angular-20-upgrade.md)
- [ADR 0002](0002-stack-and-platform.md) — chooses the stack and names no versions, which is why
  the "pinned by ADR 0002 (.NET 8, Angular 19)" comments in `dependabot.yml` were wrong and were
  corrected by spec 009.
- Dependabot PR #93 — <https://github.com/bilalurrahman/AI_Department/pull/93>
