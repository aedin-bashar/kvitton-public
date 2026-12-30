import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { AdminHealth, AdminHealthApi } from '../../data-access/admin-health';
import { AdminSettingsApi } from '../../data-access/admin-settings';

type Slot<T> = T | 'error' | null;

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface TableRow {
  readonly name: string;
  readonly size: string;
  readonly percent: number;
}

@Component({
  selector: 'app-health-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './health-page.html',
})
export class HealthPage {
  private readonly api = inject(AdminHealthApi);
  private readonly settingsApi = inject(AdminSettingsApi);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  private readonly data = signal<Slot<AdminHealth>>(null);
  protected readonly failed = signal<Failure | null>(null);
  protected readonly loading = () => this.data() === null;

  protected readonly sendingTest = signal(false);
  protected readonly testResult = signal<{ sent: boolean; failureReason: string | null } | null>(
    null,
  );

  private readonly health = () => {
    const value = this.data();

    return value === null || value === 'error' ? null : value;
  };

  protected readonly uptime = () => {
    const health = this.health();

    return health === null ? '' : this.formatUptime(health.uptimeSeconds);
  };

  protected readonly databaseTotal = () => {
    const health = this.health();

    return health === null ? '' : formatBytes(health.database.totalBytes);
  };

  protected readonly imageShare = () => {
    const health = this.health();

    if (health === null || health.database.totalBytes === 0) {
      return null;
    }

    return Math.round((health.database.imageStorageBytes / health.database.totalBytes) * 100);
  };

  protected readonly largestTables = (): readonly TableRow[] => {
    const health = this.health();

    if (health === null || health.database.largestTables.length === 0) {
      return [];
    }

    const max = Math.max(...health.database.largestTables.map((row) => row.bytes));

    return health.database.largestTables.map((row) => ({
      name: row.tableName,
      size: formatBytes(row.bytes),
      percent: max === 0 ? 0 : Math.round((row.bytes / max) * 100),
    }));
  };

  protected readonly workers = () => this.health()?.workers ?? [];

  protected readonly migrations = () => this.health()?.migrations ?? null;

  protected readonly provider = () => this.health()?.analysisProvider ?? null;

  constructor() {
    this.load();
  }

  protected reload(): void {
    this.load();
  }

  protected sendTestEmail(): void {
    this.sendingTest.set(true);
    this.testResult.set(null);

    this.settingsApi
      .sendTestEmail()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (outcome) => {
          this.sendingTest.set(false);
          this.testResult.set(outcome);
        },
        error: () => {
          this.sendingTest.set(false);
          this.testResult.set({ sent: false, failureReason: null });
        },
      });
  }

  private load(): void {
    this.failed.set(null);

    this.api
      .get()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (health) => this.data.set(health),
        error: (error: unknown) => {
          this.data.set('error');
          this.failed.set(failureOf(error));
        },
      });
  }

  private formatUptime(totalSeconds: number): string {
    const days = Math.floor(totalSeconds / 86400);
    const hours = Math.floor((totalSeconds % 86400) / 3600);

    return this.t('admin.health.uptimeValue', { days, hours });
  }
}

function formatBytes(bytes: number): string {
  const units: readonly { threshold: number; divisor: number; suffix: string }[] = [
    { threshold: 1024 ** 3, divisor: 1024 ** 3, suffix: 'GB' },
    { threshold: 1024 ** 2, divisor: 1024 ** 2, suffix: 'MB' },
    { threshold: 1024, divisor: 1024, suffix: 'kB' },
  ];

  const unit = units.find((candidate) => bytes >= candidate.threshold);

  if (!unit) {
    return `${bytes} B`;
  }

  const value = bytes / unit.divisor;
  const formatted = new Intl.NumberFormat('sv-SE', {
    maximumFractionDigits: value < 10 ? 2 : 0,
  }).format(value);

  return `${formatted} ${unit.suffix}`;
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
