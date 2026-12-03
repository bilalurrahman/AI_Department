# Spec 010: Songs UI — a modern, friendlier front end

Status: Approved
Owner: bilal   Product: songs   Date: 2026-12-03
Ticket: #116 (<https://github.com/bilalurrahman/AI_Department/issues/116>)

> **Approved by the owner in chat on 2026-12-03**, together with the ordering: the dashboard label
> fix first, this second, spec 009 (Angular 19 → 20) third.
>
> **The ticket was four words.** Issue #116 is the title *"Make modern UI and user friendlu"* and
> nothing else — no body, no scenarios. The scope below came from the owner answering two intake
> questions on 2026-12-03: the product is `songs`, and the complaint is **both** visual ("it looks
> dated") and behavioural ("it's awkward to use"). Everything else in this spec is this author's
> reading of those four words, and is the part most worth disagreeing with.

## Problem

`products/songs/frontend` works correctly and looks like a prototype. It is 100 lines of markup
and 162 lines of SCSS written to be unobtrusive while the backend was the interesting part: one
flat `#f5f6fb` page, two white cards, no depth, no motion, no dark mode, and a single fixed-width
38rem column that was never designed for a phone.

Two of its shortcomings are not taste:

- **There is no `:focus-visible` style anywhere.** A keyboard user gets only the browser default
  ring, drawn against custom button backgrounds it was never measured for. The product has careful
  screen-reader support — a polite live region, labelled Remove buttons, `alt=""` on decorative
  artwork — and then drops the one affordance a sighted keyboard user depends on.
- **A search cannot be cleared.** Emptying the box is the only way back to the favourites-only
  view, and that means select-all-and-delete. The component already handles an empty term
  correctly (`kind: 'cleared'`); nothing in the UI reaches it in one action.

The cost is small and constant: the owner is the only user today, but this is the product the
department points at when it shows what it builds.

## Goal and success measure

The songs page is legible and usable on a 375px phone and a desktop, in light and dark, and every
interactive control shows a visible focus ring — **with all 46 existing songs frontend tests green
and the RxJS search pipeline in `app.component.ts` unchanged.**

That last clause is the measure that matters. The search pipeline is the most carefully reasoned
code in the product (merged typed/submitted streams, `switchMap` for staleness, de-duplication
after the merge). A redesign that edits it has changed the wrong thing.

## Users and scenarios

1. **The owner, on a phone.** Opens the page, types "bohemian", taps Add on a result. The search
   row does not squeeze the button to three characters wide, and every tap target is at least 44px.
2. **The owner, at night.** The OS is in dark mode. The page is dark, and the contrast of muted
   text against the dark surface is still readable.
3. **A keyboard user.** Tabs from the search box through the result buttons. Every stop is visibly
   ringed, including the ghost and danger buttons whose backgrounds are close to the ring colour.
4. **Anyone who mistyped.** Presses the clear button in the search field; the results disappear and
   the favourites list is all that remains, in one action.

## Requirements

1. **Restyle only.** The change is confined to `app.component.scss`, `app.component.html` and
   `styles.scss`, plus the small additions requirements 4 and 5 need. `songs.service.ts` is not
   touched, and the constructor pipeline in `app.component.ts` is not touched.
2. **Dark mode via `prefers-color-scheme`,** implemented as CSS custom properties on `:host` and
   redefined in one media query. No theme toggle, no stored preference — the OS already knows.
3. **`:focus-visible` on every interactive element** — input, all four button variants, and the
   clear button — with a ring that is visible against each of their backgrounds. Not `:focus`:
   that would ring a mouse click too.
4. **A clear button inside the search field,** shown only when the field is non-empty. It empties
   the term, routes through the existing `onTermChange('')` so the pipeline's `cleared` branch does
   the work, and returns focus to the input. It carries an `aria-label`; it is not a bare ×.
5. **Touch targets of at least 44px** on every button, and a search row that wraps rather than
   crushes the Search button on a narrow screen.
6. **Every existing accessibility affordance survives, verbatim:** the `role="status"
   aria-live="polite"` region and its `.sr-only` class, `role="alert"` on both error paragraphs,
   `[attr.aria-label]` on Remove, `alt=""` plus `aria-hidden` on artwork and its placeholder, and
   the `for`/`id` pairing on the search label. These are listed individually because a restyle is
   exactly the kind of change that loses them by accident.
7. **Any transition respects `prefers-reduced-motion: reduce`.**
8. **No new dependency.** No component library, no CSS framework, no icon package. The clear
   button's glyph is a character, as the artwork placeholder's `♪` already is.

**Non-goals:**

- **A component library** (Angular Material or otherwise). 100 lines of markup does not justify
  one, and adopting it would be a dependency decision needing its own ADR — not a side effect of a
  styling ticket. Deferred, not rejected.
- **A design system shared across the three frontends.** `waitlist` and `dashboard` keep their own
  styles. If the owner wants one look across all of them, that is a bigger spec and an ADR.
- **Any backend change**, any change to the search or favourites API contract, and any change to
  the debounce, paging or idempotency behaviour.
- **A theme toggle** and persisted theme preference.
- **Angular 20.** Spec 009 is approved and unbuilt and deliberately runs *after* this one, at the
  owner's instruction. It changes no templates, so the two do not collide.
- **Rewriting the tests.** See the test plan.

## Acceptance criteria

- Given a 375px viewport, when the page loads, then there is no horizontal scroll and the search
  input and Search button are both fully visible.
- Given the OS is set to dark mode, when the page loads, then the page background is dark and body
  text meets WCAG AA contrast against it.
- Given a keyboard user, when they Tab to any button or the input, then a focus ring is visible
  against that element's own background.
- Given a non-empty search box, when the clear button is pressed, then the term is empty, the
  results list is gone, the favourites list is untouched, and focus is in the search input.
- Given an empty search box, when the page is rendered, then no clear button is present.
- Given `prefers-reduced-motion: reduce`, when any state changes, then no transition animates.
- Given the full suite, when `npm test -- --watch=false` runs, then all 46 tests pass.

## Design notes

- **Tokens on `:host`, overridden in one media query.** Light values are declared once as custom
  properties (`--surface`, `--text`, `--muted`, `--accent`, `--ring`, …) and the dark block
  redefines the same names. No component rule hard-codes a colour, so the dark theme cannot drift
  out of step with the light one — the failure mode of the alternative, which is a parallel set of
  `@media` overrides per rule.
- **The clear button is a sibling of the input inside a relatively-positioned wrapper,** not an
  `<input type="search">` native affordance. The native × is unstyleable, absent in Firefox, and
  does not fire `ngModelChange` consistently; the element keeps `type="search"` for the mobile
  keyboard's Search key, with `appearance: none` on the native control.
- **Clearing goes through the pipeline, not around it.** `clear()` sets `term = ''` and calls
  `onTermChange('')`. The existing `switchMap` returns `{ kind: 'cleared' }` for an empty term,
  which already resets `results` and `searched`. Writing those fields directly would duplicate
  state logic that is currently in exactly one place, and would not cancel a search in flight.
- **Contrast is checked against the dark surface, not assumed.** `--muted` in particular: the
  light theme's `#777` on white is 4.6:1, but the same grey on a dark surface is not.
- **The 56px artwork becomes a token** so it can shrink on narrow screens without touching the
  `width`/`height` attributes on the `img`, which stay at 56 to reserve layout space and avoid
  shift.

## Risks and open questions

- **A restyle silently dropping an accessibility affordance.** This is the main risk and the reason
  requirement 6 enumerates them. Mitigated by the existing tests, several of which assert on
  `role="alert"`, the live region and the Remove label — they will fail if the markup loses them.
- **The clear button is new behaviour, so it needs tests.** Two: clearing empties the results and
  leaves the favourites list alone, and no clear button is rendered while the box is empty. Per
  the repo standard, new non-trivial logic ships with its check.
- **Test count will rise from 46 to 48.** The success measure says "all 46 green"; that means none
  of the existing 46 is edited or deleted, not that no test is added. Stated here so the number
  changing is not read as a regression.
- **Dark mode cannot be verified by the test suite.** Karma runs headless against the default
  scheme. Checking it is a manual step, listed in the test plan.
- **Open:** nothing. The two questions this spec would otherwise have asked — which product, and
  visual or behavioural — were answered by the owner on 2026-12-03 before it was written.

## Security and data

No change. The product's XSS boundary is untouched and is explicitly in scope to preserve:
`artwork()` still filters every URL to absolute HTTPS before it reaches an `img src`, and every
provider string is still bound as text, never `innerHTML` (`products/songs/CLAUDE.md`). A styling
change is a plausible place to reach for `[innerHTML]` to render something richer; this spec does
not, and a review should treat any appearance of it as a defect.

No new data is collected, stored or sent. No new network call. Favourites remain one shared
unauthenticated list on localhost, unchanged.

## Rollout and rollback

The songs feature already ships behind the `Songs` flag; this change adds no flag of its own and
one would gate nothing, because the styling is the page. **Rollback is `git revert` of the single
PR** — the change is confined to the three style/markup files plus the two small additions, with
no migration, no stored state and no API contract to unwind.

Staging is the local container stack per ADR 0007; the manual checks below are run there or
against `ng serve`.

## Test plan

1. **Unchanged:** all 46 existing tests in `app.component.spec.ts`, `search-debounce.spec.ts` and
   `songs.service.spec.ts` pass without being edited. If a test needs editing to pass, the restyle
   has changed behaviour it should not have, and that is a finding rather than a test to fix.
2. **Added:** two tests for the clear button — a non-empty term with results, clear pressed, then
   results empty and `favourites` unchanged; and no clear button rendered for an empty box.
3. **Manual, on `ng serve`:** at 375px and at desktop width; in light and dark via the OS setting;
   tabbing through every control to confirm a visible ring on each; and the clear button returning
   focus to the input.
4. **Contrast:** body text and `--muted` text checked against both surfaces with a contrast
   checker, targeting WCAG AA.
