import { Component, ElementRef, OnInit, inject, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { Observable, Subject, merge, of } from 'rxjs';
import { catchError, debounceTime, distinctUntilChanged, map, switchMap, tap } from 'rxjs/operators';
import { Favourite, SongResult, SongsService } from './songs.service';

/**
 * How long to wait after the last keystroke before searching. Long enough that typing a word costs
 * one request rather than one per letter — which matters because the provider rate-limits at
 * roughly 20 requests a minute — and short enough that results feel immediate.
 */
export const DEBOUNCE_MS = 300;

/**
 * A request to search. `forced` marks a press of the Search button, which must run even when the
 * term matches the last one searched; typed terms de-duplicate against it.
 */
type Search = { term: string; forced: boolean };

/** What a finished search attempt produced. */
type SearchOutcome =
  | { kind: 'results'; results: SongResult[] }
  | { kind: 'failed'; error: HttpErrorResponse }
  | { kind: 'cleared' };

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './app.component.html',
  styleUrl: './app.component.scss',
})
export class AppComponent implements OnInit {
  private readonly songs = inject(SongsService);

  // Search state.
  term = '';
  searching = false;
  searchError: string | null = null;
  results: SongResult[] = [];
  searched = false;

  // Favourites state. The list is paged, so `favourites` accumulates across pages and
  // `nextCursor` is non-null while there is more to fetch.
  favourites: Favourite[] = [];
  nextCursor: string | null = null;
  loadingFavourites = false;
  loadingMore = false;
  favouritesError: string | null = null;

  /** Track ids with an add in flight, so a button can disable itself without blocking the others. */
  readonly adding = new Set<string>();
  /** Favourite ids with a delete in flight. */
  readonly removing = new Set<number>();

  /**
   * The one <audio> element for the whole page (spec 013, requirement 2). One element rather than
   * one per row is what makes "only one preview is audible" structural: starting a preview sets
   * this element's src, which stops whatever it was playing, with no per-row state to keep in step.
   */
  private readonly player = viewChild<ElementRef<HTMLAudioElement>>('player');

  /** `providerTrackId` of the row whose preview is playing, or null when nothing is. */
  playingId: string | null = null;
  /** `providerTrackId` of the row whose preview failed, so the message stays in that row. */
  previewErrorId: string | null = null;

  /** Terms from typing — debounced. */
  private readonly typed = new Subject<string>();
  /** Terms from pressing Search — immediate. */
  private readonly submitted = new Subject<string>();

