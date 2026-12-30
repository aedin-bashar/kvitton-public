import { InsightsPeriodCaption } from '../../ui/insights-period-caption';
import { Location } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { ErrorCode, errorCodeOf, problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { RECEIPTS_ROUTE } from '../../../capture/capture.paths';
import { MerchantSpending, MerchantInsights } from '../../data-access/merchant-insights';

interface MerchantFailure {
  readonly key: TranslationKey;

  readonly traceId: string | null;
}

interface UsualItemRow {
  readonly description: string;
  readonly timesBought: number;
  readonly price: string | null;
}

@Component({
  selector: 'app-merchant-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [InsightsPeriodCaption, RouterLink],
  templateUrl: './merchant-page.html',
})
export class MerchantPage {
  private readonly merchants = inject(MerchantInsights);
  private readonly route = inject(ActivatedRoute);
  private readonly location = inject(Location);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;
  protected readonly receiptsRoute = RECEIPTS_ROUTE;

  private readonly merchantId = toSignal(
    this.route.paramMap.pipe(map((parameters) => parameters.get('id') ?? '')),
    { initialValue: '' },
  );

  /** `?period=all` (search hits, a receipt's shop link) shows the whole history, not the insights month. */
  protected readonly allHistory = toSignal(
    this.route.queryParamMap.pipe(map((parameters) => parameters.get('period') === 'all')),
    { initialValue: false },
  );

  protected readonly spending = signal<MerchantSpending | null>(null);
  protected readonly loading = signal(false);
  protected readonly failure = signal<MerchantFailure | null>(null);

  protected readonly missing = signal(false);

  private sequence = 0;

  protected readonly address = computed(() => {
    const shop = this.spending();

    if (shop === null) {
      return null;
    }

    const parts = [shop.address, shop.city].filter((part): part is string => part !== null);

    return parts.length === 0 ? null : parts.join(', ');
  });

  protected readonly visitSpan = computed(() => {
    const shop = this.spending();

    if (shop === null || shop.firstVisit === null || shop.lastVisit === null) {
      return null;
    }

    return this.t('merchant.firstAndLast', {
      first: this.day(shop.firstVisit),
      last: this.day(shop.lastVisit),
    });
  });

  protected readonly usualItems = computed<readonly UsualItemRow[]>(() => {
    const shop = this.spending();

    if (shop === null) {
      return [];
    }

    return shop.usualItems.map((item) => ({
      description: item.description,
      timesBought: item.timesBought,
      price: item.lastPrice === null ? null : this.price(item.lastPrice),
    }));
  });

  constructor() {
    effect(() => {
      const merchantId = this.merchantId();
      const allHistory = this.allHistory();

      if (merchantId !== '') {
        this.fetch(merchantId, allHistory);
      }
    });
  }

  protected back(): void {
    this.location.back();
  }

  protected reload(): void {
    const merchantId = this.merchantId();

    if (merchantId !== '') {
      this.fetch(merchantId, this.allHistory());
    }
  }

  protected amount(value: number): string {
    return new Intl.NumberFormat(this.translations.language(), {
      maximumFractionDigits: 0,
    }).format(value);
  }

  protected price(value: number): string {
    return new Intl.NumberFormat(this.translations.language(), {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(value);
  }

  private day(date: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
      year: 'numeric',
    }).format(new Date(date));
  }

  private fetch(merchantId: string, allHistory: boolean): void {
    const sequence = ++this.sequence;

    this.loading.set(true);
    this.failure.set(null);
    this.missing.set(false);
    this.spending.set(null);

    this.merchants
      .get(merchantId, allHistory)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (spending) => {
          if (sequence !== this.sequence) {
            return;
          }

          this.loading.set(false);
          this.spending.set(spending);
        },
        error: (error: unknown) => {
          if (sequence !== this.sequence) {
            return;
          }

          this.loading.set(false);

          if (errorCodeOf(error) === ErrorCode.MerchantNotFound) {
            this.missing.set(true);

            return;
          }

          this.failure.set(failureOf(error));
        },
      });
  }
}

function failureOf(error: unknown): MerchantFailure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
