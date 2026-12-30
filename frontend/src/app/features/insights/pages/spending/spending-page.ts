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
import type { EChartsCoreOption } from 'echarts/core';
import { Observable } from 'rxjs';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { CHART_COLOUR, CHART_HEAT_RAMP } from '../../../../shared/charts/chart-tokens';
import { Chart } from '../../../../shared/charts/chart';
import { ChartTable, ChartTableData } from '../../../../shared/charts/chart-table';
import { amountFormatter } from '../../../../shared/format/money';
import {
  CalendarInsights,
  SpendingInsights,
  SpendingTrend,
  TrendGranularity,
} from '../../data-access/spending-insights';

type Slot<T> = T | 'error' | null;

const DASH = '—';

interface GridCell {
  readonly day: number | null;
  readonly level: number;
  readonly label: string;
}

const TREND_TEXT: Readonly<
  Record<TrendGranularity, { readonly span: TranslationKey; readonly label: TranslationKey }>
> = {
  week: { span: 'insightsSpending.spanWeek', label: 'insightsSpending.trendLabelWeek' },
  month: { span: 'insightsSpending.spanMonth', label: 'insightsSpending.trendLabelMonth' },
  year: { span: 'insightsSpending.spanYear', label: 'insightsSpending.trendLabelYear' },
};

const WEEKDAYS = [
  'monday',
  'tuesday',
  'wednesday',
  'thursday',
  'friday',
  'saturday',
  'sunday',
] as const;

@Component({
  selector: 'app-spending-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [InsightsPeriodCaption, RouterLink, Chart, ChartTable],
  templateUrl: './spending-page.html',
})
export class SpendingPage {
  protected readonly period = inject(InsightsPeriod);
  private readonly insights = inject(SpendingInsights);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;

  protected readonly granularities: readonly {
    readonly value: TrendGranularity;
    readonly labelKey: TranslationKey;
  }[] = [
    { value: 'week', labelKey: 'insightsSpending.granularityWeek' },
    { value: 'month', labelKey: 'insightsSpending.granularityMonth' },
    { value: 'year', labelKey: 'insightsSpending.granularityYear' },
  ];

  protected readonly granularity = signal<TrendGranularity>(
    this.period.selected() === 'threeMonths' ? 'week' : 'month',
  );

  private readonly trend = signal<Slot<SpendingTrend>>(null);
  private readonly calendarData = signal<Slot<CalendarInsights>>(null);

  protected readonly trendHeading = computed(() => {
    void this.translations.language();
    const trend = this.trend();
    const count = trend !== null && trend !== 'error' ? trend.points.length : 0;

    if (!this.period.isMonth()) return this.period.label();
    return count === 0
      ? this.t('insightsSpending.trendPending')
      : this.t(TREND_TEXT[this.granularity()].span, { count });
  });

  protected readonly trendOption = computed<EChartsCoreOption | null>(() => {
    const amount = amountFormatter(this.translations.language());
    const trend = this.trend();

    if (trend === null || trend === 'error' || trend.points.length === 0) {
      return null;
    }

    const last = trend.points.length - 1;

    return {
      tooltip: { trigger: 'axis', valueFormatter: amount },
      xAxis: {
        type: 'category',
        data: trend.points.map((point) => this.bucketLabel(point.key, trend.granularity)),
      },
      yAxis: { type: 'value', axisLabel: { formatter: amount } },
      series: [
        {
          type: 'bar',
          name: this.t('insightsSpending.trendSeries'),
          data: trend.points.map((point, index) => ({
            value: point.totalSpent,
            itemStyle: {
              color: index === last ? CHART_COLOUR.brandDark : CHART_COLOUR.contextBar,
            },
          })),
        },
        {
          type: 'line',
          name: this.t('insightsSpending.averageSeries'),
          data: trend.points.map((point) => point.rollingThreeMonthAverage),
          connectNulls: true,
          symbol: 'none',
          lineStyle: { type: 'dashed', color: CHART_COLOUR.faint, width: 1.5 },
        },
      ],
    };
  });

  protected readonly trendLabel = computed(() => this.t(TREND_TEXT[this.granularity()].label));

  protected readonly trendTable = computed<ChartTableData>(() => {
    void this.translations.language();
    const trend = this.trend();
    const known = trend !== null && trend !== 'error' ? trend : null;
    const granularity = known?.granularity ?? this.granularity();

    return {
      caption: this.trendLabel(),
      columns: [
        this.t('insightsSpending.tableColPeriod'),
        this.t('insightsSpending.tableColSpent'),
        this.t('insightsSpending.tableColAverage'),
      ],
      rows: (known?.points ?? []).map((point) => [
        this.bucketLabel(point.key, granularity),
        this.money(point.totalSpent, known?.currencyCode ?? null),
        point.rollingThreeMonthAverage === null
          ? DASH
          : this.money(point.rollingThreeMonthAverage, known?.currencyCode ?? null),
      ]),
    };
  });

  protected readonly calendarHeading = computed(() => {
    void this.translations.language();
    const calendar = this.knownCalendar();

    if (calendar === null) {
      return this.t('insightsSpending.calendarHeadingPending');
    }

    const month = new Intl.DateTimeFormat(this.translations.language(), { month: 'long' }).format(
      new Date(calendar.year, calendar.month - 1, 1),
    );

    return this.t('insightsSpending.calendarHeading', { month });
  });

