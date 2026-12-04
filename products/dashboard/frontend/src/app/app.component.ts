import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { filter, interval } from 'rxjs';
import {
  DashboardService,
  DepartmentState,
  EvalRun,
  EvalTask,
  JourneyItem,
  JourneyView,
  PipelineView,
  ProductPanel,
  ProductsView,
  ReleaseEntry,
  ReleaseNotesView,
  STAGE_ORDER,
  StageName,
} from './dashboard.service';

/**
 * The main area shows one view at a time. Every view's data is already loaded, so switching is
 * free and nothing re-fetches — the sections used to be stacked on one page, which is accurate
 * but unreadable once there is more than a handful of each.
 */
export type ViewName = 'work' | 'pipeline' | 'releases' | 'department';

/**
 * How often the page re-reads itself. 60s because that is the server's GitHub cache TTL
 * (`GitHubReader.Ttl`): polling faster would re-serve the same cached snapshot, so the screen
 * would not update any sooner while each tick still cost three `gh` process spawns once the
 * cache expired. One minute is this view's honest resolution, which is why `lastUpdated` is on
 * screen rather than implied.
 */
export const REFRESH_MS = 60_000;

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './app.component.html',
  styleUrl: './app.component.scss',
})
export class AppComponent {
  private readonly api = inject(DashboardService);

  readonly stageOrder = STAGE_ORDER;

  readonly view = signal<ViewName>('work');
  readonly views: { id: ViewName; label: string }[] = [
    { id: 'work', label: 'Work' },
    { id: 'pipeline', label: 'Pipeline' },
    { id: 'releases', label: 'Releases' },
    { id: 'department', label: 'Department' },
  ];

  readonly products = signal<ProductsView | null>(null);
  readonly journey = signal<JourneyView | null>(null);
  readonly department = signal<DepartmentState | null>(null);
  readonly pipeline = signal<PipelineView | null>(null);
  readonly notes = signal<ReleaseNotesView | null>(null);
  readonly panel = signal<ProductPanel | null>(null);
  readonly evals = signal<EvalRun | null>(null);
  readonly evalsRunning = signal(false);

  /** Null means every product. */
  readonly selected = signal<string | null>(null);
  readonly expanded = signal<string | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly loading = signal(true);

  /**
   * When the last read landed — not when it was asked for. Null until the first one lands, so the
   * header says nothing rather than claiming a time it does not have.
   */
  readonly lastUpdated = signal<Date | null>(null);

  /**
   * A read is in flight. Separate from `loading`, which is the full-page state a timer tick
   * deliberately does not raise: without this a slow `gh` would let ticks pile up on each other.
   */
  private readonly fetching = signal(false);

  // ---- the add-item form -----------------------------------------------------------------
  readonly formOpen = signal(false);
  readonly formTitle = signal('');
  readonly formBody = signal('');
  readonly formProduct = signal('');
  readonly formKind = signal('feature');
  readonly formError = signal<string | null>(null);
  readonly saving = signal(false);

  /** Set after a promote, so the owner sees which labels the repository does not have. */
  readonly promoteNote = signal<string | null>(null);
  readonly busyDraft = signal<number | null>(null);

  constructor() {
    this.load();

    // Quiet ticks, so the panels never blank and the form, the expanded row and `promoteNote`
    // survive. `interval` rather than `setInterval` so the subscription dies with the component.
    interval(REFRESH_MS)
      .pipe(
        filter(() => this.canTick()),
        takeUntilDestroyed(),
      )
      .subscribe(() => this.load({ quiet: true }));
  }

  /**
   * Whether a timer tick may fetch. Hidden tab: each tick spawns three `gh` processes server-side,
   * and a dashboard forgotten in a background tab must not do that all afternoon. A write in
   * flight: promote, delete and submit all reload when they finish, so a tick would only race
   * their own `load()`.
   */
  private canTick(): boolean {
    return (
      document.visibilityState === 'visible' &&
      !this.fetching() &&
      !this.saving() &&
      this.busyDraft() === null
    );
  }

  /** Re-reads everything. `quiet` is a timer tick: no full-page loading state. */
  load(options: { quiet?: boolean } = {}): void {
    this.fetching.set(true);
    if (!options.quiet) this.loading.set(true);
    this.loadError.set(null);

    // Three independent reads. A failure in one must not blank the other two, so each sets its
    // own error rather than sharing one subscription.
    this.api.products().subscribe({
      next: (v) => this.products.set(v),
      error: (e) => this.loadError.set(this.describe(e)),
    });
    this.api.department().subscribe({
      next: (v) => this.department.set(v),
      error: (e) => this.loadError.set(this.describe(e)),
    });
    this.api.pipeline().subscribe({
      next: (v) => this.pipeline.set(v),
      error: (e) => this.loadError.set(this.describe(e)),
    });
    // Scoped to the selected product, so switching tabs reloads these rather than filtering a
    // list the client would then have to keep in step with the server's grouping.
    this.api.releaseNotes(this.selected() ?? undefined).subscribe({
      next: (v) => this.notes.set(v),
      error: (e) => this.loadError.set(this.describe(e)),
    });
    // Last of the five to land, so this is where "updated" is stamped and the in-flight flag
    // cleared. A failure leaves the panels holding the data they had: an error is shown, nothing
    // is emptied, and the stamp is left at the last read that actually succeeded.
    this.api.journey().subscribe({
      next: (v) => {
        this.journey.set(v);
        this.lastUpdated.set(new Date());
        this.loading.set(false);
        this.fetching.set(false);
      },
      error: (e) => {
        this.loadError.set(this.describe(e));
        this.loading.set(false);
        this.fetching.set(false);
      },
    });
  }

