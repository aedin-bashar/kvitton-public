import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslationService } from '../../core/i18n/translation.service';
import { MerchantHit, SearchApi, SearchResults } from './data-access/search';

type Slot<T> = T | 'error' | null;

const DEBOUNCE_MS = 250;

export const MIN_QUERY_LENGTH = 2;

export interface ItemRow {
  readonly receiptId: string;
  readonly description: string;
  readonly meta: string;
  readonly price: string | null;
}

export interface MerchantRow {
  readonly merchantId: string;
  readonly name: string;
  readonly meta: string;
}

export interface ReceiptRow {
  readonly receiptId: string;
  readonly title: string;
  readonly meta: string;
  readonly total: string;
  readonly status: string;
}

/** One search box's state: debounced `GET /api/search` plus the rows it renders. Provide per component. */
@Injectable()
export class SearchSession {
  private readonly api = inject(SearchApi);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);
  private readonly t = this.translations.t;

  readonly query = signal('');
  readonly results = signal<Slot<SearchResults>>(null);

  /** Called with the term after each successful search. */
  onSearched: ((term: string) => void) | null = null;

  private inFlight = '';

  private timer: ReturnType<typeof setTimeout> | undefined;

  private readonly known = computed(() => {
    const value = this.results();

    return value === null || value === 'error' ? null : value;
  });

  readonly trimmed = computed(() => this.query().trim());

  readonly idle = computed(() => this.trimmed().length < MIN_QUERY_LENGTH);

  readonly failed = computed(() => this.results() === 'error');

  readonly loading = computed(() => this.results() === null && !this.idle());

  readonly empty = computed(() => {
    const value = this.known();

    return (
      value !== null &&
      value.merchants.length === 0 &&
      value.items.length === 0 &&
      value.receipts.length === 0
    );
  });

  readonly summary = computed(() => {
    void this.translations.language();
    const value = this.known();

    if (value === null || this.empty()) {
      return null;
    }

    const parts: string[] = [];

    if (value.items.length > 0) {
      parts.push(this.count(value.items.length, value.moreItems, 'search.countItems'));
    }

    if (value.merchants.length > 0) {
      parts.push(this.count(value.merchants.length, value.moreMerchants, 'search.countMerchants'));
    }

    if (value.receipts.length > 0) {
      parts.push(this.count(value.receipts.length, value.moreReceipts, 'search.countReceipts'));
    }

    return parts.join(' · ');
  });

  readonly merchantRows = computed<readonly MerchantRow[]>(() => {
    void this.translations.language();

    return (this.known()?.merchants ?? []).map<MerchantRow>((hit) => ({
      merchantId: hit.merchantId,
      name: hit.name,
      meta: this.merchantMeta(hit),
    }));
  });

  readonly itemRows = computed<readonly ItemRow[]>(() => {
    void this.translations.language();

    return (this.known()?.items ?? []).map<ItemRow>((hit) => ({
      receiptId: hit.receiptId,
      description: hit.description,
      meta: this.hitMeta(hit.merchantName, hit.date),
      price: hit.unitPrice === null ? null : this.money(hit.unitPrice, hit.currencyCode),
    }));
  });

  readonly receiptRows = computed<readonly ReceiptRow[]>(() => {
    void this.translations.language();

    return (this.known()?.receipts ?? []).map<ReceiptRow>((hit) => ({
      receiptId: hit.receiptId,
      title: hit.merchantName ?? this.t('search.unknownShop'),
      meta: this.dateLabel(hit.date) ?? this.t('search.noDate'),
      total: this.money(hit.total, hit.currencyCode),
      status: hit.status,
    }));
  });

  input(value: string): void {
    this.query.set(value);

    if (this.timer !== undefined) {
      clearTimeout(this.timer);
    }

    const term = value.trim();

    if (term.length < MIN_QUERY_LENGTH) {
      this.results.set(this.known());
      this.inFlight = '';

      return;
    }

    this.results.set(null);
    this.timer = setTimeout(() => this.run(term), DEBOUNCE_MS);
  }

  retry(): void {
    const term = this.trimmed();

    if (term.length >= MIN_QUERY_LENGTH) {
      this.results.set(null);
      this.run(term);
    }
  }

  private run(term: string): void {
    this.inFlight = term;

    this.api
      .search(term)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (value) => {
          if (this.inFlight === term) {
            this.results.set(value);
            this.onSearched?.(term);
          }
        },
        error: () => {
          if (this.inFlight === term) {
            this.results.set('error');
          }
        },
      });
  }

  private count(
    shown: number,
    more: boolean,
    key: 'search.countItems' | 'search.countMerchants' | 'search.countReceipts',
  ): string {
    return this.t(key, {
      count: more ? `${shown}+` : `${shown}`,
    });
  }

  private merchantMeta(hit: MerchantHit): string {
    const visits =
      hit.visits === 1
        ? this.t('search.oneVisit')
        : this.t('search.visits', { count: `${hit.visits}` });

    return `${visits} · ${this.money(hit.totalSpent, hit.currencyCode)}`;
  }

  private hitMeta(merchantName: string | null, date: string | null): string {
    const shop = merchantName ?? this.t('search.unknownShop');
    const when = this.dateLabel(date);

    return when === null ? shop : `${shop} · ${when}`;
  }

  private dateLabel(date: string | null): string | null {
    if (date === null) {
      return null;
    }

    const parsed = new Date(`${date}T00:00:00`);

    return Number.isNaN(parsed.getTime())
      ? date
      : new Intl.DateTimeFormat(this.translations.language(), {
          day: 'numeric',
          month: 'long',
          year: 'numeric',
        }).format(parsed);
  }

  private money(value: number, code: string | null): string {
    const currency = code ?? 'SEK';

    if (currency !== 'SEK') {
      return new Intl.NumberFormat(this.translations.language(), {
        style: 'currency',
        currency,
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
      }).format(value);
    }

    return new Intl.NumberFormat(this.translations.language(), {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(value);
  }
}
