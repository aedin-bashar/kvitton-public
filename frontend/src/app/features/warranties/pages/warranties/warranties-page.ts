import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { OpenReturn, Warranty, WarrantiesApi } from '../../data-access/warranties';

type Slot<T> = T | 'error' | null;

type Tab = 'returns' | 'warranty';

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface ReturnRow {
  readonly receiptId: string;
  readonly shop: string;
  readonly bought: string;
  readonly amount: string | null;
  readonly deadline: string;
  readonly chip: string;
}

interface WarrantyRow {
  readonly receiptId: string;
  readonly name: string;
  readonly until: string;
  readonly chip: string;
  readonly closing: boolean;
}

interface ExpiredRow {
  readonly receiptId: string;
  readonly name: string;
  readonly ended: string;
}

const RETURN_SOON_DAYS = 7;

const WARRANTY_CLOSING_MONTHS = 6;

@Component({
  selector: 'app-warranties-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  templateUrl: './warranties-page.html',
})
export class WarrantiesPage {
  private readonly api = inject(WarrantiesApi);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  private readonly data =
    signal<Slot<{ warranties: readonly Warranty[]; returns: readonly OpenReturn[] }>>(null);

  protected readonly tab = signal<Tab>('returns');

  protected readonly loading = computed(() => this.data() === null);
  protected readonly failed = signal<Failure | null>(null);

  protected readonly tabs: readonly { readonly value: Tab; readonly labelKey: TranslationKey }[] = [
    { value: 'returns', labelKey: 'warranties.tabReturns' },
    { value: 'warranty', labelKey: 'warranties.tabWarranty' },
  ];

  private readonly known = computed(() => {
    const value = this.data();

    return value === null || value === 'error' ? null : value;
  });

  private readonly returns = computed<readonly OpenReturn[]>(() => this.known()?.returns ?? []);
  private readonly warranties = computed<readonly Warranty[]>(() => this.known()?.warranties ?? []);

  protected readonly closingSoon = computed<readonly ReturnRow[]>(() => {
    void this.translations.language();

    return this.returns()
      .filter((row) => row.daysRemaining <= RETURN_SOON_DAYS)
      .map((row) => this.toReturnRow(row));
  });

  protected readonly stillOpen = computed<readonly ReturnRow[]>(() => {
    void this.translations.language();

    return this.returns()
      .filter((row) => row.daysRemaining > RETURN_SOON_DAYS)
      .map((row) => this.toReturnRow(row));
  });

  protected readonly underWarranty = computed<readonly WarrantyRow[]>(() => {
    void this.translations.language();

    return this.warranties()
      .filter((warranty) => !warranty.hasExpired)
      .map((warranty) => this.toWarrantyRow(warranty));
  });

  protected readonly expired = computed<readonly ExpiredRow[]>(() => {
    void this.translations.language();

    return this.warranties()
      .filter((warranty) => warranty.hasExpired)
      .map((warranty) => ({
        receiptId: warranty.receiptId,
        name: warranty.productName,
        ended: this.t('warranties.endedOn', { date: this.monthYear(warranty.expiresOn) }),
      }));
  });

  protected readonly returnsEmpty = computed(
    () => this.known() !== null && this.returns().length === 0,
  );

  protected readonly warrantiesEmpty = computed(
    () => this.known() !== null && this.warranties().length === 0,
  );

  constructor() {
    this.load();
  }

  protected show(tab: Tab): void {
    this.tab.set(tab);
  }

  protected reload(): void {
    this.load();
  }

  private load(): void {
    this.data.set(null);
    this.failed.set(null);

    forkJoin({
      warranties: this.api.list(),
      returns: this.api.openReturns(),
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (value) => this.data.set(value),
        error: (error: unknown) => {
          this.data.set('error');
          this.failed.set(failureOf(error));
        },
      });
  }

  private toReturnRow(row: OpenReturn): ReturnRow {
    return {
      receiptId: row.receiptId,
      shop: row.merchantName?.trim() || this.t('warranties.unknownShop'),
      bought: this.t('warranties.bought', { date: this.dayMonth(row.purchaseDate) }),
      amount:
        row.totalAmount === null ? null : this.money(row.totalAmount, row.currencyCode ?? 'SEK'),
      deadline: this.t('warranties.openUntil', { date: this.dayMonth(row.returnDeadline) }),
      chip: this.daysChip(row.daysRemaining),
    };
  }

  private toWarrantyRow(warranty: Warranty): WarrantyRow {
    const months = this.wholeMonthsUntil(warranty.expiresOn);

    return {
      receiptId: warranty.receiptId,
      name: warranty.productName,
      until: this.t('warranties.coveredUntil', { date: this.monthYear(warranty.expiresOn) }),
      chip:
        months >= 1
          ? this.t('warranties.monthsLeft', { count: this.whole(months) })
          : this.daysChip(Math.max(0, warranty.daysUntilExpiry)),
      closing: months < WARRANTY_CLOSING_MONTHS,
    };
  }

  private daysChip(days: number): string {
    if (days <= 0) {
      return this.t('warranties.lastDay');
    }

    return days === 1
      ? this.t('warranties.oneDayLeft')
      : this.t('warranties.daysLeft', { count: this.whole(days) });
  }

  private wholeMonthsUntil(date: string): number {
    const end = new Date(`${date}T00:00:00`);
    const now = new Date();

    let months = (end.getFullYear() - now.getFullYear()) * 12 + (end.getMonth() - now.getMonth());

    if (end.getDate() < now.getDate()) {
      months -= 1;
    }

    return Math.max(0, months);
  }

  private dayMonth(date: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
    }).format(new Date(`${date}T00:00:00`));
  }

  private monthYear(date: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      month: 'long',
      year: 'numeric',
    }).format(new Date(`${date}T00:00:00`));
  }

  private money(value: number, code: string): string {
    if (code !== 'SEK') {
      return new Intl.NumberFormat(this.translations.language(), {
        style: 'currency',
        currency: code,
        maximumFractionDigits: 0,
      }).format(value);
    }

    return this.t('warranties.kronor', { amount: this.whole(value) });
  }

  private whole(value: number): string {
    return new Intl.NumberFormat(this.translations.language(), {
      maximumFractionDigits: 0,
    }).format(value);
  }
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
