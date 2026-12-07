# Spec 013: Songs plays a track's 30-second preview

Status: Approved
Owner: bilalurrahman   Product: songs   Date: 2026-12-07
Ticket: #126 (<https://github.com/bilalurrahman/AI_Department/issues/126>)

## Problem

The owner — the only user of songs, which has no identity yet — decides what to favourite from a
title, an artist, an album and a 100px artwork thumbnail. There is no way to hear the track, so the
list accumulates guesses and correcting one means remove-then-search-again.

The preview is already there and thrown away. `ITunesMapping` maps Apple's `previewUrl`, the
favourites endpoint persists it, and `songs.service.ts` declares and forwards it. The only thing
missing is a player: `app.component.html` carries a comment saying so, because spec 012 made
playback an explicit non-goal rather than shipping a control that played nothing.

## Goal and success measure

Every row whose `previewUrl` is non-null can be played and stopped from the list in one click, and
**no row without one renders a play control**. Measured on a search for a term with mixed results:
each playable row plays, each unplayable row shows no control, and at most one preview is audible
at any moment.

## Users and scenarios

1. **Hearing before saving.** The owner searches `radiohead`, plays the third result, recognises it
   is the live version, and does not favourite it.
2. **Switching tracks.** With the third result playing, the owner clicks play on the fifth. The
   third stops. Only one preview is ever audible.
3. **A stale favourite.** The owner plays a favourite saved weeks earlier. Apple no longer serves
   that preview and the request fails. The row says so, the rest of the page keeps working, and the
   favourite is not altered or deleted.
4. **A track with no preview.** A result arrives with `previewUrl: null` (absent from the payload,
   or rejected by the HTTPS-only filter). The row renders with no play control at all.

## Requirements

1. A play/pause control on each row of **both** lists — search results and favourites — rendered
   only when that row's `previewUrl` is non-null.
2. **One `<audio>` element for the whole page**, not one per row. Starting a preview stops whatever
   was playing.
3. The control's state is in its accessible name (`Play <title>` / `Pause <title>`), not conveyed by
   colour or icon alone.
4. Playback is **user-initiated only**. Nothing plays on page load, on a search, or on adding a
   favourite.
5. `previewUrl` passes the same `UntrustedUrl.HttpsOnly`-equivalent guard in the frontend before it
   reaches the `<audio src>`, mirroring what `artwork()` does for images.
6. A failed load or playback error surfaces on that row and leaves every other row, the search box
   and the favourites list usable.
7. Stopping is always available: the control pauses the preview it started, and leaving the page or
   searching again stops playback.

Non-goals: full-track playback (the iTunes Search API does not serve it — that needs a licensed
provider, an ADR and owner-gated secrets); a seek bar; volume control; a queue or play-next;
autoplay of the next result; a persistent now-playing bar; playback surviving a page reload;
keyboard media-key support; downloading or caching previews; per-user playback state.

## Acceptance criteria

- Given a search result with a non-null `previewUrl`, when the owner clicks its play control, then
  that preview plays and the control's accessible name becomes `Pause <title>`.
- Given a preview is playing, when the owner clicks play on a different row, then the first preview
  stops and only the second is audible.
- Given a preview is playing, when the owner clicks its control again, then playback stops and the
  accessible name returns to `Play <title>`.
- Given a row whose `previewUrl` is null, when the row renders, then it contains no play control and
  no disabled placeholder.
- Given a `previewUrl` that is not absolute HTTPS, when the row renders, then it is treated as
  absent and never reaches an `<audio src>`.
- Given a preview whose request fails, when the owner clicks play, then that row reports the
  failure, playback state resets, and the search box and favourites list still work.
- Given the page loads or a new search returns, when no control has been clicked, then nothing is
  audible.

## Design notes

- **One audio element, held by the component**, with `playingId: signal<string | null>` keyed on
  `providerTrackId`. N rows means N controls but one element: it makes requirement 2 structural
  rather than something each control has to remember.
- **A `preview()` guard mirroring the existing `artwork()`.** Same shape, same reason: the frontend
  decides what is rendered, the API decides what is persisted, and this product's rules require the
  check at both boundaries. `previewUrl` currently reaches no DOM sink; an `<audio src>` makes it a
  new one, so the guard is not duplication, it is the boundary moving.
