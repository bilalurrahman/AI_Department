import { Component, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import {
  DashboardService,
  DepartmentState,
  JourneyItem,
  JourneyView,
  ProductsView,
  STAGE_ORDER,
  StageName,
} from './dashboard.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './app.component.html',
  styleUrl: './app.component.scss',
})
export class AppComponent {
  private readonly api = inject(DashboardService);

  readonly stageOrder = STAGE_ORDER;

  readonly products = signal<ProductsView | null>(null);
  readonly journey = signal<JourneyView | null>(null);
  readonly department = signal<DepartmentState | null>(null);

  /** Null means every product. */
  readonly selected = signal<string | null>(null);
  readonly expanded = signal<string | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly loading = signal(true);

  constructor() {
    this.load();
  }

  load(): void {
    this.loading.set(true);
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
    this.api.journey().subscribe({
      next: (v) => {
        this.journey.set(v);
        this.loading.set(false);
      },
      error: (e) => {
        this.loadError.set(this.describe(e));
        this.loading.set(false);
      },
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

  select(product: string | null): void {
    this.selected.set(product);
    this.expanded.set(null);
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

  private describe(error: unknown): string {
    const e = error as { status?: number; message?: string };
    if (e?.status === 0) {
      return 'The dashboard API is not running. Start it with `dotnet run` from products/dashboard/backend/src.';
    }
    return e?.message ?? 'The dashboard API could not be reached.';
  }
}
