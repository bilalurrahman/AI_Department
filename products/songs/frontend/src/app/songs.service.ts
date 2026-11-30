import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

/** A search hit from the provider (products/songs/backend, `GET /songs/search`). */
export interface SongResult {
  providerTrackId: string;
  title: string;
  artist: string;
  album: string;
  artworkUrl: string | null;
  previewUrl: string | null;
}

/** A stored favourite (`GET /favourites`). */
export interface Favourite {
  id: number;
  providerTrackId: string;
  title: string;
  artist: string;
  album: string;
  artworkUrl: string | null;
  addedAt: string;
}

interface SearchResponse {
  results: SongResult[];
}

/** Favourites fetched per request. The API caps this at 100. */
export const PAGE_SIZE = 25;

export interface FavouritesPage {
  favourites: Favourite[];
  /** Pass back to fetch the next page; null means this was the last one. */
  nextCursor: string | null;
}

/**
 * Talks to the Songs API. URLs are same-origin and relative: dev goes through the ng-serve proxy
 * (`proxy.conf.json`), and the container slice puts the API behind the same origin as this app
 * (ADR 0005), so no CORS and no absolute origin baked into the bundle.
 */
@Injectable({ providedIn: 'root' })
export class SongsService {
  private readonly http = inject(HttpClient);

  search(term: string): Observable<SearchResponse> {
    // Encoded as a query parameter, never interpolated into the path.
    return this.http.get<SearchResponse>('/songs/search', { params: { q: term } });
  }

  /**
   * One page of favourites, newest first. Omit the cursor for the first page; pass the previous
   * response's `nextCursor` for the next one. The cursor is opaque — do not parse it.
   */
  favourites(cursor?: string | null): Observable<FavouritesPage> {
    const params: Record<string, string> = { pageSize: String(PAGE_SIZE) };
    if (cursor) {
      params['cursor'] = cursor;
    }
    return this.http.get<FavouritesPage>('/favourites', { params });
  }

  /** Adding the same track twice is idempotent server-side, so the UI need not pre-check. */
  add(song: SongResult): Observable<Favourite> {
    return this.http.post<Favourite>('/favourites', {
      providerTrackId: song.providerTrackId,
      title: song.title,
      artist: song.artist,
      album: song.album,
      artworkUrl: song.artworkUrl,
      previewUrl: song.previewUrl,
    });
  }

  remove(id: number): Observable<void> {
    return this.http.delete<void>(`/favourites/${id}`);
  }
}