  protected readonly grid = computed<readonly GridCell[]>(() => {
    void this.translations.language();
    const calendar = this.knownCalendar();

    if (calendar === null) {
      return [];
    }

    const spends = calendar.days.map((day) => day.totalSpent).filter((value) => value > 0);
    const max = spends.length === 0 ? 0 : Math.max(...spends);

    const firstWeekday = (new Date(calendar.year, calendar.month - 1, 1).getDay() + 6) % 7;

    const blanks: GridCell[] = Array.from({ length: firstWeekday }, () => ({
      day: null,
      level: 0,
      label: '',
    }));

    const days = calendar.days.map<GridCell>((day) => ({
      day: Number(day.date.slice(8, 10)),
      level: this.intensity(day.totalSpent, max),
      label: this.cellLabel(day.date, day.totalSpent, day.receiptCount, calendar.currencyCode),
    }));

    return [...blanks, ...days];
  });

  protected readonly weekdayHeaders: readonly TranslationKey[] = [
    'insightsSpending.weekday.mon',
    'insightsSpending.weekday.tue',
    'insightsSpending.weekday.wed',
    'insightsSpending.weekday.thu',
    'insightsSpending.weekday.fri',
    'insightsSpending.weekday.sat',
    'insightsSpending.weekday.sun',
  ];

  protected readonly heatSwatches = CHART_HEAT_RAMP;

  protected heatColour(level: number): string | null {
    return level === 0 ? null : (CHART_HEAT_RAMP[level - 1] ?? null);
  }

  protected readonly habits = computed(() => {
    void this.translations.language();
    const calendar = this.knownCalendar();

    if (calendar === null) {
      return null;
    }

    return {
      weekday:
        calendar.mostCommonWeekday === null ? DASH : this.weekdayName(calendar.mostCommonWeekday),
      hour:
        calendar.mostCommonHour === null
          ? DASH
          : this.t('insightsSpending.hourRange', {
              from: calendar.mostCommonHour,
              to: (calendar.mostCommonHour + 1) % 24,
            }),
      quietDays: this.t('insightsSpending.quietDaysValue', {
        count: calendar.daysWithoutPurchase,
        total: calendar.days.length,
      }),
    };
  });

  protected readonly trendFailed = computed(() => this.trend() === 'error');
  protected readonly calendarFailed = computed(() => this.calendarData() === 'error');
  protected readonly trendEmpty = computed(
    () => this.trendOption() === null && !this.trendFailed(),
  );

  constructor() {
    this.loadTrend();
    if (this.period.isMonth()) this.load(this.insights.calendar(), this.calendarData);
  }

  protected showGranularity(granularity: TrendGranularity): void {
    if (this.granularity() === granularity) {
      return;
    }

    this.granularity.set(granularity);
    this.loadTrend();
  }

  protected reloadTrend(): void {
    this.loadTrend();
  }

  protected reloadCalendar(): void {
    if (this.period.isMonth()) this.load(this.insights.calendar(), this.calendarData);
  }

  private loadTrend(): void {
    this.trend.set(null);
    this.load(this.insights.trend(this.granularity()), this.trend);
  }

  private load<T>(source: Observable<T>, slot: { set(value: Slot<T>): void }): void {
    source.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (value) => slot.set(value),
      error: () => slot.set('error'),
    });
  }

  private knownCalendar(): CalendarInsights | null {
    const calendar = this.calendarData();

    return calendar === null || calendar === 'error' ? null : calendar;
  }

  private intensity(value: number, max: number): number {
    if (value <= 0 || max <= 0) {
      return 0;
    }

    return Math.min(4, Math.ceil((value / max) * 4));
  }

  private bucketLabel(key: string, granularity: TrendGranularity): string {
    if (granularity === 'year') {
      return key;
    }

    if (granularity === 'week') {
      const week = this.t('insightsSpending.weekLabel', { week: key.slice(6) });
      return this.period.isMonth() ? week : week + ' · ' + key.slice(0, 4);
    }

    const parsed = new Date(`${key}-01T00:00:00`);

    return Number.isNaN(parsed.getTime())
      ? key
      : new Intl.DateTimeFormat(this.translations.language(), {
          month: 'short',
          year: this.period.isMonth() ? undefined : '2-digit',
        }).format(parsed);
  }

  private cellLabel(
    date: string,
    total: number,
    receiptCount: number,
    currency: string | null,
  ): string {
    const day = new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
    }).format(new Date(`${date}T00:00:00`));

    return receiptCount === 0
      ? this.t('insightsSpending.cellEmpty', { day })
      : this.t('insightsSpending.cellSpent', { day, amount: this.money(total, currency) });
  }

  private weekdayName(weekday: string): string {
    const index = WEEKDAYS.indexOf(weekday.toLowerCase() as (typeof WEEKDAYS)[number]);

    if (index < 0) {
      return weekday;
    }

    return new Intl.DateTimeFormat(this.translations.language(), { weekday: 'long' }).format(
      new Date(2026, 0, 5 + index),
    );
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

    return this.t('insightsSpending.kronor', {
      amount: new Intl.NumberFormat(this.translations.language(), {
        maximumFractionDigits: 0,
      }).format(value),
    });
  }
}
