import { itemName, itemAmount } from '../../item-format';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { ErrorCode, errorCodeOf, problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { pollWhile } from '../../../../core/polling/poll-while';
import {
  RECEIPT_STATUS_WAITING_FOR_QUOTA,
  receiptIsInFlight,
  receiptWaitingExplanation,
} from '../../../../shared/models/receipt-status';
import { ReceiptStatusChip } from '../../../../shared/ui/receipt-status-chip';
import { RECEIPTS_ROUTE } from '../../../capture/capture.paths';
import { CategoryPicker } from '../../category-picker';
import { LearnedRuleToast } from '../../learned-rule-toast';
import { categoryName } from '../../data-access/categories';
import { Receipt, Receipts } from '../../data-access/receipts';
import { ReceiptImageViewer } from '../../receipt-image-viewer';

// Earlier DocumentAI revisions also warned about fields that good receipts often lack.
const RELEVANT_WARNINGS_REVISION = 13;

interface DetailFailure {
  readonly key: TranslationKey;

  readonly traceId: string | null;
}

interface Moment {
  readonly key: TranslationKey;
  readonly at: string;
}

@Component({
  selector: 'app-receipt-detail',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, ReceiptImageViewer, ReceiptStatusChip, CategoryPicker, LearnedRuleToast],
  templateUrl: './receipt-detail.html',
})
export class ReceiptDetail {
  private readonly receipts = inject(Receipts);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly itemName = itemName;
  protected readonly expandedItems = signal(false);
  protected priceLabel(value: number | null): string {
    return itemAmount(value, this.receipt()?.currencyCode ?? null, this.translations.language());
  }

  protected readonly t = this.translations.t;
  protected readonly reanalyzing = signal(false);
  protected readonly reanalysisMessage = signal<TranslationKey | null>(null);

