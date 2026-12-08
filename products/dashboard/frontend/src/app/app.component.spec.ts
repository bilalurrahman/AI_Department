import {
  ComponentFixture,
  TestBed,
  discardPeriodicTasks,
  fakeAsync,
  tick,
} from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { AppComponent, REFRESH_MS, ViewName } from './app.component';
import {
  DepartmentState,
  EvalRun,
  ProductPanel,
  JourneyItem,
  JourneyView,
  PipelineView,
  ProductsView,
  ReleaseNotesView,
} from './dashboard.service';

function draft(over: Partial<JourneyItem> = {}): JourneyItem {
  return {
    id: 'draft-1',
    source: 'draft',
    issueNumber: null,
    title: 'search breaks on an apostrophe',
    product: 'songs',
    spec: null,
    pulls: [],
    furthest: 'Request',
    draftId: 1,
    stages: [
      { stage: 'Request', reached: true, evidence: 'draft (bug) — not on GitHub yet', caveat: 'Only you can see this.' },
      { stage: 'Analyze', reached: false, evidence: 'no spec — promote this first', caveat: null },
      { stage: 'Build', reached: false, evidence: 'not on GitHub', caveat: null },
      { stage: 'Verify', reached: false, evidence: 'not on GitHub', caveat: null },
      { stage: 'Shipped', reached: false, evidence: 'not on GitHub', caveat: null },
    ],
    ...over,
  };
}

function item(over: Partial<JourneyItem> = {}): JourneyItem {
  return {
    id: 'issue-24',
    source: 'issue',
    issueNumber: 24,
    title: 'create an app to add favourite songs',
    product: 'songs',
    spec: null,
    pulls: [],
    furthest: 'Shipped',
    draftId: null,
    stages: [
      { stage: 'Request', reached: true, evidence: 'issue #24', caveat: null },
      { stage: 'Analyze', reached: true, evidence: 'docs/specs/006-x.md — Shipped', caveat: null },
      { stage: 'Build', reached: true, evidence: '1 pull request: #28', caveat: null },
      { stage: 'Verify', reached: true, evidence: '1 merged, CI green', caveat: '`main` has no branch protection' },
      { stage: 'Shipped', reached: true, evidence: 'says Shipped', caveat: null },
    ],
    ...over,
  };
}

const emptyProducts: ProductsView = { products: [], orphans: [] };

function product(name: string) {
  return {
    name,
    path: `products/${name}`,
    hasBackend: true,
    hasFrontend: true,
    hasComposeStack: false,
    hasDatabase: false,
    hasRestoreTest: false,
    isDepartmentTool: false,
    specs: [],
  };
}
const emptyPipeline: PipelineView = {
  workflows: [],
  evalGate: null,
  window: "GitHub's most recent 40 runs",
  gitHubAvailable: true,
  gitHubError: null,
};
const emptyPanel: ProductPanel = {
  name: 'waitlist',
  rules: [],
  rulesState: 'waitlist has no CLAUDE.md',
  rulesPath: null,
  openPulls: [],
  mergedCount: 0,
  gitHubAvailable: true,
  gitHubError: null,
};
const emptyNotes: ReleaseNotesView = {
  features: [],
  fixes: [],
  chores: [],
  unlabelled: [],
  total: 0,
  boundary: 'This repository has no git tag and no GitHub release.',
  gitHubAvailable: true,
  gitHubError: null,
};
const emptyDepartment: DepartmentState = {
  counts: { done: 0, partial: 0, todo: 0, total: 0, undated: 0 },
  unfinished: [],
  goldenTasks: 0,
  error: null,
};