- `app.component.html` asserts in a comment that the page has exactly one `<img>`, and a boundary
  test enforces it. An `<audio>` does not affect that test; this spec adds the matching assertion
  that the page has exactly one `<audio>`.
- `providerTrackId` is already the identity used for favourites idempotency
  ([ADR 0006](../adr/0006-favourites-idempotency-at-the-index.md)), so it is the right key for
  "which row is playing" with nothing new introduced.
- **Backend: no change.** No endpoint, no migration, no mapping edit. This is a frontend-only slice.

## Risks and open questions

- **No frontend feature-flag mechanism exists.** The product ships behind the backend `Songs` flag,
  but there is nothing to toggle a frontend behaviour independently. Building one would be larger
  than this feature, so rollback here is revert-and-redeploy. **Open question for the owner:** is
  that acceptable against Definition of Done line 7, or should this wait for a frontend flag?
- **Are Apple's preview URLs always HTTPS?** If any arrive as `http:`, `UntrustedUrl.HttpsOnly`
  nulls them and those rows silently get no control — correct by requirement 1, but it would look
  like a bug. Must be checked against real captured payloads before the build is called done, and
  recorded either way.
- **Preview URLs for favourites can go stale**, since they were valid when saved. Scenario 3 covers
  the behaviour; refreshing a stale URL is a non-goal and would need the search path at read time.
- **Tests cannot really play audio.** jsdom and the Karma browser will not fetch or decode media, so
  `HTMLAudioElement`'s `play`/`pause` must be stubbed. A test that appears to play is testing the
  stub; the assertions must be about *which* element was asked to play and with what `src`.
- **Depends on PR #125** (spec 012's shell), still open. Whether the control sits in the row or in a
  bottom bar depends on that layout, so the build should not start before it merges.

## Security and data

- **Data touched:** public music-catalogue metadata and a public Apple CDN URL. No PII, no
  credentials, no customer data. Classification **Public** per
  [data-classification.md](../department/data-classification.md); nothing here is Confidential or
  Restricted, and no new data is stored.
- **New trust boundary.** The preview URL is third-party untrusted data that until now reached no
  DOM sink. Putting it in an `<audio src>` creates one, so the HTTPS-only guard becomes load-bearing
  in a second place and gets its own test rather than relying on the search path's filter.
- **Third-party request from the browser.** Playing a preview fetches it from Apple's CDN, so Apple
  sees the owner's IP and which track was played. Acceptable for a localhost-only single-owner tool;
  it would need restating if favourites ever became multi-user.
- No change to authentication (there is none), to the shared favourites list, or to logging. Nothing
  new is logged: a preview URL is not a secret, but it is also not worth a log line.

## Rollout and rollback

- Ships inside the existing `Songs` flag; no new flag (see Risks).
- **Staging = the local container stack** per
  [ADR 0007](../adr/0007-local-container-stack-is-the-deployment-target.md): bring the stack up from
  clean, and exercise playback through nginx on the published port, not against `ng serve`, so the
  single-origin proxy path is the one tested.
- **Rollback:** revert the PR and redeploy the stack. No data migration, no stored state, so a
  revert is complete — there is nothing to clean up.

## Test plan

- **Unit (frontend):** the control is absent when `previewUrl` is null; present when it is set;
  playing row B stops row A; the accessible name flips with state; a non-HTTPS URL is treated as
  absent; a failed play resets state and leaves the lists intact.
- **Boundary:** the rendered page contains exactly one `<audio>` element, matching the existing
  exactly-one-`<img>` assertion.
- **Error path, proved by breaking it:** point the stub at a rejecting `play()` and confirm the
  failure assertion fails when the error handling is removed. This product's rules require that a
  recovery-path test actually reaches the recovery path.
- **No network in any test.** `HTMLAudioElement.play`/`pause` stubbed; no test fetches a preview, in
  line with the standing rule that no test may call the live provider.
- **Manual:** in the container stack, play a result, switch rows mid-playback, play a favourite,
  find a result with no preview and confirm no control, and confirm nothing plays on load.
- **Backend:** unchanged, so its suite must pass untouched — any backend diff means the slice grew
  beyond this spec.