  protected reanalyze(): void {
    const receipt = this.receipt();
    if (this.reanalyzing() || !receipt?.reanalysis?.eligible) return;
    this.reanalyzing.set(true);
    this.reanalysisMessage.set(null);
    this.receipts
      .reanalyze(receipt.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.reanalyzing.set(false);
          if (this.receiptId() !== receipt.id) return;
          this.reanalysisMessage.set('reanalysis.queued');
          this.receipt.update((current) =>
            current
              ? {
                  ...current,
                  status: 'Queued',
                  reanalysis: current.reanalysis
                    ? { ...current.reanalysis, eligible: false }
                    : null,
                }
              : current,
          );
          this.reload();
        },
        error: () => {
          this.reanalyzing.set(false);
          if (this.receiptId() !== receipt.id) return;
          this.reanalysisMessage.set('reanalysis.failure');
          this.reload();
        },
      });
  }
  protected readonly receiptsRoute = RECEIPTS_ROUTE;

  private readonly receiptId = toSignal(
    this.route.paramMap.pipe(map((parameters) => parameters.get('id') ?? '')),
    { initialValue: '' },
  );

  protected readonly receipt = signal<Receipt | null>(null);

  protected readonly image = signal<string | null>(null);

  protected readonly loading = signal(false);
  protected readonly failure = signal<DetailFailure | null>(null);

  protected readonly missing = signal(false);

  protected readonly viewing = signal(false);

  protected readonly currentCategory = computed(() => {
    const category = this.receipt()?.category ?? null;

    return category === null
      ? null
      : {
          id: category.id,
          name: categoryName(category, this.translations.language()),
          colorHex: category.colorHex,
        };
  });

  protected readonly waitingExplanation = computed<string | null>(() => {
    const receipt = this.receipt();

    if (receipt === null || receipt.status !== RECEIPT_STATUS_WAITING_FOR_QUOTA) {
      return null;
    }

    const at = receipt.nextAutomaticRetryAtUtc;
    const key = receiptWaitingExplanation(receipt.waitingReason, at !== null);

    return at === null ? this.t(key) : this.t(key, { date: this.renewsLabel(at) });
  });

  protected readonly canRecategorise = computed(() => {
    const status = this.receipt()?.status;

    return status === 'NeedsReview' || status === 'Confirmed';
  });

  protected readonly needsCheck = computed(() => {
    const analysis = this.receipt()?.reanalysis;

    return (
      this.canRecategorise() &&
      !!analysis?.reasons.some(
        (reason) =>
          reason !== 'ProviderWarning' || analysis.analysisRevision >= RELEVANT_WARNINGS_REVISION,
      )
    );
  });

  protected readonly pickingCategory = signal(false);

  protected readonly categorySaving = signal(false);
  protected readonly categoryFailure = signal<DetailFailure | null>(null);

  protected readonly learnedRule = signal<{
    readonly merchant: string;
    readonly category: string;
    readonly previousCategoryId: string | null;
  } | null>(null);

  private sequence = 0;

  private polling = false;

  private readonly watching = computed(() => {
    const receipt = this.receipt();

    return receipt !== null && receiptIsInFlight(receipt.status);
  });

  protected readonly moments = computed<readonly Moment[]>(() => {
    const receipt = this.receipt();

    if (receipt === null) {
      return [];
    }

    const rows: Moment[] = [{ key: 'detail.photographed', at: receipt.uploadedAtUtc }];

    if (receipt.waitingSinceUtc !== null) {
      rows.push({ key: 'detail.waitingSince', at: receipt.waitingSinceUtc });
    }

    if (receipt.nextAutomaticRetryAtUtc !== null) {
      rows.push({ key: 'detail.nextAttempt', at: receipt.nextAutomaticRetryAtUtc });
    }

    if (receipt.confirmedAtUtc !== null) {
      rows.push({ key: 'detail.confirmed', at: receipt.confirmedAtUtc });
    }

    if (receipt.reanalysis?.analyzedAtUtc) {
      rows.push({ key: 'detail.analyzed', at: receipt.reanalysis.analyzedAtUtc });
    }
    rows.push({ key: 'detail.updated', at: receipt.updatedAtUtc });

    return rows;
  });

  constructor() {
    effect(() => {
      const receiptId = this.receiptId();
      this.reanalysisMessage.set(null);

      untracked(() => this.forgetImage());

      if (receiptId !== '') {
        this.fetch(receiptId);
      }
    });

    pollWhile(this.watching, () => this.refresh());

    this.destroyRef.onDestroy(() => this.forgetImage());
  }

  protected reload(): void {
    const receiptId = this.receiptId();

    if (receiptId !== '') {
      this.fetch(receiptId);
    }
  }

  protected view(): void {
    this.viewing.set(true);
  }

  protected closeViewer(): void {
    this.viewing.set(false);
  }

  protected openCategoryPicker(): void {
    this.categoryFailure.set(null);
    this.learnedRule.set(null);
    this.pickingCategory.set(true);
  }

  protected closeCategoryPicker(): void {
    this.pickingCategory.set(false);
  }

  protected chooseCategory(categoryId: string, silent = false): void {
    const receiptId = this.receiptId();
    const previousCategoryId = this.receipt()?.category?.id ?? null;

    this.pickingCategory.set(false);
    this.learnedRule.set(null);

    if (receiptId === '' || this.categorySaving()) {
      return;
    }

    this.categorySaving.set(true);
    this.categoryFailure.set(null);

    this.receipts
      .correctCategory(receiptId, categoryId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.categorySaving.set(false);
          this.rereadReceipt(receiptId, !silent && result.ruleLearned, previousCategoryId);
        },
        error: (error: unknown) => {
          this.categorySaving.set(false);
          this.categoryFailure.set(categoryFailureOf(error));
        },
      });
  }

  protected undoLearnedRule(): void {
    const learned = this.learnedRule();

    this.learnedRule.set(null);

    if (learned?.previousCategoryId != null) {
      this.chooseCategory(learned.previousCategoryId, true);
    }
  }

  protected dismissLearnedRule(): void {
    this.learnedRule.set(null);
  }

  private renewsLabel(at: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
    }).format(new Date(at));
  }

  protected purchaseDate(date: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
      year: 'numeric',
      timeZone: 'UTC',
    }).format(new Date(date));
  }

  protected moment(at: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
    }).format(new Date(at));
  }

  private refresh(): void {
    const receiptId = this.receiptId();

    if (this.polling || this.loading() || receiptId === '') {
      return;
    }

    this.polling = true;

    const sequence = this.sequence;

    this.receipts
      .get(receiptId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (receipt) => {
          this.polling = false;

          if (sequence === this.sequence) {
            this.receipt.set(receipt);

            if (!receiptIsInFlight(receipt.status)) {
              this.reanalysisMessage.set(null);
            }
          }
        },
        error: () => {
          this.polling = false;
        },
      });
  }

  private rereadReceipt(
    receiptId: string,
    announceLearnedRule = false,
    previousCategoryId: string | null = null,
  ): void {
    const sequence = this.sequence;

    this.receipts
      .get(receiptId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (receipt) => {
          if (sequence !== this.sequence) {
            return;
          }

          this.receipt.set(receipt);

          const merchant = receipt.merchant?.value ?? null;
          const category = receipt.category;

          if (announceLearnedRule && merchant !== null && category !== null) {
            this.learnedRule.set({
              merchant,
              category: categoryName(category, this.translations.language()),
              previousCategoryId,
            });
          }
        },
        error: () => undefined,
      });
  }

  private fetch(receiptId: string): void {
    const sequence = ++this.sequence;

    this.loading.set(true);
    this.failure.set(null);
    this.missing.set(false);
    this.pickingCategory.set(false);
    this.categoryFailure.set(null);
    this.learnedRule.set(null);
    this.receipt.set(null);

    this.receipts
      .get(receiptId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (receipt) => {
          if (sequence !== this.sequence) {
            return;
          }

          this.loading.set(false);
          this.receipt.set(receipt);
          this.fetchImage(receiptId, sequence);
        },
        error: (error: unknown) => {
          if (sequence !== this.sequence) {
            return;
          }

          this.loading.set(false);

          if (errorCodeOf(error) === ErrorCode.NotFound) {
            this.missing.set(true);

            return;
          }

          this.failure.set(failureOf(error));
        },
      });
  }

  private fetchImage(receiptId: string, sequence: number): void {
    this.receipts
      .image(receiptId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (blob) => {
          if (sequence !== this.sequence) {
            return;
          }

          this.image.set(URL.createObjectURL(blob));
        },
        error: () => this.forgetImage(),
      });
  }

  private forgetImage(): void {
    const current = this.image();

    if (current !== null) {
      URL.revokeObjectURL(current);
    }

    this.image.set(null);
    this.viewing.set(false);
  }
}

function failureOf(error: unknown): DetailFailure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}

function categoryFailureOf(error: unknown): DetailFailure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  const code = errorCodeOf(error);

  if (code === ErrorCode.CategoryNotFound) {
    return { key: 'detail.categoryStale', traceId: null };
  }

  if (code === ErrorCode.NotFound || code === ErrorCode.InvalidState) {
    return { key: 'detail.categoryStale', traceId: null };
  }

  return { key: 'detail.categoryFailed', traceId: problemDetailsOf(error)?.traceId ?? null };
}
