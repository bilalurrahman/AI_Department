import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { WaitlistService } from './waitlist.service';

describe('WaitlistService', () => {
  let service: WaitlistService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(WaitlistService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  it('omits ref from the body when no referral is given', () => {
    service.join('a@example.com').subscribe();
    const req = httpMock.expectOne('/waitlist');
    expect(req.request.body).toEqual({ email: 'a@example.com' });
    req.flush({ position: 1, referralCode: 'w-1', referrals: 0 });
  });

  it('url-encodes the code in the status path', () => {
    service.status('a/b weird').subscribe();
    const req = httpMock.expectOne('/waitlist/a%2Fb%20weird');
    expect(req.request.method).toBe('GET');
    req.flush({ position: 1, referrals: 0 });
  });

  it('gets the owner stats total', () => {
    service.stats().subscribe((r) => expect(r.total).toBe(42));
    const req = httpMock.expectOne('/waitlist/stats');
    expect(req.request.method).toBe('GET');
    req.flush({ total: 42 });
  });
});
