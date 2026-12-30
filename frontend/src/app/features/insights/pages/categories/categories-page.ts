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
import { TranslationService } from '../../../../core/i18n/translation.service';
import { RECEIPTS_ROUTE } from '../../../capture/capture.paths';
import { CHART_CATEGORICAL, CHART_COLOUR } from '../../../../shared/charts/chart-tokens';
import { Chart } from '../../../../shared/charts/chart';
import { ChartTable, ChartTableData } from '../../../../shared/charts/chart-table';
import {
  CategoryBreakdown,
  CategoryInsights,
  CategorySlice,
} from '../../data-access/category-insights';

const MATERIAL_CHANGE = 100;

const NAMED_WEDGES = 5;

interface LegendRow {
  readonly name: string;
  readonly colour: string;
  readonly share: string;
  readonly muted: boolean;

  readonly route: string | null;

  readonly categoryParam: string | null;
}

interface MoverRow {
  readonly name: string;
  readonly colour: string;
  readonly detail: string;
  readonly chip: string;
  readonly tone: 'up' | 'down' | 'flat';
  readonly route: string;
  readonly categoryParam: string | null;
}

@Component({
  selector: 'app-categories-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [InsightsPeriodCaption, RouterLink, Chart, ChartTable],
  templateUrl: './categories-page.html',
})
export class CategoriesPage {
  protected readonly period = inject(InsightsPeriod);
  private readonly insights = inject(CategoryInsights);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;
  protected readonly receiptsRoute = RECEIPTS_ROUTE;

  protected readonly breakdown = signal<CategoryBreakdown | 'error' | null>(null);

  private readonly known = computed(() => {
    const value = this.breakdown();

    return value === null || value === 'error' ? null : value;
  });

  protected readonly failed = computed(() => this.breakdown() === 'error');

  private readonly drawn = computed<readonly CategorySlice[]>(() => {
    const value = this.known();

    return value === null
      ? []
      : [...value.categories]
          .filter((slice) => slice.totalSpent > 0)
          .sort((a, b) => b.totalSpent - a.totalSpent);
  });

  protected readonly donutOption = computed<EChartsCoreOption | null>(() => {
    void this.translations.language();
    const value = this.known();
    const drawn = this.drawn();

    if (value === null || drawn.length === 0) {
      return null;
    }

    const named = drawn.slice(0, NAMED_WEDGES);
    const rest = drawn.slice(NAMED_WEDGES);
    const restTotal = rest.reduce((sum, slice) => sum + slice.totalSpent, 0);

    const data = named.map((slice, index) => ({
      name: this.sliceName(slice),
      value: slice.totalSpent,
      itemStyle: { color: this.wedgeColour(slice, index) },
    }));

    if (restTotal > 0) {
      data.push({
        name: this.t('insightsCategories.other'),
        value: restTotal,
        itemStyle: { color: CHART_COLOUR.rest },
      });
    }

    return {
      tooltip: { trigger: 'item' },
      title: {
        text: this.wholeAmount(value.totalSpent),
        subtext: this.t('insightsCategories.totalCaption'),
        left: 'center',
        top: 'center',
        textStyle: { fontSize: 15, fontWeight: 700 },
        subtextStyle: { fontSize: 8 },
      },
      series: [
        {
          type: 'pie',
          radius: ['58%', '82%'],
          avoidLabelOverlap: true,
          label: { show: false },
          labelLine: { show: false },
          data,
        },
      ],
    };
  });

  protected readonly donutLabel = computed(() => this.t('insightsCategories.donutLabel'));

  protected readonly donutTable = computed<ChartTableData>(() => {
    void this.translations.language();
    const drawn = this.drawn();
    const value = this.known();

    const named = drawn.slice(0, NAMED_WEDGES);
    const rest = drawn.slice(NAMED_WEDGES);
    const restTotal = rest.reduce((sum, slice) => sum + slice.totalSpent, 0);

    const rows = named.map((slice) => [
      this.sliceName(slice),
      this.share(slice.sharePercentage),
      this.kronor(slice.totalSpent),
    ]);

    if (restTotal > 0 && value !== null) {
      rows.push([
        this.t('insightsCategories.other'),
        this.share(value.totalSpent > 0 ? (restTotal / value.totalSpent) * 100 : null),
        this.kronor(restTotal),
      ]);
    }

    return {
      caption: this.donutLabel(),
      columns: [
        this.t('insightsCategories.tableColCategory'),
        this.t('insightsCategories.tableColShare'),
        this.t('insightsCategories.tableColAmount'),
      ],
      rows,
    };
  });

