import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import {
  AdminProcessingApi,
  AdminProcessingAttempt,
  AdminProcessingLogSummary,
} from '../../data-access/admin-processing';

type Slot<T> = T | 'error' | null;

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface AttemptRow {
  readonly receiptId: string;
  readonly when: string;
  readonly attemptNumber: number;
  readonly outcome: string;
  readonly outcomeChip: string;
  readonly errorCode: string;
  readonly duration: string;
  readonly providerOperationId: string;
}

const PAGE_SIZE = 20;

function chipFor(outcome: string): string {
  if (outcome === 'Succeeded') {
    return 'chip-saved';
  }

  if (outcome === 'QuotaExhausted') {
    return 'chip-waiting';
  }

  return 'chip-failed';
}

@Component({
  selector: 'app-processing-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './processing-page.html',
})
export class ProcessingPage {
  private readonly api = inject(AdminProcessingApi);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  private readonly data = signal<
    Slot<{
      attempts: readonly AdminProcessingAttempt[];
      summary: AdminProcessingLogSummary;
      totalCount: number;
    }>
  >(null);

  protected readonly failed = signal<Failure | null>(null);
  protected readonly pageNumber = signal(1);

  protected readonly loading = () => this.data() === null;

  protected readonly summary = () => {
    const value = this.data();

    return value === null || value === 'error' ? null : value.summary;
  };

  protected readonly totalCount = () => {
    const value = this.data();

    return value === null || value === 'error' ? 0 : value.totalCount;
  };

  protected readonly rows = () => {
    const value = this.data();

    return value === null || value === 'error' ? [] : value.attempts.map((a) => this.toRow(a));
  };

  constructor() {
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

  private load(): void {
    this.failed.set(null);

    this.api
      .list({ page: this.pageNumber(), pageSize: PAGE_SIZE, order: 'newest' })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.data.set({
            attempts: result.attempts,
            summary: result.summary,
            totalCount: result.totalCount,
          });
        },
        error: (error: unknown) => {
          this.data.set('error');
          this.failed.set(failureOf(error));
        },
      });
  }

  private toRow(attempt: AdminProcessingAttempt): AttemptRow {
    return {
      receiptId: shortId(attempt.receiptId),
      when: this.time(attempt.startedAtUtc),
      attemptNumber: attempt.attemptNumber,
      outcome: attempt.outcome,
      outcomeChip: chipFor(attempt.outcome),
      errorCode: attempt.errorCode ?? '—',
      duration:
        attempt.durationMs === null
          ? '—'
          : this.t('admin.processing.seconds', {
              value: (attempt.durationMs / 1000).toFixed(1),
            }),
      providerOperationId: attempt.providerOperationId ?? '—',
    };
  }

  private time(value: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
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
