import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import {
  AdminQuota,
  AdminQuotaApi,
  AdminQuotaUser,
  AdminQuotaWaiting,
} from '../../data-access/admin-quota';
import { AdminSettingsApi } from '../../data-access/admin-settings';

type Slot<T> = T | 'error' | null;

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface UserRow {
  readonly userId: string;
  readonly email: string;
  readonly roleKey: TranslationKey;
  readonly usedPercent: number;
  readonly usedLabel: string;
  readonly cap: number;
  readonly bonus: number;
  readonly waitingCount: number;
}

interface WaitingRow {
  readonly position: number;
  readonly receiptId: string;
  readonly email: string;
  readonly waitingSince: string;
  readonly reason: string;
  readonly nextRetry: string;
}

@Component({
  selector: 'app-quota-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  templateUrl: './quota-page.html',
})
export class QuotaPage {
  private readonly api = inject(AdminQuotaApi);
  private readonly settingsApi = inject(AdminSettingsApi);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  private readonly data = signal<Slot<{ quota: AdminQuota; defaultCap: number }>>(null);
  protected readonly failed = signal<Failure | null>(null);
  protected readonly loading = () => this.data() === null;

  private readonly loaded = () => {
    const value = this.data();

    return value === null || value === 'error' ? null : value;
  };

  protected readonly global = () => this.loaded()?.quota.global ?? null;
  protected readonly defaultCap = () => this.loaded()?.defaultCap ?? null;

  protected readonly globalUsedPercent = () => {
    const global = this.global();

    if (global === null || global.limitPages === 0) {
      return 0;
    }

    return Math.round(((global.completedPages + global.reservedPages) / global.limitPages) * 100);
  };

  protected readonly userRows = (): readonly UserRow[] =>
    (this.loaded()?.quota.users ?? []).map((user) => this.toUserRow(user));

  protected readonly waitingRows = (): readonly WaitingRow[] =>
    (this.loaded()?.quota.waitingQueue ?? []).map((waiting, index) =>
      this.toWaitingRow(waiting, index),
    );

  constructor() {
    this.load();
  }

  protected reload(): void {
    this.load();
  }

  private load(): void {
    this.failed.set(null);

    forkJoin({ quota: this.api.get(), settings: this.settingsApi.get() })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ quota, settings }) =>
          this.data.set({ quota, defaultCap: settings.defaultUserMonthlyPages }),
        error: (error: unknown) => {
          this.data.set('error');
          this.failed.set(failureOf(error));
        },
      });
  }

  private toUserRow(user: AdminQuotaUser): UserRow {
    const cap = user.capOverride ?? this.defaultCap() ?? user.effectiveCap - user.bonusPages;

    return {
      userId: user.userId,
      email: user.email,
      roleKey: user.roles.includes('Admin') ? 'admin.quota.roleAdmin' : 'admin.quota.roleUser',
      usedPercent:
        user.effectiveCap === 0 ? 0 : Math.round((user.pagesUsed / user.effectiveCap) * 100),
      usedLabel: `${user.pagesUsed}/${user.effectiveCap}`,
      cap,
      bonus: user.bonusPages,
      waitingCount: user.waitingCount,
    };
  }

  private toWaitingRow(waiting: AdminQuotaWaiting, index: number): WaitingRow {
    return {
      position: index + 1,
      receiptId: shortId(waiting.receiptId),
      email: waiting.email,
      waitingSince: this.dateTime(waiting.waitingSinceUtc),
      reason: waiting.waitingReason,
      nextRetry:
        waiting.nextAutomaticRetryAtUtc === null
          ? '—'
          : this.dateTime(waiting.nextAutomaticRetryAtUtc),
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

function shortId(id: string): string {
  return id.length <= 8 ? id : `${id.slice(0, 4)}…${id.slice(-2)}`;
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
