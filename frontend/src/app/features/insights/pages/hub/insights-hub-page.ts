import { InsightsPeriod } from '../../data-access/insights-period';
import { InsightsMonthPicker } from '../../ui/insights-month-picker';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  WritableSignal,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Observable, Subject, takeUntil } from 'rxjs';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import {
  HubCategoryBreakdown,
  HubForecast,
  HubItemBreakdown,
  HubMerchantBreakdown,
  HubSummary,
  HubTrips,
  HubVat,
  InsightsHub,
} from '../../data-access/insights-hub';

type Slot<T> = T | 'error' | null;

const DASH = '—';

interface Hero {
  readonly total: string;
  readonly change: { readonly text: string; readonly direction: 'up' | 'down' | 'flat' } | null;
  readonly comparison: string | null;
}

interface HubRow {
  readonly labelKey: TranslationKey;
  readonly route: string;
  readonly icon: string;
  readonly iconBg: string;
  readonly hint: string;
  readonly warn: boolean;
}

@Component({
  selector: 'app-insights-hub-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, InsightsMonthPicker],
  templateUrl: './insights-hub-page.html',
})
export class InsightsHubPage {
  private readonly hub = inject(InsightsHub);
  protected readonly period = inject(InsightsPeriod);
  private readonly cancelReads = new Subject<void>();
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;

  private readonly summary = signal<Slot<HubSummary>>(null);
  private readonly forecast = signal<Slot<HubForecast>>(null);
  private readonly category = signal<Slot<HubCategoryBreakdown>>(null);
  private readonly merchants = signal<Slot<HubMerchantBreakdown>>(null);
  private readonly items = signal<Slot<HubItemBreakdown>>(null);
  private readonly detectedTrips = signal<Slot<HubTrips>>(null);
  private readonly vatReport = signal<Slot<HubVat>>(null);

  protected readonly hero = computed<Hero>(() => {
    void this.translations.language();
    const summary = this.summary();

    if (summary === null || summary === 'error') {
      return { total: DASH, change: null, comparison: null };
    }

    return {
      total: this.money(summary.totalSpent, summary.currencyCode),
      change: !this.period.isMonth() ? null : this.changeChip(summary.changePercentage),
      comparison: !this.period.isMonth()
        ? null
        : this.t('insightsHub.comparison', {
            month: this.monthName(summary.previousFrom),
            amount: this.money(summary.previousTotalSpent, summary.currencyCode, 'whole'),
          }),
    };
  });

  protected readonly stats = computed(() => {
    void this.translations.language();
    const summary = this.summary();
    const forecast = this.forecast();
    const knownSummary = summary !== null && summary !== 'error' ? summary : null;
    const knownForecast = forecast !== null && forecast !== 'error' ? forecast : null;

    return {
      receipts:
        knownSummary === null
          ? DASH
          : new Intl.NumberFormat(this.translations.language()).format(knownSummary.receiptCount),
      average:
        knownSummary === null || knownSummary.averageReceipt === null
          ? DASH
          : this.money(knownSummary.averageReceipt, knownSummary.currencyCode, 'whole'),
      largest:
        knownSummary === null || knownSummary.largestReceipt === null
          ? DASH
          : this.amount(knownSummary.largestReceipt),
      forecast: knownForecast === null ? DASH : this.amount(knownForecast.projectedTotal),
    };
  });

  protected readonly topCategories = computed(() => {
    const breakdown = this.category();
    if (breakdown === null || breakdown === 'error') return [];
    const english = this.translations.language() === 'en';
    return (breakdown.categories ?? [])
      .filter((slice) => (slice.nameSv ?? slice.nameEn) !== null)
      .slice(0, 5)
      .map((slice) => ({
        id: slice.categoryId ?? null,
        name: (english ? slice.nameEn : slice.nameSv) ?? slice.nameSv ?? '',
        share: Math.max(0, Math.min(100, slice.sharePercentage ?? 0)),
        amount: this.money(slice.totalSpent ?? 0, breakdown.currencyCode ?? null, 'whole'),
        color: slice.colorHex ?? null,
      }));
  });

