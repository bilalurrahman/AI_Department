import { ComponentFixture, TestBed, fakeAsync, flush, tick } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestRequest } from '@angular/common/http/testing';
import { AppComponent, DEBOUNCE_MS } from './app.component';
import { SongResult } from './songs.service';

/**
 * Search-as-you-type (spec 007). Uses fakeAsync + tick, so the debounce is driven by a virtual
 * clock — no real timers, no sleeping, and nothing flaky.
 */
describe('AppComponent search debounce', () => {
  let httpMock: HttpTestingController;

  const song = (id: string, title: string): SongResult => ({
    providerTrackId: id,
    title,
    artist: 'Queen',
    album: 'A Night at the Opera',
    artworkUrl: null,
    previewUrl: null,
  });

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  /** Creates the component and answers the favourites load from ngOnInit. */
  function start(): ComponentFixture<AppComponent> {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    httpMock.expectOne((r) => r.method === 'GET' && r.url === '/favourites')
      .flush({ favourites: [], nextCursor: null });
    return fixture;
  }

  function searches(): TestRequest[] {
    return httpMock.match((r) => r.url === '/songs/search');
  }

  /** Types more characters one at a time, as a person would, appending to what is already there. */
  function type(fixture: ComponentFixture<AppComponent>, more: string, gapMs = 20): void {
    const c = fixture.componentInstance;
    const start = c.term;
    for (let i = 1; i <= more.length; i++) {
      c.term = start + more.slice(0, i);
      c.onTermChange(c.term);
      tick(gapMs);
    }
  }

  it('issues one request for a burst of keystrokes, for the full term', fakeAsync(() => {
    const fixture = start();

    type(fixture, 'bohemian '); // 9 keystrokes
    expect(searches().length).toBe(0); // nothing yet — still typing

    tick(DEBOUNCE_MS);

    const reqs = searches();
    expect(reqs.length).toBe(1);
    expect(reqs[0].request.params.get('q')).toBe('bohemian'); // trimmed
    reqs[0].flush({ results: [song('1', 'Bohemian Rhapsody')] });

    expect(fixture.componentInstance.results.length).toBe(1);
    flush();
  }));

  it('searches again when typing resumes after a pause', fakeAsync(() => {
    const fixture = start();

    type(fixture, 'queen');
    tick(DEBOUNCE_MS);
    searches()[0].flush({ results: [] });

    type(fixture, ' ii');
    tick(DEBOUNCE_MS);

    const second = searches();
    expect(second.length).toBe(1);
    expect(second[0].request.params.get('q')).toBe('queen ii');
    second[0].flush({ results: [] });
    flush();
  }));

  it('does not repeat a search when the term has not changed', fakeAsync(() => {
    const fixture = start();
    const c = fixture.componentInstance;

    c.onTermChange('queen');
    tick(DEBOUNCE_MS);
    searches()[0].flush({ results: [] });

    // Trailing whitespace trims to the same term, so it is not a new search.
    c.onTermChange('queen ');
    tick(DEBOUNCE_MS);

    expect(searches().length).toBe(0);
    flush();
  }));

  it('lets the newer term win even when the older response arrives later', fakeAsync(() => {
    const fixture = start();
    const c = fixture.componentInstance;

    c.onTermChange('bohem');
    tick(DEBOUNCE_MS);
    const slow = searches()[0];

    c.onTermChange('bohemian rhapsody');
    tick(DEBOUNCE_MS);
    const fast = searches()[0];

    // switchMap unsubscribed from the first search the moment the second started, so the stale
    // request was actually cancelled — its answer can never arrive, let alone win.
    expect(slow.cancelled).toBeTrue();
    expect(fast.cancelled).toBeFalse();

    fast.flush({ results: [song('2', 'Bohemian Rhapsody')] });
    expect(c.results.map((r) => r.title)).toEqual(['Bohemian Rhapsody']);
    flush();
  }));

  it('issues nothing for a term that trims to empty, and clears the results', fakeAsync(() => {
    const fixture = start();
    const c = fixture.componentInstance;

    c.onTermChange('queen');
    tick(DEBOUNCE_MS);
    searches()[0].flush({ results: [song('1', 'Bohemian Rhapsody')] });
    expect(c.results.length).toBe(1);

    c.onTermChange('   ');
    tick(DEBOUNCE_MS);

    expect(searches().length).toBe(0); // no request for an empty term
    expect(c.results).toEqual([]);
    expect(c.searched).toBeFalse(); // not "no songs matched" — nothing was searched for
    flush();
  }));

  it('clears the spinner when a term is emptied mid-search', fakeAsync(() => {
    const fixture = start();
    const c = fixture.componentInstance;

    // The previous version of this test called onTermChange('') on a fresh component and asserted
    // searching was false. searching starts false and nothing made it true, so it passed with the
    // whole pipeline deleted. Put a request in flight first, or the assertion proves nothing.
    c.onTermChange('queen');
    tick(DEBOUNCE_MS);
    expect(c.searching).toBeTrue();
    const inFlight = searches()[0];

    c.onTermChange('');
    tick(DEBOUNCE_MS);

    expect(inFlight.cancelled).toBeTrue();
    expect(c.searching).toBeFalse();
    expect(c.results).toEqual([]);
    expect(c.searched).toBeFalse();
    flush();
  }));

  it('types then presses Search: one request, not two', fakeAsync(() => {
    const fixture = start();
    const c = fixture.componentInstance;

    // The bug this pins: the typed and submitted branches each had their own
    // distinctUntilChanged, so they disagreed about what had been searched. Pressing Search
    // mid-burst searched immediately, then the debounce settled on the same term and searched
    // again — two requests against a provider that rate-limits at ~20 a minute.
    type(fixture, 'queen');
    c.search();

    const immediate = searches();
    expect(immediate.length).toBe(1);
    immediate[0].flush({ results: [song('1', 'Bohemian Rhapsody')] });

    // Let the debounce fire. It must not produce a second request for the same term.
    tick(DEBOUNCE_MS * 2);
    expect(searches().length).toBe(0);

    expect(c.results.length).toBe(1);
    flush();
  }));

  it('clearing the box still clears, even after a submitted search for the old term', fakeAsync(() => {
    const fixture = start();
    const c = fixture.componentInstance;

    // Second half of the same defect: with per-branch state, the typed branch could hold '' as
    // its last value while a submitted search ran, so the clearing '' was dropped as "unchanged"
    // and stale results sat under an empty box with the button stuck on "Searching…".
    c.onTermChange('');
    tick(DEBOUNCE_MS);

    type(fixture, 'ab');
    c.search();
    searches()[0].flush({ results: [song('2', 'Abbey Road')] });
    expect(c.results.length).toBe(1);

    c.term = '';
    c.onTermChange('');
    tick(DEBOUNCE_MS);

    expect(searches().length).toBe(0);
    expect(c.results).toEqual([]);
    expect(c.searching).toBeFalse();
    expect(c.searched).toBeFalse();
    flush();
  }));

  it('pressing Search twice for the same term searches again', fakeAsync(() => {
    const fixture = start();
    const c = fixture.componentInstance;
    c.term = 'queen';

    c.search();
    searches()[0].flush({ results: [] });

    // An explicit press is forced: de-duplication must not swallow it, or the button looks broken
    // when someone retries after a failure.
    c.search();

    // httpMock.match() dequeues, so capture once — calling searches() twice loses the request.
    const second = searches();
    expect(second.length).toBe(1);
    second[0].flush({ results: [] });
    flush();
  }));

  it('announces search state for screen readers', fakeAsync(() => {
    const fixture = start();
    const c = fixture.componentInstance;

    // Results change without any action a screen reader would announce, so a live region states
    // what happened. Nothing is announced before the first search.
    expect(c.searchStatus).toBe('');

    c.onTermChange('queen');
    tick(DEBOUNCE_MS);
    expect(c.searchStatus).toBe('Searching…');

    searches()[0].flush({ results: [song('1', 'Bohemian Rhapsody')] });
    expect(c.searchStatus).toBe('1 result.');

    c.onTermChange('nothing at all');
    tick(DEBOUNCE_MS);
    searches()[0].flush({ results: [] });
    expect(c.searchStatus).toBe('No songs matched that search.');

    // An error has its own role="alert"; the status region must not repeat it.
    c.onTermChange('boom');
    tick(DEBOUNCE_MS);
    searches()[0].flush({ error: 'x' }, { status: 502, statusText: 'Bad Gateway' });
    expect(c.searchStatus).toBe('');
    flush();
  }));

  it('keeps working after a failed search', fakeAsync(() => {
    const fixture = start();
    const c = fixture.componentInstance;

    c.onTermChange('queen');
    tick(DEBOUNCE_MS);
    searches()[0].flush({ error: 'provider down' }, { status: 502, statusText: 'Bad Gateway' });
    expect(c.searchError).toContain('unavailable');

    // An error escaping to the outer stream would complete it and kill search for good. It must
    // not: the next keystroke has to search again.
    c.onTermChange('bowie');
    tick(DEBOUNCE_MS);

    const retry = searches();
    expect(retry.length).toBe(1);
    retry[0].flush({ results: [song('3', 'Heroes')] });
    expect(c.results.length).toBe(1);
    expect(c.searchError).toBeNull();
    flush();
  }));

  it('the Search button runs immediately, without waiting for the debounce', fakeAsync(() => {
    const fixture = start();
    const c = fixture.componentInstance;
    c.term = 'queen';

    c.search();

    const reqs = searches();
    expect(reqs.length).toBe(1); // no tick needed
    reqs[0].flush({ results: [] });
    flush();
  }));

  it('the Search button supersedes a debounced search still in flight', fakeAsync(() => {
    const fixture = start();
    const c = fixture.componentInstance;

    c.onTermChange('bohem');
    tick(DEBOUNCE_MS);
    const typedSearch = searches()[0];

    c.term = 'under pressure';
    c.search();
    const buttonSearch = searches()[0];

    // Both ways of searching share one switchMap, so pressing the button cancels the debounced
    // request outright rather than racing it.
    expect(typedSearch.cancelled).toBeTrue();

    buttonSearch.flush({ results: [song('4', 'Under Pressure')] });
    expect(c.results.map((r) => r.title)).toEqual(['Under Pressure']);
    flush();
  }));

  it('a blank term on the button is refused without a request', fakeAsync(() => {
    const fixture = start();
    const c = fixture.componentInstance;
    c.term = '   ';

    c.search();

    expect(searches().length).toBe(0);
    expect(c.searchError).toContain('Type a song');
    flush();
  }));

  it('ten keystrokes cost one request, not ten', fakeAsync(() => {
    const fixture = start();

    type(fixture, 'bohemian r'); // 10 characters
    tick(DEBOUNCE_MS);

    // The whole reason for the debounce: the provider rate-limits at ~20 requests a minute, so
    // one request per keystroke would exhaust the budget on a single search.
    const reqs = searches();
    expect(reqs.length).toBe(1);
    reqs[0].flush({ results: [] });
    flush();
  }));
});
