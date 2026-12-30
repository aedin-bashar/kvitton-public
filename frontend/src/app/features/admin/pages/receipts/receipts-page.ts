import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { AdminReceiptsApi, AdminReceiptSummary } from '../../data-access/admin-receipts';

type Slot<T> = T | 'error' | null;
type StatusFilter = 'all' | 'WaitingForQuota' | 'Failed' | 'Processing';

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface ReceiptRow {
  readonly id: string;
  readonly shortId: string;
  readonly email: string;
  readonly status: string;
  readonly statusChip: string;
  readonly reason: string;
  readonly uploaded: string;
  readonly attempts: number;
  readonly canRequeue: boolean;
  readonly requeuing: boolean;
}

const PAGE_SIZE = 20;

function chipFor(status: string): string {
  switch (status) {
    case 'Confirmed':
      return 'chip-saved';
    case 'WaitingForQuota':
      return 'chip-waiting';
    case 'Failed':
      return 'chip-failed';
    case 'Processing':
      return 'chip-processing';
    default:
      return 'chip-cat';
  }
}

@Component({
  selector: 'app-receipts-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './receipts-page.html',
})
export class ReceiptsPage {
  private readonly api = inject(AdminReceiptsApi);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  private readonly data =
    signal<Slot<{ rows: readonly AdminReceiptSummary[]; totalCount: number }>>(null);
  protected readonly failed = signal<Failure | null>(null);
  protected readonly loading = () => this.data() === null;

  protected readonly filter = signal<StatusFilter>('all');
  protected readonly pageNumber = signal(1);
  private readonly requeuingIds = signal<ReadonlySet<string>>(new Set());

  protected readonly totalCount = () => {
    const value = this.data();

    return value === null || value === 'error' ? 0 : value.totalCount;
  };

  protected readonly rows = (): readonly ReceiptRow[] => {
    const value = this.data();

    return value === null || value === 'error' ? [] : value.rows.map((row) => this.toRow(row));
  };

  protected readonly filters: readonly {
    readonly value: StatusFilter;
    readonly labelKey: TranslationKey;
  }[] = [
    { value: 'all', labelKey: 'admin.receipts.filterAll' },
    { value: 'WaitingForQuota', labelKey: 'admin.receipts.filterWaiting' },
    { value: 'Failed', labelKey: 'admin.receipts.filterFailed' },
    { value: 'Processing', labelKey: 'admin.receipts.filterStuck' },
  ];

  constructor() {
    this.load();
  }

  protected setFilter(filter: StatusFilter): void {
    this.filter.set(filter);
    this.pageNumber.set(1);
    this.load();
  }

  protected reload(): void {
    this.load();
  }

  protected previousPage(): void {
    if (this.pageNumber() > 1) {
      this.pageNumber.set(this.pageNumber() - 1);
      this.load();
    }
  }

  protected nextPage(): void {
    if (this.pageNumber() * PAGE_SIZE < this.totalCount()) {
      this.pageNumber.set(this.pageNumber() + 1);
      this.load();
    }
  }

  protected requeue(id: string): void {
    this.requeuingIds.set(new Set([...this.requeuingIds(), id]));

    this.api
      .requeue(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => this.load(),
        error: () => {
          const next = new Set(this.requeuingIds());
          next.delete(id);
          this.requeuingIds.set(next);
        },
      });
  }

  private load(): void {
    this.failed.set(null);

    const status = this.filter() === 'all' ? undefined : this.filter();

    this.api
      .list({ status, page: this.pageNumber(), pageSize: PAGE_SIZE, order: 'newest' })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => this.data.set({ rows: result.receipts, totalCount: result.totalCount }),
        error: (error: unknown) => {
          this.data.set('error');
          this.failed.set(failureOf(error));
        },
      });
  }

  private toRow(row: AdminReceiptSummary): ReceiptRow {
    return {
      id: row.id,
      shortId: shortId(row.id),
      email: row.email,
      status: row.status,
      statusChip: chipFor(row.status),
      reason: row.waitingReason ?? row.failureReason ?? '—',
      uploaded: this.date(row.uploadedAtUtc),
      attempts: row.processingAttemptCount,
      canRequeue: row.status === 'Failed',
      requeuing: this.requeuingIds().has(row.id),
    };
  }

  private date(value: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
    }).format(new Date(value));
  }
}

function shortId(id: string): string {
  return id.length <= 8 ? id : `${id.slice(0, 4)}…${id.slice(-2)}`;
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