  protected readonly topMerchants = computed(() => {
    const breakdown = this.merchants();
    if (breakdown === null || breakdown === 'error') return [];
    return (breakdown.merchants ?? []).slice(0, 5).map((merchant) => ({
      id: merchant.merchantId,
      name: merchant.name ?? this.t('receipts.unknownMerchant'),
      visits: merchant.visits,
      amount: this.money(merchant.totalSpent, breakdown.currencyCode ?? null, 'whole'),
    }));
  });

  protected readonly rows = computed<readonly HubRow[]>(() => {
    void this.translations.language();

    return [
      {
        labelKey: 'insightsHub.spending',
        route: '/insights/spending',
        icon: 'M2 18l7-7 4 4 8-10m-7 0h7v7',
        iconBg: 'bg-brand-soft',
        hint: this.t('insightsHub.spendingHint'),
        warn: false,
      },
      {
        labelKey: 'insightsHub.categories',
        route: '/insights/categories',
        icon: 'M10 3a9 9 0 1 0 11 11H10z M14 2v8h8a9 9 0 0 0-8-8z',
        iconBg: 'bg-violet-50',
        hint: this.categoryHint(),
        warn: false,
      },
      {
        labelKey: 'insightsHub.merchants',
        route: '/insights/merchants',
        icon: 'M3 9l2-6h14l2 6q-2 4-6 1-3 3-6 0-4 3-6-1zM5 12v9h14v-9M10 21v-6h4v6',
        iconBg: 'bg-amber-50',
        hint: this.merchantHint(),
        warn: false,
      },
      {
        labelKey: 'insightsHub.items',
        route: '/insights/items',
        icon: 'M3 3h8l10 10-8 8L3 11zM8 7v1',
        iconBg: 'bg-pink-50',
        hint: this.itemHint().text,
        warn: this.itemHint().warn,
      },
      {
        labelKey: 'insightsHub.places',
        route: '/insights/map',
        icon: 'M3 5l6-2 6 2 6-2v16l-6 2-6-2-6 2zM9 3v16m6-14v16',
        iconBg: 'bg-blue-50',
        hint: this.placesHint(),
        warn: false,
      },
      {
        labelKey: 'insightsHub.vat',
        route: '/insights/vat',
        icon: 'M5 2h14v20H5zM8 7h8M9 12h1m4 0h1m-6 5h1m4 0h1',
        iconBg: 'bg-green-50',
        hint: this.vatHint(),
        warn: false,
      },
    ];
  });

  constructor() {
    this.refresh();
  }

  protected refresh(): void {
    this.cancelReads.next();
    this.summary.set(null);
    this.forecast.set(null);
    this.category.set(null);
    this.merchants.set(null);
    this.items.set(null);
    this.detectedTrips.set(null);
    this.vatReport.set(null);
    this.load(this.hub.summary(), this.summary, true);
    if (this.period.isCurrent()) this.load(this.hub.forecast(), this.forecast);
    this.load(this.hub.categoryBreakdown(), this.category);
    this.load(this.hub.merchantBreakdown(), this.merchants);
    this.load(this.hub.topItems(), this.items);
    if (this.period.selected() !== null) this.load(this.hub.trips(), this.detectedTrips);
    this.load(this.hub.vat(), this.vatReport);
  }

