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
import type { EChartsCoreOption } from 'echarts/core';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { CHART_CATEGORICAL, CHART_COLOUR } from '../../../../shared/charts/chart-tokens';
import { Chart } from '../../../../shared/charts/chart';
import { ChartTable, ChartTableData } from '../../../../shared/charts/chart-table';
import { amountFormatter } from '../../../../shared/format/money';
import { ItemBreakdown, ItemInsights, ItemPriceHistory } from '../../data-access/item-insights';

type Slot<T> = T | 'error' | null;

const MATERIAL_CHANGE_PERCENT = 1;

const NO_PRICE = '—';

interface ItemRow {
  readonly normalisedName: string;
  readonly label: string;
  readonly detail: string;
  readonly chip: string;
  readonly tone: 'up' | 'down' | 'flat';
}

interface ComparisonRow {
  readonly merchantId: string;
  readonly name: string;
  readonly price: string;

  readonly fill: number;

  readonly dearest: boolean;
}

@Component({
  selector: 'app-items-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [InsightsPeriodCaption, RouterLink, Chart, ChartTable],
  templateUrl: './items-page.html',
})
export class ItemsPage {
  private readonly insights = inject(ItemInsights);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;

  protected readonly breakdown = signal<Slot<ItemBreakdown>>(null);

  protected readonly selected = signal<string | null>(null);

  protected readonly history = signal<Slot<ItemPriceHistory>>(null);

  private readonly known = computed(() => {
    const value = this.breakdown();

    return value === null || value === 'error' ? null : value;
  });

  private readonly historyKnown = computed(() => {
    const value = this.history();

    return value === null || value === 'error' ? null : value;
  });

  protected readonly failed = computed(() => this.breakdown() === 'error');
  protected readonly historyFailed = computed(() => this.history() === 'error');
  protected readonly historyLoading = computed(() => this.history() === null);

  protected readonly rows = computed<readonly ItemRow[]>(() => {
    void this.translations.language();
    const value = this.known();

    if (value === null) {
      return [];
    }

    return value.items.map<ItemRow>((item) => ({
      normalisedName: item.normalisedName,
      label: item.label,
      detail: this.t('insightsItems.rowDetail', {
        count: item.timesBought,
        total: this.money(item.totalSpent, value.currencyCode),
      }),
      chip: this.changeChip(item.priceChangePercent),
      tone: this.tone(item.priceChangePercent),
    }));
  });

  protected readonly dearerCount = computed(() => {
    const value = this.known();

    if (value === null) {
      return 0;
    }

    return value.items.filter(
      (item) => item.priceChangePercent !== null && item.priceChangePercent > 0,
    ).length;
  });

  protected readonly dearerAlert = computed(() => {
    void this.translations.language();
    const count = this.dearerCount();

    if (count === 0) {
      return null;
    }

    return count === 1
      ? this.t('insightsItems.dearerOne')
      : this.t('insightsItems.dearerMany', {
          count: new Intl.NumberFormat(this.translations.language()).format(count),
        });
  });

  protected readonly empty = computed(() => this.known() !== null && this.rows().length === 0);

  protected readonly selectedLabel = computed(() => {
    const history = this.historyKnown();

    if (history !== null) {
      return history.label ?? history.normalisedName;
    }

    const key = this.selected();
    const row = this.known()?.items.find((item) => item.normalisedName === key) ?? null;

    return row?.label ?? key ?? '';
  });

  protected readonly selectedChip = computed(() => {
    void this.translations.language();
    const history = this.historyKnown();

    return history === null ? null : this.changeChip(history.priceChangePercent);
  });

  protected readonly selectedTone = computed(() => {
    const history = this.historyKnown();

    return history === null ? 'flat' : this.tone(history.priceChangePercent);
  });

  protected readonly selectedPurchases = computed(() => {
    void this.translations.language();
    const history = this.historyKnown();

    return history === null
      ? null
      : this.t('insightsItems.purchases', { count: history.timesBought });
  });

  protected readonly priceSpan = computed(() => {
    void this.translations.language();
    const history = this.historyKnown();

    if (history === null || history.firstUnitPrice === null || history.latestUnitPrice === null) {
      return null;
    }

    return this.t('insightsItems.priceSpan', {
      first: this.unitPrice(history.firstUnitPrice, history.currencyCode),
      latest: this.unitPrice(history.latestUnitPrice, history.currencyCode),
    });
  });

  protected readonly chartOption = computed<EChartsCoreOption | null>(() => {
    const amount = amountFormatter(this.translations.language());
    const history = this.historyKnown();

    if (history === null) {
      return null;
    }

    const series = history.merchants.filter((shop) => shop.points.length > 0);

    if (series.length === 0) {
      return null;
    }

    const days = [
      ...new Set(series.flatMap((shop) => shop.points.map((point) => point.date))),
    ].sort();
    const single = series.length === 1;

    return {
      tooltip: { trigger: 'axis', valueFormatter: amount },
      legend: single ? undefined : { bottom: 0, type: 'scroll' },
      grid: single ? undefined : { bottom: 34, top: 16, left: 8, right: 12, containLabel: true },
      xAxis: {
        type: 'category',
        data: days.map((day) => this.monthLabel(day)),
      },
      yAxis: { type: 'value', axisLabel: { formatter: amount } },
      series: series.map((shop, index) => {
        const byDay = new Map(shop.points.map((point) => [point.date, point.unitPrice]));

        return {
          type: 'line',
          name: shop.name ?? this.t('insightsItems.unknownShop'),
          data: days.map((day) => byDay.get(day) ?? null),
          connectNulls: true,
          color: single
            ? this.trendColour(history.priceChangePercent)
            : CHART_CATEGORICAL[index % CHART_CATEGORICAL.length],
        };
      }),
    };
  });

