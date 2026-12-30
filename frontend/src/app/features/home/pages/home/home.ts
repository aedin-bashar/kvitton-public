import { AutoUpload } from '../../../capture/auto-upload';
import { onReceiptsUploaded } from '../../../../core/offline/offline-upload-sync';
import { Subscription } from 'rxjs';
import { InsightsPeriod } from '../../../insights/data-access/insights-period';
import { InsightsMonthPicker } from '../../../insights/ui/insights-month-picker';
import { SpendingInsights, CalendarDay } from '../../../insights/data-access/spending-insights';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { pollWhile } from '../../../../core/polling/poll-while';
import { formatMoney, formatShortDate } from '../../../../shared/format/money';
import { receiptIsInFlight } from '../../../../shared/models/receipt-status';
import {
  HubSummary,
  InsightsHub,
  HubCategorySlice,
} from '../../../insights/data-access/insights-hub';
import { ReceiptListItem, Receipts } from '../../../receipts/data-access/receipts';
import { ReceiptRow } from '../../../receipts/receipt-row';
import { OpenReturn, WarrantiesApi } from '../../../warranties/data-access/warranties';

const RECENT_COUNT = 6;

@Component({
  selector: 'app-home',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, ReceiptRow, InsightsMonthPicker],
  templateUrl: './home.html',
})
export class Home {
  private readonly translations = inject(TranslationService);
  protected readonly period = inject(InsightsPeriod);
  private readonly hub = inject(InsightsHub);
  private readonly spending = inject(SpendingInsights);
  private reports = new Subscription();
  private currentRequests = new Subscription();
  protected readonly days = signal<readonly CalendarDay[]>([]);
  protected readonly slices = signal<readonly HubCategorySlice[] | null>(null);
  protected readonly reportFailed = signal(false);
  protected readonly categoryFailed = signal(false);
  protected readonly breakdown = computed(() => {
    const colors = ['#128765', '#9580e8', '#f3ab53', '#60acdb', '#879d96'];
    const entries = (this.slices() ?? [])
      .filter((c) => (c.sharePercentage ?? 0) > 0)
      .slice()
      .sort((a, b) => (b.sharePercentage ?? 0) - (a.sharePercentage ?? 0));
    const visible = entries.slice(0, entries.length > 5 ? 4 : 5);
    if (entries.length > 5)
      visible.push({
        nameSv: this.t('home.other'),
        nameEn: this.t('home.other'),
        sharePercentage: entries.slice(4).reduce((sum, c) => sum + (c.sharePercentage ?? 0), 0),
      });
    let offset = 0;
    return visible.map((c, index) => {
      const share = c.sharePercentage ?? 0;
      const name =
        (this.translations.language() === 'sv' ? c.nameSv : c.nameEn) ||
        c.nameSv ||
        c.nameEn ||
        this.t('receipts.filter.uncategorised');
      const segment = {
        name,
        share: Math.round(share * 10) / 10,
        color: colors[index],
        offset,
        length: Math.max(share - 1, share * 0.75),
        category: c.categoryId ?? (entries.length > 5 && index === 4 ? null : 'none'),
      };
      offset += share;
      return segment;
    });
  });
  protected readonly chart = computed(() => {
    const today = new Date().toISOString().slice(0, 10);
    const days = this.days()
      .filter((d) => d.date <= today)
      .slice()
      .sort((a, b) => a.date.localeCompare(b.date));
    if (!days.length || !days.some((d) => d.receiptCount > 0)) return null;
    let total = 0;
    const values = days.map((d) => (total += d.totalSpent));
    const max = Math.max(1, ...values),
      min = Math.min(0, ...values);
    const points = values.map((v, k) => ({
      x: (600 * (k + 1)) / values.length,
      y: 110 - (100 * (v - min)) / (max - min),
    }));
    const path =
      'M0 ' +
      (110 + (100 * min) / (max - min)) +
      ' ' +
      points.map((p) => 'L' + p.x + ' ' + p.y).join(' ');
    const labels = days
      .filter(
        (_, k) =>
          k === 0 ||
          k === days.length - 1 ||
          (k % Math.ceil(days.length / 5) === 0 && k < days.length - 2),
      )
      .map((d) =>
        this.period.isMonth() || this.period.selected() === 'threeMonths'
          ? formatShortDate(d.date, this.translations.language())
          : new Intl.DateTimeFormat(this.translations.language(), {
              month: 'short',
              year: '2-digit',
              timeZone: 'UTC',
            }).format(new Date(d.date)),
      );
    return { path, labels };
  });
  protected readonly receiptDates = computed(() =>
    this.period.isAll() ? {} : this.period.range(),
  );

  protected categoryParams(category: string) {
    return { category, ...this.receiptDates() };
  }