  private load<T>(source: Observable<T>, slot: WritableSignal<Slot<T>>, summary = false): void {
    source.pipe(takeUntil(this.cancelReads), takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (value) => {
        if (summary) this.period.observeCurrent((value as HubSummary).from);
        slot.set(value);
        if (summary && this.period.selected() === null)
          this.load(this.hub.trips(), this.detectedTrips);
      },
      error: () => {
        slot.set('error');
        if (summary && this.period.selected() === null)
          this.load(this.hub.trips(), this.detectedTrips);
      },
    });
  }

  private categoryHint(): string {
    const breakdown = this.category();

    if (breakdown === null || breakdown === 'error') {
      return this.dashHint();
    }

    const largest = (breakdown.categories ?? []).find(
      (slice) => (slice.nameSv ?? slice.nameEn) !== null,
    );

    if (largest === undefined || largest.sharePercentage === null) {
      return this.t('insightsHub.categoriesHint');
    }

    const name = (this.translations.language() === 'en' ? largest.nameEn : largest.nameSv) ?? '';

    return this.t('insightsHub.categoriesLargest', {
      name,
      share: this.percent(largest.sharePercentage),
    });
  }

  private merchantHint(): string {
    const breakdown = this.merchants();

    if (breakdown === null || breakdown === 'error') {
      return this.dashHint();
    }

    if (!this.period.isCurrent())
      return this.t(
        breakdown.merchantCount === 1 ? 'insightsPeriod.shop' : 'insightsPeriod.shops',
        { count: breakdown.merchantCount },
      );
    return breakdown.merchantCount === 1
      ? this.t('insightsHub.merchantsOne')
      : this.t('insightsHub.merchantsMany', {
          count: new Intl.NumberFormat(this.translations.language()).format(
            breakdown.merchantCount,
          ),
        });
  }

  private itemHint(): { readonly text: string; readonly warn: boolean } {
    const breakdown = this.items();

    if (breakdown === null || breakdown === 'error') {
      return { text: this.dashHint(), warn: false };
    }

    const dearer = (breakdown.items ?? []).filter(
      (item) => item.priceChangePercent !== null && item.priceChangePercent > 0,
    ).length;

    if (dearer === 0) {
      return { text: this.t('insightsHub.itemsHint'), warn: false };
    }

    return {
      text:
        dearer === 1
          ? this.t('insightsHub.itemsDearerOne')
          : this.t('insightsHub.itemsDearerMany', {
              count: new Intl.NumberFormat(this.translations.language()).format(dearer),
            }),
      warn: true,
    };
  }

  private placesHint(): string {
    const found = this.detectedTrips();

    if (found === null || found === 'error') {
      return this.dashHint();
    }

    if (found.homeAvailability !== 'available') {
      return this.t('insightsHub.placesNoHome');
    }

    const count = (found.trips ?? []).length;

    return count === 1
      ? this.t('insightsHub.placesOne')
      : this.t('insightsHub.placesMany', {
          count: new Intl.NumberFormat(this.translations.language()).format(count),
        });
  }

  private vatHint(): string {
    const report = this.vatReport();

    if (report === null || report === 'error') {
      return this.dashHint();
    }

    if (!this.period.isMonth())
      return this.t('insightsPeriod.tax', {
        amount: this.money(report.totalVat, report.currencyCode, 'whole'),
      });
    return this.t('insightsHub.vatAmount', {
      amount: this.money(report.totalVat, report.currencyCode, 'whole'),
      month: this.monthName(report.from),
    });
  }

  private dashHint(): string {
    return this.t('insightsHub.pending');
  }

  private changeChip(percentage: number | null): Hero['change'] {
    if (percentage === null) {
      return null;
    }

    const rounded = Math.round(percentage);
    const magnitude = new Intl.NumberFormat(this.translations.language()).format(Math.abs(rounded));

    if (rounded > 0) {
      return { text: this.t('insightsHub.changeUp', { percent: magnitude }), direction: 'up' };
    }

    if (rounded < 0) {
      return { text: this.t('insightsHub.changeDown', { percent: magnitude }), direction: 'down' };
    }

    return { text: this.t('insightsHub.changeFlat'), direction: 'flat' };
  }

  private monthName(date: string): string {
    const parsed = new Date(date);

    if (Number.isNaN(parsed.getTime())) {
      return '';
    }

    return new Intl.DateTimeFormat(this.translations.language(), { month: 'long' }).format(parsed);
  }

  private amount(value: number): string {
    return new Intl.NumberFormat(this.translations.language(), {
      maximumFractionDigits: 0,
    }).format(value);
  }

  private percent(value: number): string {
    return new Intl.NumberFormat(this.translations.language(), {
      maximumFractionDigits: 0,
    }).format(value);
  }

  private money(value: number, code: string | null, shape: 'exact' | 'whole' = 'exact'): string {
    if (!Number.isFinite(value)) {
      return DASH;
    }

    const currency = code ?? 'SEK';
    const whole = Number.isInteger(value);
    const fractionDigits = shape === 'whole' || whole ? 0 : 2;

    if (currency !== 'SEK') {
      return new Intl.NumberFormat(this.translations.language(), {
        style: 'currency',
        currency,
        minimumFractionDigits: fractionDigits,
        maximumFractionDigits: fractionDigits,
      }).format(value);
    }

    const number = new Intl.NumberFormat(this.translations.language(), {
      minimumFractionDigits: fractionDigits,
      maximumFractionDigits: fractionDigits,
    }).format(value);

    return this.t('insightsHub.kronor', { amount: number });
  }
}
