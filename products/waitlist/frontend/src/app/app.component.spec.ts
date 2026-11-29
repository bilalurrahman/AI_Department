import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { AppComponent } from './app.component';

describe('AppComponent', () => {
  let httpMock: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [AppComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  it('creates the component', () => {
    const fixture = TestBed.createComponent(AppComponent);
    expect(fixture.componentInstance).toBeTruthy();
  });

  it('posts the join and renders the returned position + code', () => {
    const fixture = TestBed.createComponent(AppComponent);
    const c = fixture.componentInstance;
    c.email = ' a@example.com ';
    c.join();

    const req = httpMock.expectOne('/waitlist');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ email: 'a@example.com' }); // trimmed, no empty ref
    req.flush({ position: 1, referralCode: 'w-1', referrals: 0 });

    expect(c.result?.position).toBe(1);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('w-1');
    expect(el.textContent).toContain('#1');
  });

  it('includes the referral code when one is entered', () => {
    const fixture = TestBed.createComponent(AppComponent);
    const c = fixture.componentInstance;
    c.email = 'b@example.com';
    c.referral = 'w-1';
    c.join();

    const req = httpMock.expectOne('/waitlist');
    expect(req.request.body).toEqual({ email: 'b@example.com', ref: 'w-1' });
    req.flush({ position: 2, referralCode: 'w-2', referrals: 0 });
    expect(c.result?.position).toBe(2);
  });

  it('shows a friendly message on a 400 (invalid email)', () => {
    const fixture = TestBed.createComponent(AppComponent);
    const c = fixture.componentInstance;
    c.email = 'nope';
    c.join();
    httpMock.expectOne('/waitlist').flush({ error: 'bad' }, { status: 400, statusText: 'Bad Request' });
    expect(c.joinError).toContain('invalid');
    expect(c.result).toBeNull();
  });

  it('does not call the API when the email is blank', () => {
    const fixture = TestBed.createComponent(AppComponent);
    const c = fixture.componentInstance;
    c.email = '   ';
    c.join();
    httpMock.expectNone('/waitlist');
    expect(c.joinError).toContain('Enter your email');
  });

  it('looks up status by code and shows referrals', () => {
    const fixture = TestBed.createComponent(AppComponent);
    const c = fixture.componentInstance;
    c.lookupCode = 'w-1';
    c.lookup();

    const req = httpMock.expectOne('/waitlist/w-1');
    expect(req.request.method).toBe('GET');
    req.flush({ position: 1, referrals: 3 });
    expect(c.status?.referrals).toBe(3);
  });

  it('reports not-found on a 404 lookup', () => {
    const fixture = TestBed.createComponent(AppComponent);
    const c = fixture.componentInstance;
    c.lookupCode = 'w-nope';
    c.lookup();
    httpMock.expectOne('/waitlist/w-nope').flush(null, { status: 404, statusText: 'Not Found' });
    expect(c.lookupError).toContain('No entry');
  });
});