  /**
   * The Refresh button. Clears the server's cached GitHub snapshot first, so a click always asks
   * GitHub — without it a refresh inside the cache's minute would re-render the same numbers,
   * which is the complaint this is answering. It shows the loading state on purpose: a button
   * that looks inert for two seconds reads as broken.
   *
   * The reads run even if the invalidate call fails: stale-but-shown beats a button that does
   * nothing because a cache could not be cleared.
   */
  refresh(): void {
    if (this.fetching()) return;
    this.fetching.set(true);
    this.api.refresh().subscribe({
      next: () => this.load(),
      error: () => this.load(),
    });
  }

  /** Items for the selected product, furthest-along last so the unfinished work reads first. */
  readonly visibleItems = computed<JourneyItem[]>(() => {
    const all = this.journey()?.items ?? [];
    const product = this.selected();
    const items = product ? all.filter((i) => i.product === product) : all;
    return [...items].sort(
      (a, b) => this.stageIndex(a.furthest) - this.stageIndex(b.furthest),
    );
  });

  readonly unfinishedCount = computed(
    () => this.visibleItems().filter((i) => i.furthest !== 'Shipped').length,
  );

  /**
   * Unfinished items per product, for the rail. A count of nothing is left blank rather than
   * shown as `0`: a column of zeroes reads as a broken fetch, and the empty state says it better.
   */
  readonly openByProduct = computed<Record<string, number>>(() => {
    const counts: Record<string, number> = {};
    for (const i of this.journey()?.items ?? []) {
      if (i.furthest !== 'Shipped') counts[i.product] = (counts[i.product] ?? 0) + 1;
    }
    return counts;
  });

  readonly totalUnfinished = computed(
    () => (this.journey()?.items ?? []).filter((i) => i.furthest !== 'Shipped').length,
  );

  openForm(): void {
    this.formOpen.set(true);
    this.formError.set(null);
    // Pre-fill from the tab the owner is looking at; they asked for "a task against this product".
    this.formProduct.set(this.selected() ?? this.products()?.products?.[0]?.name ?? '');
  }

  closeForm(): void {
    this.formOpen.set(false);
    this.formError.set(null);
  }

