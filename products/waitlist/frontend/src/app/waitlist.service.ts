import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

/** Shapes returned by the Waitlist backend (products/waitlist/backend). */
export interface JoinResult {
  position: number;
  referralCode: string;
  referrals: number;
}

export interface StatusResult {
  position: number;
  referrals: number;
}

export interface StatsResult {
  total: number;
}

/**
 * Talks to the Waitlist API. URLs are same-origin and relative, so dev uses an ng-serve proxy and
 * prod is served behind the same host as the API. Never sends anything but the email + optional
 * referral code the user typed.
 */
@Injectable({ providedIn: 'root' })
export class WaitlistService {
  private readonly http = inject(HttpClient);

  join(email: string, referral?: string): Observable<JoinResult> {
    const body: { email: string; ref?: string } = { email };
    if (referral) {
      body.ref = referral;
    }
    return this.http.post<JoinResult>('/waitlist', body);
  }

  status(code: string): Observable<StatusResult> {
    return this.http.get<StatusResult>(`/waitlist/${encodeURIComponent(code)}`);
  }

  stats(): Observable<StatsResult> {
    return this.http.get<StatsResult>('/waitlist/stats');
  }
}
