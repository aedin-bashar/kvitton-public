import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { AdminAuditApi, AdminAuditEntry } from '../../data-access/admin-audit';

type Slot<T> = T | 'error' | null;

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface AuditRow {
  readonly id: string;
  readonly when: string;
  readonly actorEmail: string;
  readonly action: string;
  readonly targetId: string;
  readonly detail: string;
  readonly ipAddress: string;
}

const PAGE_SIZE = 25;

@Component({
  selector: 'app-audit-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './audit-page.html',
})
export class AuditPage {
  private readonly api = inject(AdminAuditApi);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  private readonly page =
    signal<Slot<{ rows: readonly AdminAuditEntry[]; totalCount: number }>>(null);

  protected readonly loading = signal(false);
  protected readonly failed = signal<Failure | null>(null);
  protected readonly search = signal('');
  protected readonly pageNumber = signal(1);

  protected readonly rows = () => {
    const value = this.page();

    if (value === null || value === 'error') {
      return [];
    }

    return value.rows.map((entry) => this.toRow(entry));
  };

  protected readonly totalCount = () => {
    const value = this.page();

    return value === null || value === 'error' ? 0 : value.totalCount;
  };

  protected readonly isEmpty = () =>
    this.page() !== null && this.page() !== 'error' && this.rows().length === 0;

  constructor() {
    this.load();
  }

  protected onSearch(term: string): void {
    this.search.set(term);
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

  private load(): void {
    this.loading.set(true);
    this.failed.set(null);

    this.api
      .list({
        search: this.search() || undefined,
        page: this.pageNumber(),
        pageSize: PAGE_SIZE,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.page.set({ rows: result.entries, totalCount: result.totalCount });
          this.loading.set(false);
        },
        error: (error: unknown) => {
          this.page.set('error');
          this.failed.set(failureOf(error));
          this.loading.set(false);
        },
      });
  }

  private toRow(entry: AdminAuditEntry): AuditRow {
    return {
      id: entry.id,
      when: this.dateTime(entry.occurredAtUtc),
      actorEmail: entry.actorEmail,
      action: entry.action,
      targetId: entry.targetId,
      detail: entry.detail,
      ipAddress: entry.ipAddress ?? '—',
    };
  }

  private dateTime(value: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
      hour: '2-digit',
      minute: '2-digit',
    }).format(new Date(value));
  }
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
