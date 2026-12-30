import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { AdminDashboard, AdminDashboardApi } from '../../data-access/admin-dashboard';

type Slot<T> = T | 'error' | null;

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface SparkBar {
  readonly heightPercent: number;
  readonly isToday: boolean;
}

@Component({
  selector: 'app-dashboard-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './dashboard-page.html',
})
export class DashboardPage {
  private readonly api = inject(AdminDashboardApi);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  private readonly data = signal<Slot<AdminDashboard>>(null);
  protected readonly failed = signal<Failure | null>(null);
  protected readonly loading = () => this.data() === null;

  private readonly dashboard = () => {
    const value = this.data();

    return value === null || value === 'error' ? null : value;
  };

  protected readonly users = () => this.dashboard()?.users ?? null;
  protected readonly quota = () => this.dashboard()?.quota ?? null;
  protected readonly processing = () => this.dashboard()?.processing ?? null;
  protected readonly workers = () => this.dashboard()?.workers ?? [];

  protected readonly waitingCount = () =>
    this.dashboard()?.receipts.byStatus.find((tally) => tally.status === 'waitingForQuota')
      ?.count ?? 0;

  protected readonly failedCount = () =>
    this.dashboard()?.receipts.byStatus.find((tally) => tally.status === 'failed')?.count ?? 0;

  protected readonly quotaUsedPercent = () => {
    const quota = this.quota();

    if (quota === null || quota.limitPages === 0) {
      return 0;
    }

    return Math.round(((quota.completedPages + quota.reservedPages) / quota.limitPages) * 100);
  };

  protected readonly sparkline = (): readonly SparkBar[] => {
    const dashboard = this.dashboard();

    if (dashboard === null || dashboard.dailyProcessing.length === 0) {
      return [];
    }

    const max = Math.max(1, ...dashboard.dailyProcessing.map((day) => day.processed));

    return dashboard.dailyProcessing.map((day, index) => ({
      heightPercent: Math.max(6, Math.round((day.processed / max) * 100)),
      isToday: index === dashboard.dailyProcessing.length - 1,
    }));
  };

  constructor() {
    this.load();
  }

  protected reload(): void {
    this.load();
  }

  private load(): void {
    this.failed.set(null);

    this.api
      .get()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (dashboard) => this.data.set(dashboard),
        error: (error: unknown) => {
          this.data.set('error');
          this.failed.set(failureOf(error));
        },
      });
  }
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
