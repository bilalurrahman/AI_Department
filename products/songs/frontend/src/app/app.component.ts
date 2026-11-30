import { Component, OnInit, inject } from '@angular/core';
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

  /** Terms from typing — debounced. */
  private readonly typed = new Subject<string>();
  /** Terms from pressing Search — immediate. */
  private readonly submitted = new Subject<string>();

  constructor() {
    // One pipeline for both ways of searching, which is the point: a submitted search also
    // cancels a debounced one that is still in flight, because they share the switchMap.
    merge(
      this.typed.pipe(
        map((t) => t.trim()),
        debounceTime(DEBOUNCE_MS),
        // Re-typing the same term (or trimming to the same thing) is not a new search.
        distinctUntilChanged(),
      ),
      this.submitted.pipe(map((t) => t.trim())),
    )
      .pipe(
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

  /** Called on every keystroke; the pipeline decides when that becomes a request. */
  onTermChange(value: string): void {
    this.typed.next(value);
  }

  /**
   * Artwork comes from a third party, so it is data and not to be trusted: only an absolute HTTPS
   * URL is ever put in an `img src`. The backend already filters search results this way; a
   * favourite stored by some earlier client could still carry anything, so check here too.
   */
  artwork(url: string | null): string | null {
    return url !== null && /^https:\/\//i.test(url) ? url : null;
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
