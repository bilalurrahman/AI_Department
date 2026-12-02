import { TestBed } from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { DashboardService, STAGE_ORDER } from './dashboard.service';

describe('DashboardService', () => {
  let service: DashboardService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [HttpClientTestingModule] });
    service = TestBed.inject(DashboardService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for every product when none is selected', () => {
    service.journey().subscribe();
    const request = http.expectOne('/api/journey');
    // No query string at all, rather than product=undefined or an empty product=.
    expect(request.request.urlWithParams).toBe('/api/journey');
    request.flush({ items: [], gitHubAvailable: true, gitHubError: null });
  });

  // The product name reaches a query string. Encoding it here, not at the call sites, is what
  // keeps a name with a space or an ampersand from silently becoming a different request.
  it('encodes the product name', () => {
    service.journey('a product & more').subscribe();
    const request = http.expectOne('/api/journey?product=a%20product%20%26%20more');
    expect(request.request.url).toBe('/api/journey?product=a%20product%20%26%20more');
    request.flush({ items: [], gitHubAvailable: true, gitHubError: null });
  });

  it('uses relative, same-origin URLs', () => {
    service.products().subscribe();
    const request = http.expectOne('/api/products');
    expect(request.request.url.startsWith('/')).toBeTrue();
    request.flush({ products: [], orphans: [] });
  });

  it('posts a new draft and promotes by id', () => {
    service.createDraft({ title: 't', body: 'b', product: 'songs', kind: 'bug' }).subscribe();
    const post = http.expectOne('/api/drafts');
    expect(post.request.method).toBe('POST');
    post.flush({});

    service.promoteDraft(7).subscribe();
    const promote = http.expectOne('/api/drafts/7/promote');
    expect(promote.request.method).toBe('POST');
    promote.flush({ ok: true, draft: null, issueNumber: 1, error: null, skippedLabels: [] });

    service.deleteDraft(7).subscribe();
    const remove = http.expectOne('/api/drafts/7');
    expect(remove.request.method).toBe('DELETE');
    remove.flush(null);
  });

  it('encodes the product name on the release notes too', () => {
    service.releaseNotes('a product & more').subscribe();
    const request = http.expectOne('/api/release-notes?product=a%20product%20%26%20more');
    expect(request.request.url).toBe('/api/release-notes?product=a%20product%20%26%20more');
    request.flush({
      features: [], fixes: [], chores: [], unlabelled: [],
      total: 0, boundary: '', gitHubAvailable: true, gitHubError: null,
    });
  });

  // The order is the pipeline. The component derives "reached" from an index into it, so a
  // reordering here would silently change every item's rendered state.
  it('keeps the stage order the component indexes into', () => {
    expect(STAGE_ORDER).toEqual(['Request', 'Analyze', 'Build', 'Verify', 'Shipped']);
  });
});
