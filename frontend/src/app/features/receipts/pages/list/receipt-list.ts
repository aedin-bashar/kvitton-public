import { onReceiptsUploaded } from '../../../../core/offline/offline-upload-sync';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  effect,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { distinctUntilChanged, forkJoin, map } from 'rxjs';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { pollWhile } from '../../../../core/polling/poll-while';
import { formatMoney, formatShortDate } from '../../../../shared/format/money';
import { receiptIsInFlight, simpleReceiptStatus } from '../../../../shared/models/receipt-status';
import { RECEIPTS_ROUTE } from '../../../capture/capture.paths';
import { Category, Categories, categoryName } from '../../data-access/categories';
import {
  ReceiptListItem,
  ReceiptListOrder,
  ReceiptSortColumn,
  Receipts,
} from '../../data-access/receipts';
import { ReceiptRow } from '../../receipt-row';
import { ReceiptThumbnail } from '../../receipt-thumbnail';

interface ListFailure {
  readonly key: TranslationKey;

  readonly traceId: string | null;
}

const PREFETCH_MARGIN = '300px';

const MIN_SEARCH_LENGTH = 2;

const SEARCH_DEBOUNCE_MS = 250;

@Component({
  selector: 'app-receipt-list',
  host: { class: 'block' },
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, ReceiptRow, ReceiptThumbnail],
  templateUrl: './receipt-list.html',
})
export class ReceiptList {
  /** What is typed in the search box. */
  protected readonly query = signal('');

  /** The term the list is filtered by: the typed text once it is two characters or more. */
  protected readonly searchTerm = signal<string | null>(null);

  private readonly searchField = viewChild<ElementRef<HTMLInputElement>>('searchField');

  private searchTimer: ReturnType<typeof setTimeout> | undefined;

  protected onSearchInput(value: string): void {
    this.query.set(value);
    clearTimeout(this.searchTimer);

    const term = value.trim();
    const next = term.length >= MIN_SEARCH_LENGTH ? term : null;

    if (next === this.searchTerm()) {
      return;
    }

    const apply = () => {
      this.searchTerm.set(next);
      this.fetch(1, false);
    };

    if (next === null) {
      apply();
    } else {
      this.searchTimer = setTimeout(apply, SEARCH_DEBOUNCE_MS);
    }
  }

  protected clearSearch(): void {
    this.onSearchInput('');
    this.searchField()?.nativeElement.focus();
  }

  private resetSearch(): void {
    clearTimeout(this.searchTimer);
    this.query.set('');
    this.searchTerm.set(null);
  }

  private readonly receipts = inject(Receipts);
  private readonly categories = inject(Categories);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;

  protected readonly reanalyzing = signal<string | null>(null);
  protected readonly failedCount = signal(0);