  protected readonly chartLabel = computed(() => {
    void this.translations.language();

    return this.t('insightsItems.chartLabel', { item: this.selectedLabel() });
  });

  protected readonly chartEmpty = computed(
    () => this.historyKnown() !== null && this.chartOption() === null,
  );

  protected readonly chartTable = computed<ChartTableData>(() => {
    void this.translations.language();
    const history = this.historyKnown();
    const series = (history?.merchants ?? []).filter((shop) => shop.points.length > 0);

    const days = [
      ...new Set(series.flatMap((shop) => shop.points.map((point) => point.date))),
    ].sort();

    return {
      caption: this.chartLabel(),
      columns: [
        this.t('insightsItems.tableColMonth'),
        ...series.map((shop) => shop.name ?? this.t('insightsItems.unknownShop')),
      ],
      rows: days.map((day) => [
        this.monthLabel(day),
        ...series.map((shop) => {
          const point = shop.points.find((candidate) => candidate.date === day);

          return point === undefined
            ? NO_PRICE
            : this.unitPrice(point.unitPrice, history?.currencyCode ?? null);
        }),
      ]),
    };
  });

  protected readonly comparison = computed<readonly ComparisonRow[]>(() => {
    void this.translations.language();
    const history = this.historyKnown();

    if (history === null) {
      return [];
    }

    const priced = history.merchants.filter(
      (shop): shop is typeof shop & { latestUnitPrice: number } => shop.latestUnitPrice !== null,
    );

    if (priced.length < 2) {
      return [];
    }

    const dearest = Math.max(...priced.map((shop) => shop.latestUnitPrice));

    return [...priced]
      .sort((a, b) => a.latestUnitPrice - b.latestUnitPrice)
      .map<ComparisonRow>((shop) => ({
        merchantId: shop.merchantId,
        name: shop.name ?? this.t('insightsItems.unknownShop'),
        price: this.price(shop.latestUnitPrice),
        fill: dearest === 0 ? 0 : Math.round((shop.latestUnitPrice / dearest) * 100),
        dearest: shop.latestUnitPrice === dearest,
      }));
  });

  constructor() {
    this.loadTop();
  }

  protected isSelected(normalisedName: string): boolean {
    return this.selected() === normalisedName;
  }

  protected select(normalisedName: string): void {
    if (this.selected() === normalisedName) {
      return;
    }

    this.selected.set(normalisedName);
    this.loadHistory(normalisedName);
  }

  protected reload(): void {
    this.loadTop();
  }

  protected reloadHistory(): void {
    const key = this.selected();

    if (key !== null) {
      this.loadHistory(key);
    }
  }

  private loadTop(): void {
    this.breakdown.set(null);
    this.selected.set(null);
    this.history.set(null);

    this.insights
      .top()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (value) => {
          this.breakdown.set(value);

          const first = value.items[0];

          if (first !== undefined) {
            this.selected.set(first.normalisedName);
            this.loadHistory(first.normalisedName);
          }
        },
        error: () => this.breakdown.set('error'),
      });
  }

  private loadHistory(normalisedName: string): void {
    this.history.set(null);

    this.insights
      .priceHistory(normalisedName)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (value) => {
          if (this.selected() === normalisedName) {
            this.history.set(value);
          }
        },
        error: () => {
          if (this.selected() === normalisedName) {
            this.history.set('error');
          }
        },
      });
  }

  private changeChip(percent: number | null): string {
    if (percent === null || Math.abs(percent) < MATERIAL_CHANGE_PERCENT) {
      return this.t('insightsItems.changeFlat');
    }

    const magnitude = new Intl.NumberFormat(this.translations.language(), {
      maximumFractionDigits: 0,
    }).format(Math.abs(percent));

    return percent > 0
      ? this.t('insightsItems.changeUp', { percent: magnitude })
      : this.t('insightsItems.changeDown', { percent: magnitude });
  }

  private tone(percent: number | null): ItemRow['tone'] {
    if (percent === null || Math.abs(percent) < MATERIAL_CHANGE_PERCENT) {
      return 'flat';
    }

    return percent > 0 ? 'up' : 'down';
  }

  private trendColour(percent: number | null): string {
    if (percent === null || Math.abs(percent) < MATERIAL_CHANGE_PERCENT) {
      return CHART_COLOUR.brand;
    }

    return percent > 0 ? CHART_COLOUR.danger : CHART_COLOUR.success;
  }

  private monthLabel(date: string): string {
    const parsed = new Date(`${date}T00:00:00`);

    return Number.isNaN(parsed.getTime())
      ? date
      : new Intl.DateTimeFormat(this.translations.language(), { month: 'short' }).format(parsed);
  }

  private price(value: number): string {
    return new Intl.NumberFormat(this.translations.language(), {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(value);
  }

  private unitPrice(value: number, code: string | null): string {
    const currency = code ?? 'SEK';

    if (currency !== 'SEK') {
      return new Intl.NumberFormat(this.translations.language(), {
        style: 'currency',
        currency,
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
      }).format(value);
    }

    return this.t('insightsItems.kronor', { amount: this.price(value) });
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

    return this.t('insightsItems.kronor', {
      amount: new Intl.NumberFormat(this.translations.language(), {
        maximumFractionDigits: 0,
      }).format(value),
    });
  }
}