  protected refreshReports(): void {
    this.recent.set(null);
    this.summary.set(null);
    this.days.set([]);
    this.slices.set(null);
    this.loadReports();
  }
  private loadReports(): void {
    this.reports.unsubscribe();
    this.reports = new Subscription();
    this.reportFailed.set(false);
    this.categoryFailed.set(false);
    this.reports.add(
      this.receipts
        .list({
          ...this.receiptDates(),
          status: null,
          category: null,
          order: 'newest',
          page: 1,
          pageSize: RECENT_COUNT,
        })

        .subscribe({
          next: (page) => this.recent.set(page.items),
          error: () => this.recent.set([]),
        }),
    );

    this.reports.add(
      this.hub.summary().subscribe({
        next: (s) => {
          this.summary.set(s);
          this.period.observeCurrent(s.from);
        },
        error: () => this.reportFailed.set(true),
      }),
    );
    this.reports.add(
      this.spending
        .chartDays()
        .subscribe({ next: (r) => this.days.set(r), error: () => this.days.set([]) }),
    );
    this.reports.add(
      this.hub.categoryBreakdown().subscribe({
        next: (r) => this.slices.set(r.categories ?? []),
        error: () => this.categoryFailed.set(true),
      }),
    );
  }
  private readonly receipts = inject(Receipts);
  private readonly warranties = inject(WarrantiesApi);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly uploads = inject(AutoUpload);
  protected readonly t = this.translations.t;

  protected readonly summary = signal<HubSummary | null>(null);
  protected readonly recent = signal<readonly ReceiptListItem[] | null>(null);
  protected readonly failedCount = signal(0);
  protected readonly returns = signal<readonly OpenReturn[]>([]);

  protected readonly today = computed(() =>
    new Intl.DateTimeFormat(this.translations.language(), {
      weekday: 'long',
      day: 'numeric',
      month: 'long',
    }).format(new Date()),
  );

  protected readonly total = computed(() => {
    const summary = this.summary();
    return summary === null
      ? '—'
      : formatMoney(summary.totalSpent, summary.currencyCode, this.translations.language());
  });

  protected readonly change = computed(() => {
    if (!this.period.isMonth()) return null;
    const percentage = this.summary()?.changePercentage ?? null;
    if (percentage === null) return null;
    const rounded = Math.round(percentage);
    const magnitude = Math.abs(rounded);
    if (rounded > 0) return { text: this.t('home.changeUp', { percent: magnitude }), up: true };
    if (rounded < 0) return { text: this.t('home.changeDown', { percent: magnitude }), up: false };
    return { text: this.t('home.changeFlat'), up: null };
  });

  protected readonly receiptCount = computed(() => this.summary()?.receiptCount ?? 0);

  private readonly pendingUpload = signal(false);
  private readonly inFlight = computed(
    () =>
      this.pendingUpload() || (this.recent() ?? []).some((item) => receiptIsInFlight(item.status)),
  );

  constructor() {
    this.destroyRef.onDestroy(() => {
      this.reports.unsubscribe();
      this.currentRequests.unsubscribe();
    });
    onReceiptsUploaded(() => {
      this.pendingUpload.set(true);
      this.load();
    });
    this.load();
    pollWhile(this.inFlight, () => this.load());
  }

  protected returnAmount(item: OpenReturn): string {
    return formatMoney(item.totalAmount, item.currencyCode, this.translations.language());
  }

  protected returnDate(item: OpenReturn): string {
    return formatShortDate(item.returnDeadline, this.translations.language());
  }

  private load(): void {
    this.currentRequests.unsubscribe();
    this.currentRequests = new Subscription();
    // Newly uploaded receipts have no purchase date until analysis finishes.
    if (this.pendingUpload() && !this.period.isAll()) {
      this.currentRequests.add(
        this.receipts
          .list({
            status: null,
            category: null,
            order: 'newest',
            page: 1,
            pageSize: RECENT_COUNT,
          })
          .subscribe({
            next: (page) =>
              this.pendingUpload.set(page.items.some((item) => receiptIsInFlight(item.status))),
            error: () => this.pendingUpload.set(false),
          }),
      );
    } else {
      this.pendingUpload.set(false);
    }
    this.loadReports();
    this.currentRequests.add(
      this.receipts
        .list({ status: 'Failed', category: null, order: 'newest', page: 1, pageSize: 1 })

        .subscribe({
          next: (page) => this.failedCount.set(page.totalCount),
          error: () => undefined,
        }),
    );

    this.currentRequests.add(
      this.warranties
        .openReturns()

        .subscribe({ next: (open) => this.returns.set(open.slice(0, 4)), error: () => undefined }),
    );
  }
}