  constructor() {
    // One pipeline for both ways of searching, which is the point: a submitted search also
    // cancels a debounced one that is still in flight, because they share the switchMap.
    //
    // The de-duplication sits AFTER the merge, not inside the typed branch. With one
    // distinctUntilChanged per branch the two branches kept separate "last term" state and
    // disagreed: pressing Search mid-burst searched once immediately and then again when the
    // debounce settled on the same term, and a box-clearing could be dropped as "unchanged"
    // while a submitted search for the old term was still in flight.
    merge(
      this.typed.pipe(
        map((t): Search => ({ term: t.trim(), forced: false })),
        debounceTime(DEBOUNCE_MS),
      ),
      // forced: an explicit Search press always searches, even for the term just searched.
      this.submitted.pipe(map((t): Search => ({ term: t.trim(), forced: true }))),
    )
      .pipe(
        // Re-typing the same term (or trimming to the same thing) is not a new search; pressing
        // the button is, always.
        distinctUntilChanged((prev, next) => !next.forced && prev.term === next.term),
        map(({ term }) => term),
        tap((term) => {
          this.searchError = null;
          this.searching = term.length > 0;
        }),
        // switchMap is what makes a stale response harmless: starting a new search unsubscribes
        // from the previous one, so a slow answer for "bohem" can never overwrite a fast answer
        // for "bohemian rhapsody".
        switchMap((term): Observable<SearchOutcome> =>
          term.length === 0
            ? of<SearchOutcome>({ kind: 'cleared' })
            : this.songs.search(term).pipe(
                map((r): SearchOutcome => ({ kind: 'results', results: r.results ?? [] })),
                // Caught inside the inner observable: an error escaping to the outer stream would
                // complete it and silently kill search for the rest of the session.
                catchError((error: HttpErrorResponse) => of<SearchOutcome>({ kind: 'failed', error })),
              ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((outcome: SearchOutcome) => this.applySearchOutcome(outcome));
  }

  ngOnInit(): void {
    this.loadFavourites();
  }

  private applySearchOutcome(outcome: SearchOutcome): void {
    this.searching = false;
    // The rows are about to be replaced, so the row that owns the playing preview may no longer
    // exist. Stop rather than leave audio running with no control to stop it (requirement 7).
    this.stopPreview();
    switch (outcome.kind) {
      case 'results':
        this.results = outcome.results;
        this.searched = true;
        return;
      case 'cleared':
        this.results = [];
        this.searched = false;
        return;
      case 'failed':
        this.searchError = this.searchMessage(outcome.error);
        this.results = [];
        return;
    }
  }

  private searchMessage(e: HttpErrorResponse): string {
    // 502 is the backend's "the provider is down or rate-limiting us" answer (spec 006). It must
    // not look like a bug in this app, and it must not disturb the favourites list.
    if (e.status === 502) {
      return 'Song search is unavailable right now (the music provider did not answer). Your favourites are unaffected.';
    }
    return e.status === 404 ? 'The songs feature is turned off on the server.' : 'Search failed — try again.';
  }

  /**
   * What the live region announces. Empty before the first search so nothing is read out on load.
   * Errors are announced by their own role="alert", so they are not repeated here.
   */
  get searchStatus(): string {
    if (this.searching) {
      return 'Searching…';
    }
    if (this.searchError !== null || !this.searched) {
      return '';
    }
    return this.results.length === 0
      ? 'No songs matched that search.'
      : `${this.results.length} ${this.results.length === 1 ? 'result' : 'results'}.`;
  }

  /** Called on every keystroke; the pipeline decides when that becomes a request. */
  onTermChange(value: string): void {
    this.typed.next(value);
  }

  /**
   * Empties the search box. The results are not cleared here: pushing '' through the pipeline
   * hits its `cleared` branch, which already resets `results` and `searched` and — being inside
   * the switchMap — cancels a search still in flight. Duplicating that here would put the same
   * state logic in two places and would not cancel anything.
   *
   * It goes through `submitted`, not `typed`, because `typed` is debounced: a clear that leaves
   * stale results on screen for 300ms reads as a broken button. `forced: true` also means the
   * de-duplication cannot swallow it when the box was already empty by some other route.
   */
  clear(input?: HTMLInputElement): void {
    this.term = '';
    this.searchError = null;
    this.submitted.next('');
    input?.focus();
  }

  /**
   * Artwork comes from a third party, so it is data and not to be trusted: only an absolute HTTPS
   * URL is ever put in an `img src`. The backend already filters search results this way; a
   * favourite stored by some earlier client could still carry anything, so check here too.
   */
  artwork(url: string | null): string | null {
    return url !== null && /^https:\/\//i.test(url) ? url : null;
  }

  /**
   * Same boundary as `artwork()`, for a different sink: only an absolute HTTPS URL ever reaches an
   * `<audio src>`. The API filters what it persists; the UI filters what it renders (spec 013,
   * requirement 5, and this product's "filter at both boundaries" rule).
   */
  preview(url: string | null): string | null {
    return url !== null && /^https:\/\//i.test(url) ? url : null;
  }

  /** Plays this row's preview, or stops it if it is the one already playing. */
  togglePreview(song: SongResult): void {
    const el = this.player()?.nativeElement;
    const src = this.preview(song.previewUrl);
    if (el === undefined || src === null) {
      return;
    }
    if (this.playingId === song.providerTrackId) {
      this.stopPreview();
      return;
    }
    this.previewErrorId = null;
    this.playingId = song.providerTrackId;
    el.src = src;
    // play() rejects when the browser refuses or the media cannot start; a source that fails later
    // raises the element's error event instead, which the template routes to previewFailed().
    el.play().catch(() => this.previewFailed(song.providerTrackId));
  }

  /** Called by the element's error event, and when play() rejects. */
  previewFailed(id: string | null = this.playingId): void {
    if (id === null) {
      return;
    }
    this.previewErrorId = id;
    this.playingId = null;
  }

  /** Pauses whatever is playing and clears the state. Safe to call when nothing is. */
  stopPreview(): void {
    this.player()?.nativeElement.pause();
    this.playingId = null;
  }

  isFavourite(providerTrackId: string): boolean {
    return this.favourites.some((f) => f.providerTrackId === providerTrackId);
  }

  /** Loads the first page, replacing whatever is on screen. */
  loadFavourites(): void {
    this.favouritesError = null;
    this.loadingFavourites = true;
    this.songs.favourites().subscribe({
      next: (r) => {
        this.favourites = r.favourites ?? [];
        this.nextCursor = r.nextCursor ?? null;
        this.loadingFavourites = false;
      },
      error: (e: HttpErrorResponse) => {
        this.favouritesError = this.favouritesMessage(e);
        this.loadingFavourites = false;
      },
    });
  }

  /** Appends the next page. Does nothing when there is no more, or one is already in flight. */
  loadMore(): void {
    if (this.nextCursor === null || this.loadingMore) {
      return;
    }
    this.favouritesError = null;
    this.loadingMore = true;
    this.songs.favourites(this.nextCursor).subscribe({
      next: (r) => {
        // Guard against a row arriving twice (it was added while paging, say): the list is keyed
        // by id, and showing one favourite in two rows would look like a duplicate entry.
        const known = new Set(this.favourites.map((f) => f.id));
        this.favourites = [...this.favourites, ...(r.favourites ?? []).filter((f) => !known.has(f.id))];
        this.nextCursor = r.nextCursor ?? null;
        this.loadingMore = false;
      },
      error: (e: HttpErrorResponse) => {
        this.favouritesError = this.favouritesMessage(e);
        this.loadingMore = false;
      },
    });
  }

  private favouritesMessage(e: HttpErrorResponse): string {
    return e.status === 404
      ? 'The songs feature is turned off on the server.'
      : 'Could not load your favourites — try again.';
  }

  /** The explicit Search button: runs now, without waiting for the debounce. */
  search(): void {
    this.searchError = null;
    const term = this.term.trim();
    if (!term) {
      this.searchError = 'Type a song to search for.';
      return;
    }
    this.submitted.next(term);
  }

  add(song: SongResult): void {
    if (this.adding.has(song.providerTrackId)) {
      return;
    }
    this.favouritesError = null;
    this.adding.add(song.providerTrackId);
    this.songs.add(song).subscribe({
      next: (saved) => {
        // Adding is idempotent server-side, so a re-add returns the entry that already exists.
        // Keep one row per id rather than trusting the click to be the first.
        this.favourites = [saved, ...this.favourites.filter((f) => f.id !== saved.id)];
        this.adding.delete(song.providerTrackId);
      },
      error: () => {
        this.favouritesError = `Could not add "${song.title}" — try again.`;
        this.adding.delete(song.providerTrackId);
      },
    });
  }

  remove(fav: Favourite): void {
    if (this.removing.has(fav.id)) {
      return;
    }
    this.favouritesError = null;
    this.removing.add(fav.id);
    this.songs.remove(fav.id).subscribe({
      next: () => {
        this.favourites = this.favourites.filter((f) => f.id !== fav.id);
        this.removing.delete(fav.id);
      },
      error: (e: HttpErrorResponse) => {
        if (e.status === 404) {
          // Already gone — the list was stale, so drop it rather than show a pointless error.
          this.favourites = this.favourites.filter((f) => f.id !== fav.id);
        } else {
          this.favouritesError = 'Could not remove that favourite — try again.';
        }
        this.removing.delete(fav.id);
      },
    });
  }
}
