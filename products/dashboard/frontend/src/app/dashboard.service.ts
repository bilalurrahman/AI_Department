import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

/** A spec header (`docs/specs/NNN-*.md`). */
export interface Spec {
  path: string;
  number: number;
  title: string;
  status: 'Draft' | 'Approved' | 'Shipped' | 'Unknown';
  product: string;
  /** False only for a spec written before `Ticket:` became required (GT-031). */
  hasTicketField: boolean;
  /** Null when the spec records `none (...)` — a real answer, not missing data. */
  ticketNumber: number | null;
  ticketNote: string | null;
}

export interface ProductView {
  name: string;
  path: string;
  hasBackend: boolean;
  hasFrontend: boolean;
  hasComposeStack: boolean;
  hasDatabase: boolean;
  hasRestoreTest: boolean;
  /** The dashboard itself: under products/ only to inherit CI (spec 008). */
  isDepartmentTool: boolean;
  specs: Spec[];
}

export interface ProductsView {
  products: ProductView[];
  /** Specs whose `Product:` matches no directory. Shown, never dropped. */
  orphans: Spec[];
}

export type StageName = 'Request' | 'Analyze' | 'Build' | 'Verify' | 'Shipped';

export const STAGE_ORDER: StageName[] = ['Request', 'Analyze', 'Build', 'Verify', 'Shipped'];

export interface StageState {
  stage: StageName;
  reached: boolean;
  /** What says so, with no inference added. */
  evidence: string;
  /** Why this stage proves less than its name suggests, where that is true. */
  caveat: string | null;
}

export interface PullRef {
  number: number;
  title: string;
  url: string | null;
  merged: boolean;
  /** `success` | `failure` | `pending` | `mixed`, or null for "no run in the recent window". */
  runConclusion: string | null;
}

export type DraftKind = 'Feature' | 'Bug' | 'Chore';

/** A request written down locally and not yet on GitHub. */
export interface Draft {
  id: number;
  title: string;
  body: string;
  product: string;
  kind: DraftKind;
  createdAt: string;
  /** Set once promoted. From then on GitHub owns the text, not this row. */
  issueNumber: number | null;
  promotedAt: string | null;
  promoted: boolean;
}

/** What the owner typed. The API validates it and returns the reason on refusal. */
export interface NewDraft {
  title: string;
  body: string;
  product: string;
  kind: string;
}

export interface PromoteResult {
  ok: boolean;
  draft: Draft | null;
  issueNumber: number | null;
  error: string | null;
  /** Labels that do not exist on the repository. Reported, never created. */
  skippedLabels: string[];
}

export interface JourneyItem {
  id: string;
  source: 'draft' | 'issue' | 'spec';
  issueNumber: number | null;
  title: string;
  product: string;
  spec: Spec | null;
  pulls: PullRef[];
  furthest: StageName;
  stages: StageState[];
  /** Set only for an un-promoted draft; it is what promote and delete need. */
  draftId: number | null;
}

export interface JourneyView {
  items: JourneyItem[];
  /**
   * False means the GitHub-derived parts are empty *because* the fetch failed. The UI must never
   * render that as "nothing there".
   */
  gitHubAvailable: boolean;
  gitHubError: string | null;
}

export interface ProgressCounts {
  done: number;
  partial: number;
  todo: number;
  total: number;
  /** Ticked items with no date. GT-022 keeps this at zero in CI. */
  undated: number;
}

export interface ChecklistItem {
  state: 'partial' | 'todo';
  text: string;
  date: string | null;
}

export interface DepartmentState {
  counts: ProgressCounts;
  unfinished: ChecklistItem[];
  goldenTasks: number;
  error: string | null;
}

/**
 * Talks to the dashboard API. URLs are same-origin and relative: `ng serve` goes through
 * proxy.conf.json, and a built bundle is served by the API itself.
 */
@Injectable({ providedIn: 'root' })
export class DashboardService {
  private readonly http = inject(HttpClient);

  products(): Observable<ProductsView> {
    return this.http.get<ProductsView>('/api/products');
  }

  journey(product?: string): Observable<JourneyView> {
    // encodeURIComponent, not string concatenation: the product name reaches a query string.
    const query = product ? `?product=${encodeURIComponent(product)}` : '';
    return this.http.get<JourneyView>(`/api/journey${query}`);
  }

  department(): Observable<DepartmentState> {
    return this.http.get<DepartmentState>('/api/department');
  }

  createDraft(input: NewDraft): Observable<Draft> {
    return this.http.post<Draft>('/api/drafts', input);
  }

  /** Creates the GitHub issue. Not idempotent — the server's guard is what makes a retry safe. */
  promoteDraft(id: number): Observable<PromoteResult> {
    return this.http.post<PromoteResult>(`/api/drafts/${id}/promote`, {});
  }

  deleteDraft(id: number): Observable<void> {
    return this.http.delete<void>(`/api/drafts/${id}`);
  }
}