  protected reanalyze(item: ReceiptListItem): void {
    if (this.reanalyzing() !== null || !item.reanalysis?.eligible) return;
    this.reanalyzing.set(item.id);
    this.receipts
      .reanalyze(item.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.reanalyzing.set(null);
          this.rows.update((rows) =>
            rows.map((row) =>
              row.id === item.id
                ? {
                    ...row,
                    status: 'Queued',
                    reanalysis: row.reanalysis ? { ...row.reanalysis, eligible: false } : null,
                  }
                : row,
            ),
          );
        },
        error: () => this.reanalyzing.set(null),
      });
  }

  protected simpleStatus(item: ReceiptListItem) {
    return simpleReceiptStatus(item.status);
  }

  protected categoryOf(item: ReceiptListItem): string {
    return (
      (this.translations.language() === 'en' ? item.categoryNameEn : item.categoryNameSv) ?? '—'
    );
  }

  protected dateLabel(item: ReceiptListItem): string {
    return formatShortDate(item.purchaseDate ?? item.uploadedAtUtc, this.translations.language());
  }

  protected openRow(event: MouseEvent, item: ReceiptListItem): void {
    const control =
      event.target instanceof Element
        ? event.target.closest(
            'a, button, input, label, select, textarea, [tabindex], [role="button"]',
          )
        : null;
    if (
      event.defaultPrevented ||
      event.button !== 0 ||
      event.ctrlKey ||
      event.metaKey ||
      event.shiftKey ||
      event.altKey ||
      (control !== null &&
        event.currentTarget instanceof Element &&
        event.currentTarget.contains(control)) ||
      window.getSelection()?.toString()
    )
      return;
    void this.router.navigate([this.receiptsRoute, item.id]);
  }

  protected totalLabel(item: ReceiptListItem): string {
    return formatMoney(item.totalAmount, item.currencyCode, this.translations.language());
  }

  protected readonly receiptsRoute = RECEIPTS_ROUTE;

  protected readonly status = signal<string | null>(null);

  protected readonly category = signal<string | null>(null);

  protected readonly dates = signal<{ from: string | null; to: string | null }>({
    from: null,
    to: null,
  });
  protected readonly merchant = signal<string | null>(null);

  protected readonly merchantLabel = computed<string | null>(() => {
    if (this.merchant() === null) {
      return null;
    }

    return this.rows()[0]?.merchantName ?? this.t('receipts.filter.merchant');
  });

  private readonly categoryList = signal<readonly Category[]>([]);

  protected readonly categoryLabel = computed<string | null>(() => {
    void this.translations.language();
    const category = this.category();

    if (category === null) {
      return null;
    }

    if (category === 'none') {
      return this.t('receipts.filter.uncategorised');
    }

    const match = this.categoryList().find((candidate) => candidate.id === category);

    return match === undefined
      ? this.t('receipts.filter.category')
      : categoryName(match, this.translations.language());
  });

  protected readonly order = signal<ReceiptListOrder>('newest');

  protected readonly rows = signal<readonly ReceiptListItem[]>([]);

  private readonly total = signal(0);

  private readonly page = signal(0);

  protected readonly loading = signal(false);
  protected readonly failure = signal<ListFailure | null>(null);

  protected ariaSort(column: ReceiptSortColumn): 'ascending' | 'descending' | null {
    const order = this.order();
    if (column === 'uploaded')
      return order === 'newest' ? 'descending' : order === 'oldest' ? 'ascending' : null;
    return order === `${column}-asc`
      ? 'ascending'
      : order === `${column}-desc`
        ? 'descending'
        : null;
  }

  protected arrow(column: ReceiptSortColumn): string {
    const sort = this.ariaSort(column);
    return sort === 'ascending' ? '↑' : sort === 'descending' ? '↓' : '';
  }

  protected sort(column: ReceiptSortColumn): void {
    const descending = this.ariaSort(column) === 'ascending';
    this.order.set(
      column === 'uploaded'
        ? descending
          ? 'newest'
          : 'oldest'
        : `${column}-${descending ? 'desc' : 'asc'}`,
    );
    this.fetch(1, false);
  }

  protected readonly countLabel = computed(() =>
    this.total() === 1
      ? this.t('receipts.month.oneReceipt')
      : this.t('receipts.month.receipts', { count: this.total() }),
  );

  protected readonly hasMore = computed(() => this.rows().length < this.total());

  protected readonly empty = computed(
    () => this.page() > 0 && this.rows().length === 0 && this.failure() === null,
  );

  private readonly sentinel = viewChild<ElementRef<HTMLElement>>('more');

  private readonly watching = computed(() =>
    this.rows().some((item) => receiptIsInFlight(item.status)),
  );

  private sequence = 0;

  private polling = false;

  constructor() {
    onReceiptsUploaded(() => this.fetch(1, false));
    this.route.queryParamMap
      .pipe(
        map((parameters) => ({
          from: parameters.get('from'),
          to: parameters.get('to'),
          category: parameters.get('category'),
          merchant: parameters.get('merchant'),
          status: parameters.get('status') === 'Failed' ? 'Failed' : null,
        })),
        distinctUntilChanged(
          (a, b) =>
            a.from === b.from &&
            a.to === b.to &&
            a.category === b.category &&
            a.merchant === b.merchant &&
            a.status === b.status,
        ),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe(({ category, merchant, status, from, to }) => {
        this.dates.set({ from, to });
        this.resetSearch();
        this.category.set(category);
        this.merchant.set(merchant);
        this.status.set(status);
        this.resolveCategoryName(category);
        this.fetch(1, false);
      });

    pollWhile(this.watching, () => this.refresh());

    this.destroyRef.onDestroy(() => clearTimeout(this.searchTimer));

    effect((onCleanup) => {
      const element = this.sentinel()?.nativeElement;

      if (element === undefined || typeof IntersectionObserver === 'undefined') {
        return;
      }

      const observer = new IntersectionObserver(
        (entries) => {
          if (entries.some((entry) => entry.isIntersecting)) {
            this.loadMore();
          }
        },
        { rootMargin: PREFETCH_MARGIN },
      );

      observer.observe(element);
      onCleanup(() => observer.disconnect());
    });
  }

  protected filterBy(status: string | null): void {
    if (this.status() === status) {
      return;
    }

    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { status },
      queryParamsHandling: 'merge',
    });
  }

  protected loadMore(): void {
    if (this.loading() || !this.hasMore()) {
      return;
    }

    this.fetch(this.page() + 1, true);
  }

  protected reload(): void {
    this.fetch(this.page() + 1, this.rows().length > 0);
  }

  private resolveCategoryName(category: string | null): void {
    if (category === null || category === 'none' || this.categoryList().length > 0) {
      return;
    }

    this.categories
      .list()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (list) => this.categoryList.set(list),
        error: () => undefined,
      });
  }

  private refresh(): void {
    const pages = this.page();

    if (this.polling || this.loading() || pages < 1) {
      return;
    }

    this.polling = true;

    const sequence = this.sequence;
    const status = this.status();
    const category = this.category();
    const merchant = this.merchant();
    const search = this.searchTerm();
    const order = this.order();

    forkJoin(
      Array.from({ length: pages }, (_, index) =>
        this.receipts.list({
          ...this.dates(),
          status,
          category,
          merchant,
          search,
          order,
          page: index + 1,
        }),
      ),
    )
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (results) => {
          this.polling = false;

          if (sequence !== this.sequence) {
            return;
          }

          this.total.set(results[results.length - 1].totalCount);
          this.countFailed();
          this.rows.set(distinctById(results.flatMap((result) => result.items)));
        },
        error: () => {
          this.polling = false;
        },
      });
  }

  private countFailed(): void {
    this.receipts
      .list({
        ...this.dates(),
        status: 'Failed',
        category: null,
        order: 'newest',
        page: 1,
        pageSize: 1,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({ next: (page) => this.failedCount.set(page.totalCount), error: () => undefined });
  }

  private fetch(page: number, append: boolean): void {
    const sequence = ++this.sequence;

    if (page === 1) {
      this.countFailed();
    }

    this.loading.set(true);
    this.failure.set(null);

    if (!append) {
      this.rows.set([]);
      this.total.set(0);
      this.page.set(0);
    }

    this.receipts
      .list({
        ...this.dates(),
        status: this.status(),
        category: this.category(),
        merchant: this.merchant(),
        search: this.searchTerm(),
        order: this.order(),
        page,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          if (sequence !== this.sequence) {
            return;
          }

          this.loading.set(false);
          this.total.set(result.totalCount);
          this.page.set(result.page);
          this.rows.update((rows) =>
            append ? distinctById([...rows, ...result.items]) : [...result.items],
          );
        },
        error: (error: unknown) => {
          if (sequence !== this.sequence) {
            return;
          }

          this.loading.set(false);
          this.failure.set(failureOf(error));
        },
      });
  }
}

function distinctById(items: readonly ReceiptListItem[]): readonly ReceiptListItem[] {
  const byId = new Map<string, ReceiptListItem>();

  for (const item of items) {
    if (!byId.has(item.id)) {
      byId.set(item.id, item);
    }
  }

  return [...byId.values()];
}

function failureOf(error: unknown): ListFailure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
