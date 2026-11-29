import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { SongResult, SongsService } from './songs.service';

describe('SongsService', () => {
  let service: SongsService;
  let httpMock: HttpTestingController;

  const song: SongResult = {
    providerTrackId: '1440806041',
    title: 'Bohemian Rhapsody',
    artist: 'Queen',
    album: 'A Night at the Opera',
    artworkUrl: 'https://example.com/a.jpg',
    previewUrl: 'https://example.com/p.m4a',
  };

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(SongsService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  it('sends the search term as a query parameter', () => {
    service.search('queen').subscribe((r) => expect(r.results.length).toBe(1));

    const req = httpMock.expectOne((r) => r.url === '/songs/search');
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('q')).toBe('queen');
    req.flush({ results: [song] });
  });

  it('encodes a term with characters that would otherwise break the query string', () => {
    service.search('a&b c?d').subscribe();

    const req = httpMock.expectOne((r) => r.url === '/songs/search');
    expect(req.request.params.get('q')).toBe('a&b c?d'); // kept intact by HttpParams
    // The ampersand must be escaped, or it would start a second parameter.
    expect(req.request.urlWithParams).toContain('q=a%26b%20c');
    req.flush({ results: [] });
  });

  it('posts only the fields the API accepts', () => {
    service.add(song).subscribe();

    const req = httpMock.expectOne('/favourites');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      providerTrackId: '1440806041',
      title: 'Bohemian Rhapsody',
      artist: 'Queen',
      album: 'A Night at the Opera',
      artworkUrl: 'https://example.com/a.jpg',
      previewUrl: 'https://example.com/p.m4a',
    });
    req.flush({ id: 1 });
  });

  it('lists favourites with a page size and no cursor on the first page', () => {
    service.favourites().subscribe((r) => expect(r.favourites.length).toBe(0));

    const req = httpMock.expectOne((r) => r.url === '/favourites');
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('pageSize')).toBe('25');
    expect(req.request.params.has('cursor')).toBeFalse();
    req.flush({ favourites: [], nextCursor: null });
  });

  it('sends the cursor when one is given', () => {
    service.favourites('CURSOR-1').subscribe();

    const req = httpMock.expectOne((r) => r.url === '/favourites');
    expect(req.request.params.get('cursor')).toBe('CURSOR-1');
    req.flush({ favourites: [], nextCursor: null });
  });

  it('omits the cursor for null, rather than sending the string "null"', () => {
    service.favourites(null).subscribe();

    const req = httpMock.expectOne((r) => r.url === '/favourites');
    expect(req.request.params.has('cursor')).toBeFalse();
    req.flush({ favourites: [], nextCursor: null });
  });

  it('deletes a favourite by id', () => {
    service.remove(7).subscribe();

    const req = httpMock.expectOne('/favourites/7');
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });
});
