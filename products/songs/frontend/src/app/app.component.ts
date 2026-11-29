import { Component, OnInit, inject } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { Favourite, SongResult, SongsService } from './songs.service';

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

  ngOnInit(): void {
    this.loadFavourites();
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

  search(): void {
    this.searchError = null;
    const term = this.term.trim();
    if (!term) {
      this.searchError = 'Type a song to search for.';
      return;
    }
    this.searching = true;
    this.songs.search(term).subscribe({
      next: (r) => {
        this.results = r.results ?? [];
        this.searched = true;
        this.searching = false;
      },
      error: (e: HttpErrorResponse) => {
        // 502 is the backend's "the provider is down or rate-limiting us" answer (spec 006). It
        // must not look like a bug in this app, and it must not disturb the favourites list.
        this.searchError =
          e.status === 502
            ? 'Song search is unavailable right now (the music provider did not answer). Your favourites are unaffected.'
            : e.status === 404
              ? 'The songs feature is turned off on the server.'
              : 'Search failed — try again.';
        this.results = [];
        this.searching = false;
      },
    });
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