  protected readonly legend = computed<readonly LegendRow[]>(() => {
    void this.translations.language();
    const drawn = this.drawn();

    if (drawn.length === 0) {
      return [];
    }

    const named = drawn.slice(0, NAMED_WEDGES);
    const rest = drawn.slice(NAMED_WEDGES);
    const value = this.known();
    const restTotal = rest.reduce((sum, slice) => sum + slice.totalSpent, 0);

    const rows = named.map<LegendRow>((slice, index) => ({
      name: this.sliceName(slice),
      colour: this.wedgeColour(slice, index),
      share: this.share(slice.sharePercentage),
      muted: slice.categoryId === null,
      route: this.receiptsRoute,
      categoryParam: slice.categoryId ?? 'none',
    }));

    if (restTotal > 0 && value !== null) {
      rows.push({
        name: this.t('insightsCategories.other'),
        colour: CHART_COLOUR.rest,
        share: this.share(value.totalSpent > 0 ? (restTotal / value.totalSpent) * 100 : null),
        muted: true,
        route: null,
        categoryParam: null,
      });
    }

    return rows;
  });

  protected readonly movers = computed<readonly MoverRow[]>(() => {
    void this.translations.language();
    const value = this.known();

    if (value === null) {
      return [];
    }

    const month = this.monthName(value.previousFrom);

    return [...value.categories]
      .filter((slice) => Math.abs(slice.changeAmount) >= 1)
      .sort((a, b) => Math.abs(b.changeAmount) - Math.abs(a.changeAmount))
      .slice(0, 3)
      .map<MoverRow>((slice, index) => ({
        name: this.sliceName(slice),
        colour: this.wedgeColour(slice, index),
        detail: this.t('insightsCategories.moverDetail', {
          now: this.wholeAmount(slice.totalSpent),
          before: this.wholeAmount(slice.previousTotalSpent),
          month,
        }),
        chip: this.changeChip(slice.changeAmount),
        tone: this.tone(slice.changeAmount),
        route: this.receiptsRoute,
        categoryParam: slice.categoryId ?? 'none',
      }));
  });

  protected readonly uncategorised = computed(() => {
    const value = this.known();
    const slice = value?.categories.find((candidate) => candidate.categoryId === null) ?? null;

    if (slice === null || slice.receiptCount === 0) {
      return null;
    }

    return slice.receiptCount === 1
      ? this.t('insightsCategories.fixOne')
      : this.t('insightsCategories.fixMany', { count: slice.receiptCount });
  });

  protected readonly empty = computed(() => this.known() !== null && this.drawn().length === 0);

  constructor() {
    this.load();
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

  private sliceName(slice: CategorySlice): string {
    if (slice.categoryId === null) {
      return this.t('insightsCategories.uncategorised');
    }

    const name = this.translations.language() === 'sv' ? slice.nameSv : slice.nameEn;

    return name ?? slice.key ?? this.t('insightsCategories.uncategorised');
  }

  private wedgeColour(slice: CategorySlice, index: number): string {
    if (slice.categoryId === null) {
      return CHART_COLOUR.rest;
    }

    return (
      slice.colorHex ?? CHART_CATEGORICAL[index % CHART_CATEGORICAL.length] ?? CHART_COLOUR.brand
    );
  }

  private share(percentage: number | null): string {
    if (percentage === null) {
      return '—';
    }

    return this.t('insightsCategories.percent', {
      value: new Intl.NumberFormat(this.translations.language(), {
        maximumFractionDigits: 0,
      }).format(percentage),
    });
  }

  private changeChip(amount: number): string {
    const magnitude = new Intl.NumberFormat(this.translations.language(), {
      maximumFractionDigits: 0,
    }).format(Math.abs(amount));

    if (amount > 0) {
      return this.t('insightsCategories.moverUp', { amount: magnitude });
    }

    if (amount < 0) {
      return this.t('insightsCategories.moverDown', { amount: magnitude });
    }

    return this.t('insightsCategories.moverFlat');
  }

  private tone(amount: number): MoverRow['tone'] {
    if (Math.abs(amount) < MATERIAL_CHANGE) {
      return 'flat';
    }

    return amount > 0 ? 'up' : 'down';
  }

  private monthName(date: string): string {
    const parsed = new Date(`${date}T00:00:00`);

    return Number.isNaN(parsed.getTime())
      ? ''
      : new Intl.DateTimeFormat(this.translations.language(), { month: 'long' }).format(parsed);
  }

  private wholeAmount(value: number): string {
    return new Intl.NumberFormat(this.translations.language(), {
      maximumFractionDigits: 0,
    }).format(value);
  }

  private kronor(value: number): string {
    return this.t('insightsCategories.kronor', { amount: this.wholeAmount(value) });
  }
}