describe('AppComponent', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [AppComponent, HttpClientTestingModule] });
    http = TestBed.inject(HttpTestingController);
  });

  function create(
    journey: JourneyView,
    products = emptyProducts,
    dept = emptyDepartment,
    pipe = emptyPipeline,
    notes = emptyNotes,
  ) {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    http.expectOne('/api/products').flush(products);
    http.expectOne('/api/department').flush(dept);
    http.expectOne('/api/pipeline').flush(pipe);
    http.expectOne('/api/release-notes').flush(notes);
    http.expectOne('/api/journey').flush(journey);
    fixture.detectChanges();
    return fixture;
  }

  /** The five reads a reload makes, in the order the component issues them. */
  function reload(
    journey: JourneyView = { items: [], gitHubAvailable: true, gitHubError: null },
  ) {
    http.expectOne('/api/products').flush(emptyProducts);
    http.expectOne('/api/department').flush(emptyDepartment);
    http.expectOne('/api/pipeline').flush(emptyPipeline);
    http.expectOne('/api/release-notes').flush(emptyNotes);
    http.expectOne('/api/journey').flush(journey);
  }

  /**
   * Opens a view in the main area. The sections are no longer stacked on one page, so a test
   * about the pipeline or the release notes opens that view first — the same click the owner
   * makes. Nothing is re-fetched: every view's data is already loaded.
   */
  function show(fixture: ComponentFixture<AppComponent>, view: ViewName) {
    fixture.componentInstance.view.set(view);
    fixture.detectChanges();
  }

  afterEach(() => http.verify());

  it('loads all three views on start', () => {
    const fixture = create({ items: [item()], gitHubAvailable: true, gitHubError: null });
    expect(fixture.componentInstance.visibleItems().length).toBe(1);
    expect(fixture.componentInstance.loading()).toBeFalse();
  });

  // The distinction the whole gitHubAvailable flag exists for. Rendering an empty list here would
  // tell the owner there is no work, when the truth is that nothing could be asked.
  it('says GitHub is unreachable instead of showing an empty list', () => {
    const fixture = create({
      items: [],
      gitHubAvailable: false,
      gitHubError: 'could not resolve host: github.com',
    });

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Could not reach GitHub');
    expect(text).toContain('missing — not empty');
    expect(text).toContain('could not resolve host: github.com');
  });

  it('shows unfinished work first', () => {
    const fixture = create({
      items: [item({ id: 'a', furthest: 'Shipped' }), item({ id: 'b', furthest: 'Analyze' })],
      gitHubAvailable: true,
      gitHubError: null,
    });

    expect(fixture.componentInstance.visibleItems().map((i) => i.id)).toEqual(['b', 'a']);
    expect(fixture.componentInstance.unfinishedCount()).toBe(1);
  });

  // A spec marked Shipped with no pull requests must not read as done. The stage is reached but
  // stranded, and the UI has to distinguish the two.
  it('marks a stage reached out of order as stranded, not complete', () => {
    const stranded = item({
      furthest: 'Analyze',
      stages: [
        { stage: 'Request', reached: true, evidence: 'issue #24', caveat: null },
        { stage: 'Analyze', reached: true, evidence: 'spec', caveat: null },
        { stage: 'Build', reached: false, evidence: 'no pull requests reference this', caveat: null },
        { stage: 'Verify', reached: false, evidence: 'nothing to verify', caveat: null },
        { stage: 'Shipped', reached: true, evidence: 'says Shipped', caveat: null },
      ],
    });
    const fixture = create({ items: [stranded], gitHubAvailable: true, gitHubError: null });
    const c = fixture.componentInstance;

    expect(c.isReached(stranded, 'Shipped')).toBeFalse();
    expect(c.isStranded(stranded, 'Shipped')).toBeTrue();
    expect(c.isStranded(stranded, 'Analyze')).toBeFalse();
  });

  it('filters by product and resets the expanded row', () => {
    const fixture = create({
      items: [item({ id: 'a', product: 'songs' }), item({ id: 'b', product: 'waitlist' })],
      gitHubAvailable: true,
      gitHubError: null,
    });
    const c = fixture.componentInstance;

    c.toggle('a');
    expect(c.expanded()).toBe('a');

    c.select('waitlist');

    // The notes are grouped server-side, so selecting a product re-asks for them scoped to it.
    // Filtering them in the client would mean keeping a second copy of the server's grouping.
    const scoped = http.expectOne('/api/release-notes?product=waitlist');
    expect(scoped.request.urlWithParams).toBe('/api/release-notes?product=waitlist');
    scoped.flush(emptyNotes);

    // The panel reads that product's CLAUDE.md and needs the GitHub snapshot, so it is asked for
    // only on selection rather than for every product on load.
    http.expectOne('/api/products/waitlist').flush(emptyPanel);

    expect(c.visibleItems().map((i) => i.id)).toEqual(['b']);
    expect(c.expanded()).toBeNull();
  });

  // A capped run list means an old merge legitimately has no run. "no run found" is the honest
  // label; "failed" would be a lie.
  it('labels a missing run as not found rather than failed', () => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });
    const c = fixture.componentInstance;

    expect(c.runLabel(null)).toBe('no run found');
    expect(c.runClass(null)).toBe('unknown');
    expect(c.runClass('failure')).toBe('bad');
    expect(c.runClass('success')).toBe('ok');
    expect(c.runClass('pending')).toBe('warn');
  });

  it('shows the caveat for a stage that has one', () => {
    const fixture = create({ items: [item()], gitHubAvailable: true, gitHubError: null });
    const c = fixture.componentInstance;

    expect(c.caveats(item())).toContain('`main` has no branch protection');
  });

  // A draft exists only on this machine. If it looked like an issue, the owner would wait for a
  // process that cannot see it.
  it('badges a draft as not being on GitHub', () => {
    const fixture = create({ items: [draft()], gitHubAvailable: true, gitHubError: null });

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('DRAFT');
    expect(fixture.componentInstance.visibleItems()[0].furthest).toBe('Request');
  });

  it('posts the typed draft and reloads rather than inventing its stages', () => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });
    const c = fixture.componentInstance;

    c.openForm();
    c.formTitle.set('search breaks on an apostrophe');
    c.formBody.set("Searching for O'Brien returns nothing.");
    c.formProduct.set('songs');
    c.formKind.set('bug');
    c.submitDraft();

    const post = http.expectOne('/api/drafts');
    expect(post.request.body).toEqual({
      title: 'search breaks on an apostrophe',
      body: "Searching for O'Brien returns nothing.",
      product: 'songs',
      kind: 'bug',
    });
    post.flush({}, { status: 201, statusText: 'Created' });

    // The reload is the point: the stages come from the server, never from here.
    reload({ items: [draft()], gitHubAvailable: true, gitHubError: null });
    fixture.detectChanges();

    expect(c.formOpen()).toBeFalse();
    expect(c.formTitle()).toBe('');
  });

  it("shows the server's own reason when a draft is refused", () => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });
    const c = fixture.componentInstance;

    c.openForm();
    c.submitDraft();
    http.expectOne('/api/drafts').flush(
      { error: 'a title is required' },
      { status: 400, statusText: 'Bad Request' },
    );

    expect(c.formError()).toBe('a title is required');
    expect(c.formOpen()).toBeTrue();
    expect(c.saving()).toBeFalse();
  });

  // Labels are reported, never created. Swallowing this would make the owner think the issue was
  // labelled when it was not.
  it('reports labels the repository does not have', () => {
    const fixture = create({ items: [draft()], gitHubAvailable: true, gitHubError: null });
    const c = fixture.componentInstance;

    c.promote(draft());
    http.expectOne('/api/drafts/1/promote').flush({
      ok: true,
      draft: null,
      issueNumber: 111,
      error: null,
      skippedLabels: ['product:songs', 'type:bug'],
    });

    reload();
    fixture.detectChanges();

    expect(c.promoteNote()).toContain('product:songs');
    expect(c.promoteNote()).toContain('#111');
    expect(c.busyDraft()).toBeNull();
  });

  it('surfaces a refused promote and does not reload', () => {
    const fixture = create({ items: [draft()], gitHubAvailable: true, gitHubError: null });
    const c = fixture.componentInstance;

    c.promote(draft());
    http.expectOne('/api/drafts/1/promote').flush(
      { ok: false, draft: null, issueNumber: null, error: 'already promoted to issue #42', skippedLabels: [] },
      { status: 409, statusText: 'Conflict' },
    );

    expect(c.promoteNote()).toContain('already promoted to issue #42');
  });

  it('does nothing for an item that is not a draft', () => {
    const fixture = create({ items: [item()], gitHubAvailable: true, gitHubError: null });

    fixture.componentInstance.promote(item());
    fixture.componentInstance.deleteDraft(item());
    // http.verify() in afterEach is the assertion: no request may have been made.
    expect(fixture.componentInstance.busyDraft()).toBeNull();
  });

  // ---- slice 3: the pipeline and the release notes ---------------------------------------

  // A run that has not finished is its own state. Rendering it as an unknown result reads like a
  // problem, which is the opposite of what is happening.
  it('shows a running workflow as running, not as an unknown result', () => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });
    const c = fixture.componentInstance;

    expect(c.runStateLabel({ result: null, running: true })).toBe('running');
    expect(c.runStateClass({ result: null, running: true })).toBe('warn');
    expect(c.runStateLabel({ result: 'success', running: false })).toBe('success');
    expect(c.runStateClass({ result: 'failure', running: false })).toBe('bad');
    expect(c.runStateLabel({ result: null, running: false })).toBe('no result');
  });

  it('renders the run window and the eval gate rather than summarising them', () => {
    const fixture = create(
      { items: [], gitHubAvailable: true, gitHubError: null },
      emptyProducts,
      emptyDepartment,
      {
        ...emptyPipeline,
        workflows: [
          {
            name: 'CI',
            latest: {
              workflow: 'CI',
              result: 'failure',
              running: false,
              branch: 'main',
              sha: 'a1',
              title: 'feat: x',
              url: 'https://example.test/run',
              createdAt: null,
            },
            recent: [],
            passed: 3,
            failed: 1,
            running: 0,
          },
        ],
        evalGate: {
          workflow: 'Evals (golden tasks)',
          result: 'success',
          running: false,
          branch: 'main',
          sha: 'a1',
          title: 'feat: x',
          url: null,
          createdAt: null,
        },
      },
    );

    show(fixture, 'pipeline');
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    // The branch is part of the claim: "success" alone would read as "green on main".
    expect(text).toContain('eval gate: success');
    expect(text).toContain('on main');
    expect(text).toContain("GitHub's most recent 40 runs");
    expect(text).toContain('3 passed');
  });

  it('says the eval gate has no recent run rather than leaving it blank', () => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });

    show(fixture, 'pipeline');
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('eval gate: no recent run');
    expect(fixture.componentInstance.pipeline()!.evalGate).toBeNull();
  });

  it('groups the notes and shows an unconventional title rather than guessing it', () => {
    const entry = {
      number: 94,
      title: 'Bump the all group with 5 updates',
      subject: 'Bump the all group with 5 updates',
      scope: null,
      kind: 'Unlabelled' as const,
      url: 'https://example.test/94',
      mergedAt: null,
      products: ['example-app'],
      specNumber: null,
      runResult: null,
    };
    const fixture = create(
      { items: [], gitHubAvailable: true, gitHubError: null },
      emptyProducts,
      emptyDepartment,
      emptyPipeline,
      { ...emptyNotes, unlabelled: [entry], total: 1 },
    );
    const c = fixture.componentInstance;

    const groups = c.noteGroups().filter((g) => g.entries.length > 0);
    expect(groups.length).toBe(1);
    expect(groups[0].label).toContain('not guessed');

    show(fixture, 'releases');
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Bump the all group with 5 updates');
    // Null is "no run in the window", not a failure. Same rule as the journey view.
    expect(text).toContain('no run found');
  });

  it('says why these notes are not a release', () => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });

    show(fixture, 'releases');
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('no git tag');
  });

  // ---- slice 4: the product panel and the eval gate ---------------------------------------

  // "No CLAUDE.md", "no hard-rules section" and "a section with nothing in it" are three
  // different facts, and none of them is "this product has no rules".
  it('says why there are no hard rules instead of showing none', () => {
    const fixture = create(
      { items: [], gitHubAvailable: true, gitHubError: null },
      { products: [{ ...product('waitlist') }], orphans: [] },
    );

    fixture.componentInstance.select('waitlist');
    http.expectOne('/api/release-notes?product=waitlist').flush(emptyNotes);
    http.expectOne('/api/products/waitlist').flush({
      ...emptyPanel,
      rulesState: `this product's CLAUDE.md has no "Hard rules" section`,
    });
    fixture.detectChanges();

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('no "Hard rules" section');
  });

  it('shows the rules read from the file and where they came from', () => {
    const fixture = create(
      { items: [], gitHubAvailable: true, gitHubError: null },
      { products: [{ ...product('songs') }], orphans: [] },
    );

    fixture.componentInstance.select('songs');
    http.expectOne('/api/release-notes?product=songs').flush(emptyNotes);
    http.expectOne('/api/products/songs').flush({
      ...emptyPanel,
      name: 'songs',
      rules: [{ headline: 'Never let a test call the live iTunes API.', detail: 'An outage would break CI.' }],
      rulesState: '1 rules from CLAUDE.md',
      rulesPath: 'products/songs/CLAUDE.md',
      openPulls: [{ number: 41, title: 'open work', url: 'u41', createdAt: null }],
      mergedCount: 7,
    });
    fixture.detectChanges();

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('live iTunes API');
    expect(text).toContain('products/songs/CLAUDE.md');
    expect(text).toContain('1 open');
    expect(text).toContain('7 merged');
  });

  // The suite takes seconds. Running it on load would make every refresh a denial of service
  // against the owner's own machine.
  it('does not run the eval suite until it is asked to, and says what it costs', () => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });

    expect(fixture.componentInstance.evals()).toBeNull();
    // http.verify() in afterEach asserts no /api/evals/run was issued.

    // Measured at 2m40s. A button that said nothing would leave a spinner to explain it.
    show(fixture, 'pipeline');
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('~3 min');
  });

  it('shows the failing tasks and not the passing ones', () => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });
    const c = fixture.componentInstance;

    c.runEvals();
    const request = http.expectOne('/api/evals/run');
    expect(request.request.method).toBe('POST');
    request.flush({
      ran: true,
      total: 32,
      passed: 31,
      failed: 1,
      passRatePct: 96,
      tasks: [
        { task: 'GT-024-spec-status', status: 'fail', detail: '009 has no Status:' },
        { task: 'GT-027-restore-test-exists', status: 'pass', detail: 'ok' },
      ],
      error: null,
      at: '2026-12-02T12:00:00Z',
    } satisfies EvalRun);
    fixture.detectChanges();

    expect(c.evalFailures().map((t) => t.task)).toEqual(['GT-024-spec-status']);
    show(fixture, 'pipeline');
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('31 of 32 passed (96%)');
    expect(text).toContain('009 has no Status:');
    expect(text).not.toContain('GT-027-restore-test-exists');
    expect(c.evalsRunning()).toBeFalse();
  });

  // "Could not run" is not "ran and found nothing wrong".
  it('reports a suite that could not run rather than a pass', () => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });
    const c = fixture.componentInstance;

    c.runEvals();
    http.expectOne('/api/evals/run').flush(
      {
        ran: false, total: 0, passed: 0, failed: 0, passRatePct: 0, tasks: [],
        error: 'bash was not found', at: '2026-12-02T12:00:00Z',
      },
      { status: 503, statusText: 'Service Unavailable' },
    );
    fixture.detectChanges();

    expect(c.evals()!.ran).toBeFalse();
    show(fixture, 'pipeline');
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('could not be run');
    expect(text).toContain('bash was not found');
    expect(c.evalsRunning()).toBeFalse();
  });

  // The views are a switch over data that is already loaded, not five separate pages. Worth
  // pinning both halves: that the other view's content really is out of the document (otherwise
  // the split is decorative), and that opening one issues no request (otherwise every click
  // would re-shell out to `gh`).
  it('shows one view at a time without re-fetching anything', () => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });
    const read = () => (fixture.nativeElement as HTMLElement).textContent ?? '';

    expect(read()).not.toContain('eval gate');

    show(fixture, 'pipeline');
    expect(read()).toContain('eval gate');
    expect(read()).not.toContain('Add a task or bug');
    // http.verify() in afterEach fails if switching asked the server for anything.
  });

  // A product with nothing open shows no number at all. A column of zeroes reads as a broken
  // fetch, and shipped work is not what the count is for.
  it('counts only unfinished items against each product', () => {
    const fixture = create({
      items: [
        item({ id: 'a', product: 'songs', furthest: 'Build' }),
        item({ id: 'b', product: 'songs', furthest: 'Shipped' }),
        item({ id: 'c', product: 'waitlist', furthest: 'Shipped' }),
      ],
      gitHubAvailable: true,
      gitHubError: null,
    });

    expect(fixture.componentInstance.openByProduct()).toEqual({ songs: 1 });
    expect(fixture.componentInstance.totalUnfinished()).toBe(1);
  });

  // The PRs column claims one state for several runs. A capped run list means `null` is "no run
  // in the window", so the one thing that must never happen is a row with an unknown run
  // reported as green — and the one below it, a failure hidden by a success.
  it('never calls the checks green when a run is missing, or when one failed', () => {
    const fixture = create({
      items: [item({ pulls: [{ number: 1, title: 't', url: null, merged: true, runConclusion: null }] })],
      gitHubAvailable: true,
      gitHubError: null,
    });
    const c = fixture.componentInstance;

    expect(c.checks(item({ pulls: [] }))).toBeNull();
    expect(c.checks(item({ pulls: [{ number: 1, title: 't', url: null, merged: true, runConclusion: 'success' }] }))).toBe('success');
    expect(c.checks(item({ pulls: [{ number: 1, title: 't', url: null, merged: true, runConclusion: 'success' }, { number: 2, title: 't', url: null, merged: true, runConclusion: null }] }))).toBeNull();
    expect(c.checks(item({ pulls: [{ number: 1, title: 't', url: null, merged: true, runConclusion: 'success' }, { number: 2, title: 't', url: null, merged: true, runConclusion: 'failure' }] }))).toBe('failure');
    expect(c.checks(item({ pulls: [{ number: 1, title: 't', url: null, merged: true, runConclusion: 'pending' }, { number: 2, title: 't', url: null, merged: true, runConclusion: 'mixed' }] }))).toBe('failure');
    expect(c.checks(item({ pulls: [{ number: 1, title: 't', url: null, merged: true, runConclusion: 'success' }, { number: 2, title: 't', url: null, merged: true, runConclusion: 'pending' }] }))).toBe('pending');

    // With nothing found the row draws no dot at all. A grey one on every row reads as a verdict,
    // and an open pull request never has a conclusion here by construction.
    expect(fixture.nativeElement.querySelector('.prs .run')).toBeNull();
  });

  it('tells the owner how to start the API when it is not running', () => {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    http.expectOne('/api/products').error(new ProgressEvent('error'), { status: 0 });
    http.expectOne('/api/department').flush(emptyDepartment);
    http.expectOne('/api/pipeline').flush(emptyPipeline);
    http.expectOne('/api/release-notes').flush(emptyNotes);
    http.expectOne('/api/journey').error(new ProgressEvent('error'), { status: 0 });
    fixture.detectChanges();

    expect(fixture.componentInstance.loadError()).toContain('dotnet run');
    expect(fixture.componentInstance.loading()).toBeFalse();
  });
  // ---- spec 011: the page refreshes itself ----------------------------------------------
  //
  // The complaint these pin is that the dashboard was a snapshot: CI moved, the screen did not,
  // and nothing on it admitted how old it was.

  it('re-reads on a timer without raising the full-page loading state', fakeAsync(() => {
    const fixture = create({ items: [item()], gitHubAvailable: true, gitHubError: null });
    const first = fixture.componentInstance.lastUpdated();

    tick(REFRESH_MS);
    expect(fixture.componentInstance.loading()).toBeFalse();
    reload({ items: [item(), item({ id: 'issue-25' })], gitHubAvailable: true, gitHubError: null });
    fixture.detectChanges();
    expect(fixture.componentInstance.visibleItems().length).toBe(2);
    expect(fixture.componentInstance.lastUpdated()).not.toBe(first);
    // Destroyed inside the test: `takeUntilDestroyed` ends the interval here, where this test
    // still owns the clock. Left to teardown, the timer fires one more unflushable round of
    // reads after the body has finished and http.verify() reports five stray requests.
    fixture.destroy();
    discardPeriodicTasks();
  }));

  // Each tick costs three `gh` process spawns on the server. A tab forgotten in the background
  // must not pay that all afternoon.
  it('does not poll while the tab is hidden', fakeAsync(() => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });
    spyOnProperty(document, 'visibilityState', 'get').and.returnValue('hidden');

    tick(REFRESH_MS * 3);

    // http.verify() in afterEach is the assertion: a request here would fail it.
    expect(http.match(() => true).length).toBe(0);
    // Destroyed inside the test: `takeUntilDestroyed` ends the interval here, where this test
    // still owns the clock. Left to teardown, the timer fires one more unflushable round of
    // reads after the body has finished and http.verify() reports five stray requests.
    fixture.destroy();
    discardPeriodicTasks();
  }));

  // Promote reloads when it finishes, so a tick landing on top of it would only race its own
  // load() — and the second answer to arrive would win for no reason.
  it('does not poll while a promote is in flight', fakeAsync(() => {
    const fixture = create({ items: [draft()], gitHubAvailable: true, gitHubError: null });
    fixture.componentInstance.promote(draft());
    const promote = http.expectOne('/api/drafts/1/promote');

    tick(REFRESH_MS);
    expect(http.match('/api/journey').length).toBe(0);

    promote.flush({ ok: true, draft: null, issueNumber: 130, error: null, skippedLabels: [] });
    reload();
    // Destroyed inside the test: `takeUntilDestroyed` ends the interval here, where this test
    // still owns the clock. Left to teardown, the timer fires one more unflushable round of
    // reads after the body has finished and http.verify() reports five stray requests.
    fixture.destroy();
    discardPeriodicTasks();
  }));

  it('keeps the open form and its text through a tick', fakeAsync(() => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });
    const c = fixture.componentInstance;
    c.openForm();
    c.formTitle.set('half a thought');

    tick(REFRESH_MS);
    reload();
    fixture.detectChanges();

    expect(c.formOpen()).toBeTrue();
    expect(c.formTitle()).toBe('half a thought');
    // Destroyed inside the test: `takeUntilDestroyed` ends the interval here, where this test
    // still owns the clock. Left to teardown, the timer fires one more unflushable round of
    // reads after the body has finished and http.verify() reports five stray requests.
    fixture.destroy();
    discardPeriodicTasks();
  }));

  it('stamps the update time only once a read has landed', () => {
    const fixture = TestBed.createComponent(AppComponent);
    fixture.detectChanges();
    expect(fixture.componentInstance.lastUpdated()).toBeNull();

    http.expectOne('/api/products').flush(emptyProducts);
    http.expectOne('/api/department').flush(emptyDepartment);
    http.expectOne('/api/pipeline').flush(emptyPipeline);
    http.expectOne('/api/release-notes').flush(emptyNotes);
    http.expectOne('/api/journey').flush({ items: [], gitHubAvailable: true, gitHubError: null });
    fixture.detectChanges();

    expect(fixture.componentInstance.lastUpdated()).not.toBeNull();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('updated');
  });

  // Without the invalidate, a click inside the server's cache minute re-renders the same numbers,
  // which is the complaint rather than the fix.
  it('clears the server cache before re-reading when Refresh is clicked', () => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });
    fixture.nativeElement.querySelector('button.refresh').click();

    http.expectOne({ method: 'POST', url: '/api/refresh' }).flush({ invalidated: true });
    reload();
    fixture.detectChanges();

    expect(fixture.componentInstance.loading()).toBeFalse();
  });

  // Stale-but-shown beats a button that does nothing because a cache could not be cleared.
  it('still re-reads when the cache could not be cleared', () => {
    const fixture = create({ items: [], gitHubAvailable: true, gitHubError: null });
    fixture.componentInstance.refresh();

    http.expectOne('/api/refresh').error(new ProgressEvent('error'), { status: 500 });
    reload();

    expect(fixture.componentInstance.lastUpdated()).not.toBeNull();
  });
});
