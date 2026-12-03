import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { AppComponent } from './app.component';
import { Favourite, SongResult } from './songs.service';

describe('AppComponent', () => {
  let httpMock: HttpTestingController;

  const song = (id: string, title: string, artwork: string | null = 'https://example.com/a.jpg'): SongResult => ({
    providerTrackId: id,
    title,
    artist: 'Queen',
    album: 'A Night at the Opera',
    artworkUrl: artwork,
    previewUrl: null,
  });

  const fav = (id: number, trackId: string, title: string): Favourite => ({
    id,
    providerTrackId: trackId,
    title,
    artist: 'Queen',
    album: 'A Night at the Opera',
    artworkUrl: 'https://example.com/a.jpg',
    addedAt: '2026-11-30T00:00:00Z',
  });

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  /** Matches the paged favourites request regardless of its query parameters. */
  function favouritesRequest() {
    return httpMock.expectOne((r) => r.method === 'GET' && r.url === '/favourites');
  }

  /** Creates the component and answers the favourites load it kicks off in ngOnInit. */
  function start(initial: Favourite[] = [], nextCursor: string | null = null): ComponentFixture<AppComponent> {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    favouritesRequest().flush({ favourites: initial, nextCursor });
    fixture.detectChanges();
    return fixture;
  }

  function searchRequest() {
    return httpMock.expectOne((r) => r.url === '/songs/search');
  }

  it('loads the favourites list on startup and renders it', () => {
    const fixture = start([fav(1, 't1', 'Bohemian Rhapsody')]);

    expect(fixture.componentInstance.favourites.length).toBe(1);
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Bohemian Rhapsody');
  });

  it('shows an empty state when there are no favourites', () => {
    const fixture = start();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Nothing yet');
  });

  // --- search ---------------------------------------------------------------------------------

  it('searches and renders the results as text', () => {
    const fixture = start();
    const c = fixture.componentInstance;
    c.term = '  queen  ';
    c.search();

    const req = searchRequest();
    expect(req.request.params.get('q')).toBe('queen'); // trimmed
    req.flush({ results: [song('1', 'Bohemian Rhapsody'), song('2', 'Under Pressure')] });
    fixture.detectChanges();

    expect(c.results.length).toBe(2);
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Bohemian Rhapsody');
    expect(text).toContain('Under Pressure');
  });

  it('does not call the API for a blank term', () => {
    const c = start().componentInstance;
    c.term = '   ';
    c.search();

    httpMock.expectNone((r) => r.url === '/songs/search');
    expect(c.searchError).toContain('Type a song');
  });

  it('explains a provider outage without disturbing the favourites already loaded', () => {
    const fixture = start([fav(1, 't1', 'Keeper')]);
    const c = fixture.componentInstance;
    c.term = 'queen';
    c.search();

    searchRequest().flush({ error: 'song search is unavailable' }, { status: 502, statusText: 'Bad Gateway' });
    fixture.detectChanges();

    expect(c.searchError).toContain('unavailable');
    expect(c.results).toEqual([]);
    // The outage must only break search: the stored list is still there (spec 006).
    expect(c.favourites.length).toBe(1);
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Keeper');
  });

  it('says the feature is off when the server returns 404', () => {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    favouritesRequest().flush(null, { status: 404, statusText: 'Not Found' });

    expect(fixture.componentInstance.favouritesError).toContain('turned off');
  });

  it('reports an empty result set rather than looking broken', () => {
    const fixture = start();
    const c = fixture.componentInstance;
    c.term = 'zzzz';
    c.search();
    searchRequest().flush({ results: [] });
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).textContent).toContain('No songs matched');
  });

  // --- add / remove ---------------------------------------------------------------------------

  it('adds a result and puts the saved favourite at the top of the list', () => {
    const fixture = start([fav(1, 'old', 'Older song')]);
    const c = fixture.componentInstance;

    c.add(song('2', 'Under Pressure'));
    const req = httpMock.expectOne('/favourites');
    expect(req.request.method).toBe('POST');
    expect(req.request.body.providerTrackId).toBe('2');
    req.flush(fav(2, '2', 'Under Pressure'));

    expect(c.favourites.map((f) => f.id)).toEqual([2, 1]);
    expect(c.isFavourite('2')).toBeTrue();
  });

  it('keeps one row when the same track is added twice (server is idempotent)', () => {
    const fixture = start();
    const c = fixture.componentInstance;
    const s = song('2', 'Under Pressure');

    c.add(s);
    httpMock.expectOne('/favourites').flush(fav(9, '2', 'Under Pressure'));
    c.add(s);
    // The server returns the entry that already exists, with the same id.
    httpMock.expectOne('/favourites').flush(fav(9, '2', 'Under Pressure'));

    expect(c.favourites.length).toBe(1);
  });

  it('ignores a second click while an add is in flight', () => {
    const c = start().componentInstance;
    const s = song('2', 'Under Pressure');

    c.add(s);
    c.add(s); // no second request

    httpMock.expectOne('/favourites').flush(fav(2, '2', 'Under Pressure'));
    expect(c.adding.has('2')).toBeFalse();
  });

  it('surfaces an add failure and clears the in-flight flag', () => {
    const c = start().componentInstance;

    c.add(song('2', 'Under Pressure'));
    httpMock.expectOne('/favourites').flush(null, { status: 500, statusText: 'Server Error' });

    expect(c.favouritesError).toContain('Under Pressure');
    expect(c.adding.has('2')).toBeFalse();
    expect(c.favourites).toEqual([]);
  });

  it('removes a favourite', () => {
    const fixture = start([fav(1, 't1', 'Bohemian Rhapsody')]);
    const c = fixture.componentInstance;

    c.remove(c.favourites[0]);
    const req = httpMock.expectOne('/favourites/1');
    expect(req.request.method).toBe('DELETE');
    req.flush(null);

    expect(c.favourites).toEqual([]);
  });

  it('drops a favourite that the server says is already gone', () => {
    const c = start([fav(1, 't1', 'Bohemian Rhapsody')]).componentInstance;

    c.remove(c.favourites[0]);
    httpMock.expectOne('/favourites/1').flush(null, { status: 404, statusText: 'Not Found' });

    // Stale list, not an error worth showing.
    expect(c.favourites).toEqual([]);
    expect(c.favouritesError).toBeNull();
  });

  it('keeps the favourite and explains the failure when a delete really fails', () => {
    const c = start([fav(1, 't1', 'Bohemian Rhapsody')]).componentInstance;

    c.remove(c.favourites[0]);
    httpMock.expectOne('/favourites/1').flush(null, { status: 500, statusText: 'Server Error' });

    expect(c.favourites.length).toBe(1);
    expect(c.favouritesError).toContain('Could not remove');
  });

  // --- paging ---------------------------------------------------------------------------------

  it('asks for a page size on the first load', () => {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();

    const req = favouritesRequest();
    expect(req.request.params.get('pageSize')).toBe('25');
    expect(req.request.params.has('cursor')).toBeFalse(); // first page carries no cursor
    req.flush({ favourites: [], nextCursor: null });
  });

  it('offers Load more only while the server says there is more', () => {
    const withMore = start([fav(2, 't2', 'Second')], 'CURSOR-1');
    expect((withMore.nativeElement as HTMLElement).textContent).toContain('Load more');

    const el = start([fav(2, 't2', 'Second')], null).nativeElement as HTMLElement;
    expect(el.textContent).not.toContain('Load more');
  });

  it('appends the next page and sends the cursor back', () => {
    const fixture = start([fav(3, 't3', 'third')], 'CURSOR-1');
    const c = fixture.componentInstance;

    c.loadMore();
    const req = favouritesRequest();
    expect(req.request.params.get('cursor')).toBe('CURSOR-1');
    req.flush({ favourites: [fav(2, 't2', 'second'), fav(1, 't1', 'first')], nextCursor: null });
    fixture.detectChanges();

    // Appended, not replaced, and still newest first.
    expect(c.favourites.map((f) => f.id)).toEqual([3, 2, 1]);
    expect(c.nextCursor).toBeNull();
    expect((fixture.nativeElement as HTMLElement).textContent).not.toContain('Load more');
  });

  it('does not request another page when there is none', () => {
    const c = start([fav(1, 't1', 'only')], null).componentInstance;

    c.loadMore();

    // expectNone throws if a request was made, so this does assert — Jasmine just does not count
    // it, and warns the spec has no expectations. One real assertion silences a warning that would
    // otherwise train everyone to ignore it, including on a spec that genuinely asserts nothing.
    httpMock.expectNone((r) => r.method === 'GET' && r.url === '/favourites');
    expect(c.loadingMore).toBeFalse();
  });

  it('ignores a second Load more while one is in flight', () => {
    const c = start([fav(3, 't3', 'third')], 'CURSOR-1').componentInstance;

    c.loadMore();
    c.loadMore(); // must not fire a second request

    favouritesRequest().flush({ favourites: [fav(2, 't2', 'second')], nextCursor: null });
    expect(c.loadingMore).toBeFalse();
    expect(c.favourites.length).toBe(2);
  });

  it('does not show a row twice if it arrives on two pages', () => {
    // Possible if something is added while the user is paging; the list is keyed by id, and a
    // repeated row would read as a duplicate favourite.
    const c = start([fav(3, 't3', 'third')], 'CURSOR-1').componentInstance;

    c.loadMore();
    favouritesRequest().flush({ favourites: [fav(3, 't3', 'third'), fav(2, 't2', 'second')], nextCursor: null });

    expect(c.favourites.map((f) => f.id)).toEqual([3, 2]);
  });

  it('keeps the loaded pages when fetching another one fails', () => {
    const c = start([fav(3, 't3', 'third')], 'CURSOR-1').componentInstance;

    c.loadMore();
    favouritesRequest().flush(null, { status: 500, statusText: 'Server Error' });

    expect(c.favourites.length).toBe(1); // what was already shown stays
    expect(c.favouritesError).toContain('Could not load');
    expect(c.loadingMore).toBeFalse();
  });

  // --- untrusted provider content -------------------------------------------------------------

  it('accepts only absolute https artwork urls', () => {
    const c = start().componentInstance;

    expect(c.artwork('https://example.com/a.jpg')).toBe('https://example.com/a.jpg');
    expect(c.artwork('HTTPS://example.com/a.jpg')).toBe('HTTPS://example.com/a.jpg');
    expect(c.artwork('http://example.com/a.jpg')).toBeNull();
    expect(c.artwork('//example.com/a.jpg')).toBeNull();
    expect(c.artwork('javascript:alert(1)')).toBeNull();
    expect(c.artwork('data:image/png;base64,AAAA')).toBeNull();
    expect(c.artwork(null)).toBeNull();
  });

  it('renders a placeholder instead of an img for a non-https artwork url', () => {
    const fixture = start();
    fixture.componentInstance.term = 'queen';
    fixture.componentInstance.search();
    searchRequest().flush({ results: [song('1', 'Shady art', 'http://example.com/a.jpg')] });
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('img')).toBeNull();
    expect(el.querySelector('.art.placeholder')).not.toBeNull();
  });

  it('renders a title containing markup as text, not as html', () => {
    const fixture = start();
    fixture.componentInstance.term = 'queen';
    fixture.componentInstance.search();
    searchRequest().flush({ results: [song('1', '<img src=x onerror="alert(1)">Nasty')] });
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    // The title is third-party data: it must appear verbatim and create no element.
    expect(el.textContent).toContain('<img src=x onerror="alert(1)">Nasty');
    expect(el.querySelectorAll('img').length).toBe(1); // only the artwork
  });

  // --- clearing the search (spec 010) ---------------------------------------------------------

  it('clears the search without disturbing the favourites list', () => {
    const fixture = start([fav(1, 't1', 'Bohemian Rhapsody')]);
    const c = fixture.componentInstance;
    const el = fixture.nativeElement as HTMLElement;

    c.term = 'queen';
    c.search();
    searchRequest().flush({ results: [song('9', 'Under Pressure')] });
    fixture.detectChanges();
    expect(c.results.length).toBe(1);

    const clear = el.querySelector<HTMLButtonElement>('button.clear');
    expect(clear).not.toBeNull();
    clear!.click();
    fixture.detectChanges();

    // The results go, via the pipeline's `cleared` branch; the favourites are untouched.
    expect(c.term).toBe('');
    expect(c.results).toEqual([]);
    expect(c.searched).toBeFalse();
    expect(c.favourites.length).toBe(1);
    expect(el.textContent).toContain('Bohemian Rhapsody');
    expect(el.textContent).not.toContain('Under Pressure');
    // No request: clearing is not a search.
  });

  it('shows no clear button while the search box is empty', () => {
    const fixture = start();
    expect((fixture.nativeElement as HTMLElement).querySelector('button.clear')).toBeNull();
  });
});
