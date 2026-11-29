import { Component, OnInit, inject } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { JoinResult, StatusResult, WaitlistService } from './waitlist.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './app.component.html',
  styleUrl: './app.component.scss',
})
export class AppComponent implements OnInit {
  private readonly waitlist = inject(WaitlistService);

  // Join form state.
  email = '';
  referral = '';
  joining = false;
  joinError: string | null = null;
  result: JoinResult | null = null;

  // Status-lookup state.
  lookupCode = '';
  looking = false;
  lookupError: string | null = null;
  status: StatusResult | null = null;

  ngOnInit(): void {
    // Pre-fill the referral when arriving from a share link (/?ref=w-123).
    const ref = new URLSearchParams(window.location.search).get('ref');
    if (ref) {
      this.referral = ref;
    }
  }

  get shareLink(): string | null {
    return this.result ? `${window.location.origin}/?ref=${this.result.referralCode}` : null;
  }

  join(): void {
    this.joinError = null;
    this.result = null;
    const email = this.email.trim();
    if (!email) {
      this.joinError = 'Enter your email.';
      return;
    }
    this.joining = true;
    this.waitlist.join(email, this.referral.trim() || undefined).subscribe({
      next: (r) => {
        this.result = r;
        this.joining = false;
      },
      error: (e: HttpErrorResponse) => {
        this.joinError = e.status === 400 ? 'That email looks invalid.' : 'Could not join right now — try again.';
        this.joining = false;
      },
    });
  }

  lookup(): void {
    this.lookupError = null;
    this.status = null;
    const code = this.lookupCode.trim();
    if (!code) {
      this.lookupError = 'Enter your referral code.';
      return;
    }
    this.looking = true;
    this.waitlist.status(code).subscribe({
      next: (s) => {
        this.status = s;
        this.looking = false;
      },
      error: (e: HttpErrorResponse) => {
        this.lookupError = e.status === 404 ? 'No entry for that code.' : 'Lookup failed — try again.';
        this.looking = false;
      },
    });
  }
}
