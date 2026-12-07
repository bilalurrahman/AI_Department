# Spec 012: Songs UI — the Spotify shell

Status: Approved
Owner: bilal   Product: songs   Date: 2026-12-03
Ticket: #124 (<https://github.com/bilalurrahman/AI_Department/issues/124>)

> **Approved by the owner in chat on 2026-12-03**, as the third of three items they queued, and
> with two constraints they set themselves: **"Look only, no audio"**, and screenshots shown to the
> owner **before** the pull request is opened.
>
> This is the second restyle of the same page in one day. Spec 010 made it modern and accessible;
> this one makes it look like a specific product. Spec 010's accessibility work is the floor here,
> not a starting point to redo — every requirement it won is restated below as a hard constraint.

## Problem

Spec 010 left the songs page legible, accessible and dark-mode aware, but visually generic: a
centred 40rem column, two white-or-charcoal cards stacked on a flat background, an indigo accent,
and 56px artwork thumbnails sitting beside text that dominates every row. It looks like a competent
internal tool. The owner's ask is that it looks like a music app — which is a different thing, and
the difference is almost entirely layout and hierarchy rather than colour:

- **The artwork is an afterthought.** In a music app the cover is the primary object; here it is a
  3.5rem square at the left of a text row, smaller than the title it sits next to.
- **There is no shell.** Everything is one scrolling column, so the page never establishes "where
  you are". A music app has a persistent frame — a sidebar that names the two places you can be,
  and a search field that stays put while results scroll under it.
- **The search box scrolls away.** It is the primary control of the product and it leaves the
  viewport as soon as there are more than a handful of results.

The cost is the same one spec 010 named: the owner is the only user, but this is the product the
department points at.

## Goal and success measure

The songs page reads as a music app — dark by default, a persistent sidebar, a sticky search bar,
and artwork as the largest object in every row — **on a 375px phone and on a desktop, with all 48
existing songs frontend tests green, the RxJS search pipeline in `app.component.ts` unchanged, and
no audio playback anywhere in the product.**

"Green with all 48 green" is the measure that keeps this a restyle. If a test has to change, the
change has stopped being one.

## Users and scenarios

1. **The owner opens the page on a desktop.** A dark shell: a sidebar on the left naming *Search*
   and *Your Library* with the favourites count, and a main pane whose top bar holds the search
   field. Nothing has been searched yet, so the main pane shows the library with its gradient
   header and whatever is already favourited.
2. **They type "bohemian".** Results appear under the search bar as art-forward rows — the cover is
   the biggest thing in the row — and each row reveals a round green **Add** control on hover and
   on keyboard focus. They click it; the row's control becomes a filled check and the song appears
   in the library below, with the sidebar count going up by one.
3. **They open the same page on a 375px phone.** The sidebar is not there; it has become a compact
   top bar with the brand and the count, and the search field sits under it, still sticky. Rows
   keep their artwork and the Add control is permanently visible, because there is no hover on a
   phone.
4. **A keyboard user tabs through a result row.** The Add control receives a visible focus ring
   even though it is hover-revealed, because it is revealed by focus too — a control that is only
   reachable with a mouse would be a regression against spec 010.

## Requirements

1. **Dark is the default, light is a variant.** The base tokens are the dark palette with no media
   query around them, because the Spotify look *is* the dark one. `prefers-color-scheme: light`
   overrides them with a light set that keeps the same green accent and the same layout. Spec 010
   shipped both themes and this must not quietly drop one.
2. **A persistent shell.** A left sidebar (brand, the two section links, the favourites count) and
   a main pane. Below 56rem the sidebar becomes a top bar; it is never a drawer, a hamburger or an
   overlay — those need state, and state needs tests this spec has no budget for.
3. **The search bar is sticky** at the top of the main pane, as a rounded pill, and keeps its clear
   button.
4. **Artwork leads every row.** The cover is the largest element in a result or favourite row
   (4.5rem desktop, 3.5rem narrow), square, rounded, with the existing `♪` placeholder when there
   is no usable HTTPS artwork URL.
5. **Round green controls.** Add and Remove become circular icon-ish controls at the right of a
   row, revealed on `:hover` **and** `:focus-within`, and permanently visible under
   `(hover: none)`. Their accessible names stay what they are today.
6. **The library gets a header.** A gradient panel naming "Your Library" with the number of songs
   in it — the one piece of decoration that carries information.
7. **No audio.** No `<audio>` element, no `previewUrl` read in the component or the template, no
   play control. `previewUrl` stays in the service interface because the API sends it and `add()`
   forwards it to the backend; nothing in the UI touches it.
8. **Everything spec 010 won is kept**, and each of these has a test already: a visible
   `:focus-visible` ring on every interactive element, the `role="status"` live region, the clear
   button (`button.clear`), `alt=""` on decorative artwork, exactly one `<img>` per artworked row,
   the `.art.placeholder` fallback, and the strings "Load more", "Nothing yet" and "No songs
   matched".

**Non-goals:**

- **Audio playback of any kind.** The owner ruled it out in the same sentence as the ask. It is not
  deferred-with-a-plan; it is out.
- **Switching views.** The sidebar links are in-page anchors to the two sections, which stack in one
  scrolling pane the way a music app's home stacks shelves. Making them mutually exclusive views
  means component state, a route or both, and would break tests that read the whole page's text.
- **A component library, and a design system across the three frontends.** Both were non-goals in
  spec 010 and both still are; `waitlist` and `dashboard` keep their own styles.
