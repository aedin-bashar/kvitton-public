import { InsightsPeriodCaption } from '../../ui/insights-period-caption';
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
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { VatInsights, VatInsightsApi, VatRateSlice } from '../../data-access/vat-insights';

type Slot<T> = T | 'error' | null;

interface RateRow {
  readonly label: string;

  readonly amount: string;

  readonly base: string | null;

  readonly fill: number;
}

interface SummaryRow {
  readonly label: string;
  readonly value: string;

  readonly ruledOff: boolean;
}

const RATE_LABEL: Readonly<Record<number, TranslationKey>> = {
  25: 'insightsVat.rate25',
  12: 'insightsVat.rate12',
  6: 'insightsVat.rate6',
};

@Component({
  selector: 'app-vat-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [InsightsPeriodCaption, RouterLink],
  templateUrl: './vat-page.html',
})
export class VatPage {
  private readonly insights = inject(VatInsightsApi);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;

  protected readonly businessOnly = signal(false);

  protected readonly report = signal<Slot<VatInsights>>(null);

  private readonly known = computed(() => {
    const value = this.report();

    return value === null || value === 'error' ? null : value;
  });

  protected readonly failed = computed(() => this.report() === 'error');
  protected readonly loading = computed(() => this.report() === null);

  protected readonly empty = computed(() => {
    const value = this.known();

    return value !== null && value.receiptCount === 0;
  });

  protected readonly periodLabel = computed(() => {
    void this.translations.language();
    const value = this.known();

    if (value === null) {
      return this.t('insightsVat.periodPending');
    }

    const month = new Intl.DateTimeFormat(this.translations.language(), {
      month: 'long',
      year: 'numeric',
    }).format(new Date(`${value.from}T00:00:00`));

    return this.t('insightsVat.period', { period: month });
  });

  protected readonly totalVat = computed(() => {
    void this.translations.language();
    const value = this.known();

    return value === null ? null : this.kronor(value.totalVat, value.currencyCode);
  });

  protected readonly rateRows = computed<readonly RateRow[]>(() => {
    void this.translations.language();
    const value = this.known();

    if (value === null || value.rates.length === 0) {
      return [];
    }

    const largest = Math.max(...value.rates.map((slice) => slice.amount));

    return value.rates.map<RateRow>((slice) => ({
      label: this.rateLabel(slice.rate),
      amount: this.amount(slice.amount),
      base: this.taxableBase(slice, value.currencyCode),
      fill: largest <= 0 ? 0 : Math.round((slice.amount / largest) * 100),
    }));
  });

  protected readonly summaryRows = computed<readonly SummaryRow[]>(() => {
    void this.translations.language();
    const value = this.known();

    if (value === null) {
      return [];
    }

    return [
      {
        label: this.businessOnly()
          ? this.t('insightsVat.businessCount')
          : this.t('insightsVat.receiptCount'),
        value: this.t('insightsVat.receiptsUnit', { count: this.count(value.receiptCount) }),
        ruledOff: false,
      },
      {
        label: this.t('insightsVat.withVat'),
        value: this.t('insightsVat.receiptsUnit', { count: this.count(value.receiptsWithVat) }),
        ruledOff: false,
      },
      {
        label: this.t('insightsVat.withBreakdown'),
        value: this.t('insightsVat.receiptsUnit', {
          count: this.count(value.receiptsWithBreakdown),
        }),
        ruledOff: false,
      },
      {
        label: this.t('insightsVat.tip'),
        value: this.amount(value.tipTotal),
        ruledOff: true,
      },
    ];
  });

  protected readonly missingBreakdown = computed(() => {
    void this.translations.language();
    const value = this.known();

    if (value === null || value.receiptsWithVatButNoBreakdown === 0) {
      return null;
    }

    const amount = this.kronor(value.unbrokenTaxTotal, value.currencyCode);

    return value.receiptsWithVatButNoBreakdown === 1
      ? this.t('insightsVat.missingOne', { amount })
      : this.t('insightsVat.missingMany', {
          count: this.count(value.receiptsWithVatButNoBreakdown),
          amount,
        });
  });

  constructor() {
    this.load();
  }

  protected showFilter(businessOnly: boolean): void {
    if (this.businessOnly() === businessOnly) {
      return;
    }

    this.businessOnly.set(businessOnly);
    this.load();
  }

  protected reload(): void {
    this.load();
  }

  private load(): void {
    const wanted = this.businessOnly();

    this.report.set(null);

    this.insights
      .report(wanted)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (value) => {
          if (value.businessOnly === this.businessOnly()) {
            this.report.set(value);
          }
        },
        error: () => {
          if (wanted === this.businessOnly()) {
            this.report.set('error');
          }
        },
      });
  }

  private rateLabel(rate: number | null): string {
    if (rate === null) {
      return this.t('insightsVat.rateNone');
    }

    const known = Object.keys(RATE_LABEL)
      .map(Number)
      .find((value) => Math.abs(value - rate) < 0.01);

    return known === undefined
      ? this.t('insightsVat.rateOther', { rate: this.rateNumber(rate) })
      : this.t(RATE_LABEL[known]);
  }

  private taxableBase(slice: VatRateSlice, code: string | null): string | null {
    if (slice.rate === null || slice.rate <= 0) {
      return null;
    }

    return this.t('insightsVat.taxableBase', {
      amount: this.kronor(slice.amount / (slice.rate / 100), code),
    });
  }

  private amount(value: number): string {
    return new Intl.NumberFormat(this.translations.language(), {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(value);
  }

  private kronor(value: number, code: string | null): string {
    const currency = code ?? 'SEK';

    if (currency !== 'SEK') {
      return new Intl.NumberFormat(this.translations.language(), {
        style: 'currency',
        currency,
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
      }).format(value);
    }

    return this.t('insightsVat.kronor', { amount: this.amount(value) });
  }

  private count(value: number): string {
    return new Intl.NumberFormat(this.translations.language(), {
      maximumFractionDigits: 0,
    }).format(value);
  }

  private rateNumber(rate: number): string {
    return new Intl.NumberFormat(this.translations.language(), {
      maximumFractionDigits: 2,
    }).format(rate);
  }
}
