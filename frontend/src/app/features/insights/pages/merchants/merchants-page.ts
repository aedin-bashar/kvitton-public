import { InsightsPeriod } from '../../data-access/insights-period';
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
import { MerchantBreakdown, MerchantInsights } from '../../data-access/merchant-insights';

type Metric = 'spend' | 'visits';

interface MerchantRow {
  readonly merchantId: string;
  readonly name: string;
  readonly headline: string;
  readonly detail: string;

  readonly fill: number;
}

interface NewMerchantRow {
  readonly merchantId: string;
  readonly name: string;
  readonly firstVisit: string;
}

@Component({
  selector: 'app-merchants-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [InsightsPeriodCaption, RouterLink],
  templateUrl: './merchants-page.html',
})
export class MerchantsPage {
  protected readonly period = inject(InsightsPeriod);
  private readonly insights = inject(MerchantInsights);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;

  protected readonly metric = signal<Metric>('spend');

  protected readonly breakdown = signal<MerchantBreakdown | 'error' | null>(null);

  private readonly known = computed(() => {
    const value = this.breakdown();

    return value === null || value === 'error' ? null : value;
  });

  protected readonly failed = computed(() => this.breakdown() === 'error');

  protected readonly rows = computed<readonly MerchantRow[]>(() => {
    void this.translations.language();
    const value = this.known();

    if (value === null) {
      return [];
    }

    const metric = this.metric();
    const valueOf = (visits: number, spend: number): number =>
      metric === 'visits' ? visits : spend;

    const sorted = [...value.merchants].sort(
      (a, b) => valueOf(b.visits, b.totalSpent) - valueOf(a.visits, a.totalSpent),
    );

    const max = sorted.reduce(
      (top, shop) => Math.max(top, valueOf(shop.visits, shop.totalSpent)),
      0,
    );

    return sorted.map<MerchantRow>((shop) => ({
      merchantId: shop.merchantId,
      name: shop.name ?? this.t('insightsMerchants.unknownShop'),
      headline:
        metric === 'visits'
          ? this.visitsLabel(shop.visits)
          : this.money(shop.totalSpent, value.currencyCode),
      detail: this.t('insightsMerchants.rowDetail', {
        visits: shop.visits,
        average: this.money(shop.averageBasket, value.currencyCode),
      }),
      fill: max === 0 ? 0 : Math.round((valueOf(shop.visits, shop.totalSpent) / max) * 100),
    }));
  });

  protected readonly newMerchants = computed<readonly NewMerchantRow[]>(() => {
    void this.translations.language();
    const value = this.known();

    if (value === null) {
      return [];
    }

    return value.newMerchants.map<NewMerchantRow>((shop) => ({
      merchantId: shop.merchantId,
      name: shop.name ?? this.t('insightsMerchants.unknownShop'),
      firstVisit: this.t('insightsMerchants.firstVisit', { date: this.day(shop.firstVisit) }),
    }));
  });

  protected readonly newHeading = computed(() => {
    void this.translations.language();
    const value = this.known();

    if (value === null) {
      return this.t('insightsMerchants.newTitlePending');
    }

    const month = new Intl.DateTimeFormat(this.translations.language(), { month: 'long' }).format(
      new Date(`${value.from}T00:00:00`),
    );

    return this.t('insightsMerchants.newTitle', { month });
  });

  protected readonly empty = computed(() => this.known() !== null && this.rows().length === 0);

  constructor() {
    this.load();
  }

  protected showMetric(metric: Metric): void {
    this.metric.set(metric);
  }

  protected reload(): void {
    this.load();
  }

  private load(): void {
    this.breakdown.set(null);

    this.insights
      .breakdown()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (value) => this.breakdown.set(value),
        error: () => this.breakdown.set('error'),
      });
  }

  private visitsLabel(visits: number): string {
    return visits === 1
      ? this.t('insightsMerchants.oneVisit')
      : this.t('insightsMerchants.visits', { count: visits });
  }

  private day(date: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
    }).format(new Date(`${date}T00:00:00`));
  }

  private money(value: number, code: string | null): string {
    const currency = code ?? 'SEK';

    if (currency !== 'SEK') {
      return new Intl.NumberFormat(this.translations.language(), {
        style: 'currency',
        currency,
        maximumFractionDigits: 0,
      }).format(value);
    }

    return this.t('insightsMerchants.kronor', {
      amount: new Intl.NumberFormat(this.translations.language(), {
        maximumFractionDigits: 0,
      }).format(value),
    });
  }
}