- **Playlists, queues, album pages, artist pages, follow, shuffle.** This is a restyle of two lists,
  not a feature.
- **Touching `app.component.ts`'s search pipeline, the service, or the backend.** The only TypeScript
  this spec permits is a `favourites.length` already available to the template.
- **Spotify's actual brand.** Not their logo, not their wordmark, not `#1DB954` lifted as "the
  Spotify green". The accent is our own green, picked for contrast against our own surfaces.

## Acceptance criteria

- Given a desktop viewport, when the page loads, then a sidebar is visible with the brand, both
  section links and the favourites count, and the main pane's search bar stays at the top while the
  page scrolls.
- Given a 375px viewport, when the page loads, then there is no sidebar column, the brand and count
  sit in a top bar, and no horizontal scrollbar appears.
- Given a result row, when the pointer is not over it and nothing in it has focus, then the Add
  control is hidden on a hover-capable device and visible on a device that reports `hover: none`.
- Given a result row, when its Add control receives keyboard focus, then the control is visible and
  shows a focus ring.
- Given a song with no artwork URL, or one whose URL is not absolute HTTPS, when the row renders,
  then `.art.placeholder` is rendered and no `<img>` is.
- Given the whole product, when the source is searched for `previewUrl`, then it appears only in
  `songs.service.ts` (the interface and the `add()` body) and nowhere in the component or template.
- Given the existing suite, when `npm test -- --watch=false` runs, then 48 of 48 pass.

## Design notes

- **Files touched:** `app.component.html` (restructured), `app.component.scss` (rewritten),
  `app.component.ts` (nothing but a `favouritesCount` getter if the template cannot express it).
  No service change, no backend change, no dependency.
- **Tokens.** The token block from spec 010 stays the mechanism — no rule hard-codes a colour — but
  the values and the default theme change, and `--accent` becomes the green. The light override
  lives in one `@media (prefers-color-scheme: light)` block, mirroring spec 010's structure with
  the polarity reversed.
- **Why anchors and not views.** See non-goals. `href="#library"` costs nothing, works without JS,
  and is navigable by screen reader; a view switch costs component state and two tests.
- **Hover-revealed controls are an accessibility trap** and the reason requirement 5 names
  `:focus-within` explicitly. `opacity: 0` leaves a control in the tab order while invisible, which
  is worse than hiding it. The rule pairs the reveal with focus, and `(hover: none)` opts touch
  devices out of the whole mechanism rather than relying on a hover emulation that varies by engine.
- **The gradient is one `linear-gradient`** on the library header, in token colours, and it carries
  the count — decoration that says something. Nothing else animates beyond the existing 120ms
  transitions, and `prefers-reduced-motion` already switches those off globally.

## Risks and open questions

- **This is the second restyle of one page in one day**, and the first one is on `main` under an
  approved spec. If the owner looks at the screenshots and prefers spec 010's lighter look, the
  cost of this spec is the review time, not a migration — nothing else depends on these styles.
  That is why the screenshots come before the PR.
- **"Looks like Spotify" is a taste judgement with no test.** The success measure can only pin the
  mechanical parts (dark default, sidebar present, no audio, 48 tests green). Whether it *reads* as
  a music app is the owner's call on the screenshots, and the spec says so rather than pretending
  the criteria settle it.
- **Dark-by-default is a change of behaviour for a light-preference user**, who gets a light variant
  that is a translation of a dark design rather than a design of its own. Recorded, not solved.
- **A restyle this large touching markup can break tests that read markup.** Seven of the 48 do
  (`button.clear`, `.art.placeholder`, the `<img>` count, four strings). They are listed in
  requirement 8 so they are constraints during the work, not discoveries after it.

## Security and data

No change. No new data is read, stored or sent, and the three boundaries this product defends stay
exactly where they are:

- **Provider strings stay text.** Every title, artist and album is bound with `{{ }}`; nothing in
  this change introduces `innerHTML`, and the XSS test at `app.component.spec.ts` pins it.
- **Artwork still goes through `artwork()`**, so only an absolute HTTPS URL reaches an `img src`.
  Larger artwork is the same URL at a different CSS size — no new fetch, no new origin.
- **`previewUrl` is not read.** Using it would mean streaming third-party media into the page, which
  is a new origin and a new trust boundary. Requirement 7 is as much a security line as a scope one.

Data classification: unchanged — search results are public third-party data, favourites are a
single shared local list (`products/songs/CLAUDE.md`), and neither is touched here.

## Rollout and rollback

No feature flag. The product already ships behind the `Songs` backend flag, and a stylesheet cannot
be half-rolled-out to one user: a flag here would mean shipping both designs and a switch, which is
more code than the change itself.

Rollback is `git revert` of the one PR. Nothing persists, nothing migrates, no API contract moves,
so a revert is complete by construction.

## Test plan

- **Existing, unchanged:** the 48 songs frontend tests, run with `npm test -- --watch=false`. Seven
  of them read markup and are the real gate on this change (requirement 8).
- **New:** none for appearance — a test asserting a colour or a flex direction pins the decision,
  not the behaviour, and would have to be rewritten by the next restyle. One exception is worth it
  if the hover-reveal turns out to need a guard: a test that the Add control is in the document and
  has an accessible name regardless of hover state.
- **Manual, before the PR** (the owner's gate): screenshots at 1280px and 375px, in dark and light,
  with results on screen and with the library empty. Checked by hand in the same pass — tab through
  a result row to confirm the Add control reveals and rings on focus, and confirm no `<audio>`
  element and no network request to a preview URL appears.
