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

interface FavouritesResponse {
  favourites: Favourite[];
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

  favourites(): Observable<FavouritesResponse> {
    return this.http.get<FavouritesResponse>('/favourites');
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