  submitDraft(): void {
    if (this.saving()) return;
    this.saving.set(true);
    this.formError.set(null);

    this.api
      .createDraft({
        title: this.formTitle(),
        body: this.formBody(),
        product: this.formProduct(),
        kind: this.formKind(),
      })
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.formOpen.set(false);
          this.formTitle.set('');
          this.formBody.set('');
          // Reload rather than splice the new draft in: the journey view derives its stages
          // server-side, and inventing them here is how a UI starts disagreeing with the data.
          this.load();
        },
        error: (e) => {
          this.saving.set(false);
          this.formError.set(this.apiError(e));
        },
      });
  }

  promote(item: JourneyItem): void {
    if (item.draftId === null || this.busyDraft() !== null) return;
    this.busyDraft.set(item.draftId);
    this.promoteNote.set(null);

    this.api.promoteDraft(item.draftId).subscribe({
      next: (result) => {
        this.busyDraft.set(null);
        if (!result.ok) {
          this.promoteNote.set(result.error ?? 'The draft could not be promoted.');
          return;
        }
        if (result.skippedLabels.length > 0) {
          this.promoteNote.set(
            `Issue #${result.issueNumber} created. These labels do not exist on the repository and ` +
              `were not applied: ${result.skippedLabels.join(', ')}.`,
          );
        }
        this.load();
      },
      error: (e) => {
        this.busyDraft.set(null);
        this.promoteNote.set(this.apiError(e));
      },
    });
  }

  deleteDraft(item: JourneyItem): void {
    if (item.draftId === null || this.busyDraft() !== null) return;
    this.busyDraft.set(item.draftId);
    this.promoteNote.set(null);

    this.api.deleteDraft(item.draftId).subscribe({
      next: () => {
        this.busyDraft.set(null);
        this.load();
      },
      error: (e) => {
        this.busyDraft.set(null);
        this.promoteNote.set(this.apiError(e));
      },
    });
  }

  select(product: string | null): void {
    this.selected.set(product);
    this.expanded.set(null);
    this.panel.set(null);
    // Asked for only when a product is selected: it reads that product's CLAUDE.md and needs the
    // GitHub snapshot, neither of which the product list itself touches.
    if (product) {
      this.api.productPanel(product).subscribe({
        next: (v) => this.panel.set(v),
        error: (e) => this.loadError.set(this.describe(e)),
      });
    }
    // The notes are grouped server-side for one product, so they have to be asked for again.
    this.api.releaseNotes(product ?? undefined).subscribe({
      next: (v) => this.notes.set(v),
      error: (e) => this.loadError.set(this.describe(e)),
    });
  }

  /**
   * Runs the suite. Never on load: measured at 2m40s on Windows, and the button says so before
   * the click rather than leaving a spinner to explain it.
   */
  runEvals(): void {
    if (this.evalsRunning()) return;
    this.evalsRunning.set(true);
    this.api.runEvals().subscribe({
      next: (v) => {
        this.evalsRunning.set(false);
        this.evals.set(v);
      },
      error: (e) => {
        this.evalsRunning.set(false);
        // A 503 carries the suite's own reason for not running, which is the useful part.
        const body = (e as { error?: EvalRun }).error;
        this.evals.set(
          body && typeof body.ran === 'boolean'
            ? body
            : {
                ran: false,
                total: 0,
                passed: 0,
                failed: 0,
                passRatePct: 0,
                tasks: [],
                error: this.describe(e),
                at: new Date().toISOString(),
              },
        );
      },
    });
  }

  /** The failing tasks only. A list of 32 passes is noise; the one that failed is the news. */
  readonly evalFailures = computed<EvalTask[]>(
    () => this.evals()?.tasks.filter((t) => t.status !== 'pass') ?? [],
  );

  /** The four groups in a fixed order, empty ones dropped by the template. */
  readonly noteGroups = computed<{ label: string; entries: ReleaseEntry[] }[]>(() => {
    const n = this.notes();
    if (!n) return [];
    return [
      { label: 'Features', entries: n.features },
      { label: 'Fixes', entries: n.fixes },
      { label: 'Chores and housekeeping', entries: n.chores },
      { label: 'No conventional type — shown, not guessed', entries: n.unlabelled },
    ];
  });

  /** A finished run's class. `running` is its own state, not an unknown result. */
  runStateClass(run: { result: string | null; running: boolean }): string {
    if (run.running) return 'warn';
    return this.runClass(run.result);
  }

  runStateLabel(run: { result: string | null; running: boolean }): string {
    if (run.running) return 'running';
    return run.result ?? 'no result';
  }

  toggle(id: string): void {
    this.expanded.set(this.expanded() === id ? null : id);
  }

  stageIndex(stage: StageName): number {
    return this.stageOrder.indexOf(stage);
  }

  /** Whether a stage sits within the unbroken run from Request. */
  isReached(item: JourneyItem, stage: StageName): boolean {
    return this.stageIndex(stage) <= this.stageIndex(item.furthest);
  }

  /** A stage marked reached that sits beyond the furthest — a gap, and worth showing as one. */
  isStranded(item: JourneyItem, stage: StageName): boolean {
    const state = item.stages.find((s) => s.stage === stage);
    return !!state?.reached && !this.isReached(item, stage);
  }

  evidence(item: JourneyItem, stage: StageName): string {
    return item.stages.find((s) => s.stage === stage)?.evidence ?? '';
  }

  caveats(item: JourneyItem): string[] {
    return item.stages
      .filter((s) => s.caveat && this.isReached(item, s.stage))
      .map((s) => s.caveat as string);
  }

  /**
   * One conclusion for the row's pull requests, so the table can say whether the work behind an
   * item is green without expanding it. `null` from `gh` means "no run in the recent window", not
   * a failure — so a row holding one of those is never reported as green, and never as red either.
   */
  /** Hover text for the count: a bare `6` does not say how much of it is already in. */
  pullSummary(item: JourneyItem): string {
    const merged = item.pulls.filter((p) => p.merged).length;
    const n = item.pulls.length;
    return `${n} pull request${n === 1 ? '' : 's'}, ${merged} merged`;
  }

  checks(item: JourneyItem): string | null {
    const got = item.pulls.map((p) => p.runConclusion);
    if (got.length === 0) return null;
    if (got.includes('failure') || got.includes('mixed')) return 'failure';
    if (got.includes('pending')) return 'pending';
    return got.every((c) => c === 'success') ? 'success' : null;
  }

  runClass(conclusion: string | null): string {
    switch (conclusion) {
      case 'success':
        return 'ok';
      case 'failure':
        return 'bad';
      case 'pending':
        return 'warn';
      default:
        return 'unknown';
    }
  }

  /** `null` is "no run found", never "failed". The run list is capped, so old merges have none. */
  runLabel(conclusion: string | null): string {
    return conclusion ?? 'no run found';
  }

  /** The server's own reason, where it sent one. It names the field that was wrong. */
  private apiError(error: unknown): string {
    const e = error as { error?: { error?: string } };
    return e?.error?.error ?? this.describe(error);
  }

  private describe(error: unknown): string {
    const e = error as { status?: number; message?: string };
    if (e?.status === 0) {
      return 'The dashboard API is not running. Start it with `dotnet run` from products/dashboard/backend/src.';
    }
    return e?.message ?? 'The dashboard API could not be reached.';
  }
}
