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
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { ErrorCode, errorCodeOf, problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { RECEIPTS_ROUTE } from '../../../capture/capture.paths';
import { CategoryPicker } from '../../category-picker';
import { LearnedRuleToast } from '../../learned-rule-toast';
import { categoryName } from '../../data-access/categories';
import {
  Receipt,
  ReceiptCorrections,
  ReceiptField,
  ReceiptItem,
  ReceiptItemCorrection,
  ReceiptTotalsCheck,
  Receipts,
} from '../../data-access/receipts';
import { ReceiptImageViewer } from '../../receipt-image-viewer';

interface ReviewFailure {
  readonly key: TranslationKey;

  readonly traceId: string | null;
}

const LOW_CONFIDENCE_THRESHOLD = 0.9;

type ReviewFieldKind = 'text' | 'date' | 'time' | 'number';

interface TotalsBadge {
  readonly className: 'chip-saved' | 'chip-failed';
  readonly labelKey: TranslationKey;
}

interface ReviewFieldDescriptor {
  readonly key: string;
  readonly controlName:
    'merchant' | 'transactionDate' | 'transactionTime' | 'subtotal' | 'totalTax' | 'tip' | 'total';
  readonly labelKey: TranslationKey;
  readonly kind: ReviewFieldKind;
  readonly valueClass: string;
  readonly maxLength: number | null;

  readonly confidence: number | null;
  readonly isLow: boolean;

  readonly percentage: number;

  readonly totalsBadge: TotalsBadge | null;
}

function reviewField(
  key: string,
  controlName: ReviewFieldDescriptor['controlName'],
  labelKey: TranslationKey,
  kind: ReviewFieldKind,
  valueClass: string,
  maxLength: number | null,
  field: ReceiptField<unknown> | null,
  totalsCheck: ReceiptTotalsCheck | null = null,
): ReviewFieldDescriptor {
  const confidence = field?.confidence ?? null;
  const isLow = confidence !== null && confidence < LOW_CONFIDENCE_THRESHOLD;

  return {
    key,
    controlName,
    labelKey,
    kind,
    valueClass,
    maxLength,
    confidence,
    isLow,
    percentage: confidence === null ? 0 : Math.round(confidence * 100),
    totalsBadge: isLow ? null : totalsBadgeOf(totalsCheck),
  };
}

function totalsBadgeOf(totalsCheck: ReceiptTotalsCheck | null): TotalsBadge | null {
  switch (totalsCheck?.status) {
    case 'Consistent':
      return { className: 'chip-saved', labelKey: 'reviewReceipt.totalsConsistent' };
    case 'Inconsistent':
      return { className: 'chip-failed', labelKey: 'reviewReceipt.totalsInconsistent' };
    default:
      return null;
  }
}

interface EditableReceiptItem {
  readonly key: string;
  readonly id: string | null;
  readonly description: string;
  readonly quantity: number | null;
  readonly unitPrice: number | null;
  readonly totalPrice: number | null;
  readonly vatRate: number | null;
  readonly productCode: string | null;

  readonly confidence: number | null;
}

function editableItemOf(item: ReceiptItem): EditableReceiptItem {
  return {
    key: item.id,
    id: item.id,
    description: item.description,
    quantity: item.quantity,
    unitPrice: item.unitPrice,
    totalPrice: item.totalPrice,
    vatRate: item.vatRate,
    productCode: item.productCode,
    confidence: item.confidence,
  };
}

function itemCorrectionOf(item: EditableReceiptItem): ReceiptItemCorrection {
  return {
    id: item.id,
    description: item.description,
    quantity: item.quantity,
    unitPrice: item.unitPrice,
    totalPrice: item.totalPrice,
    vatRate: item.vatRate,
    productCode: item.productCode,
  };
}

function numberFromInput(event: Event): number | null {
  const value = (event.target as HTMLInputElement).value.trim();

  if (value === '') {
    return null;
  }

  const parsed = Number(value);

  return Number.isNaN(parsed) ? null : parsed;
}

@Component({
  selector: 'app-receipt-review',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, ReceiptImageViewer, CategoryPicker, LearnedRuleToast],
  templateUrl: './receipt-review.html',
})
export class ReceiptReview {
  private readonly receipts = inject(Receipts);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);
  private readonly formBuilder = inject(FormBuilder);

  protected readonly t = this.translations.t;
  protected readonly receiptsRoute = RECEIPTS_ROUTE;

  private readonly receiptId = toSignal(
    this.route.paramMap.pipe(map((parameters) => parameters.get('id') ?? '')),
    { initialValue: '' },
  );

  protected readonly detailRoute = computed(() => [this.receiptsRoute, this.receiptId()]);

  protected readonly duplicateRoute = computed(() => [
    this.receiptsRoute,
    this.receiptId(),
    'duplicate',
  ]);

  protected readonly receipt = signal<Receipt | null>(null);

  protected readonly orderedFields = computed<readonly ReviewFieldDescriptor[]>(() => {
    const receipt = this.receipt();

    if (receipt === null) {
      return [];
    }

    return [
      reviewField(
        'merchant',
        'merchant',
        'reviewReceipt.merchant',
        'text',
        '',
        200,
        receipt.merchant,
      ),
      reviewField(
        'transactionDate',
        'transactionDate',
        'reviewReceipt.date',
        'date',
        '',
        null,
        receipt.transactionDate,
      ),
      reviewField(
        'transactionTime',
        'transactionTime',
        'reviewReceipt.time',
        'time',
        '',
        null,
        receipt.transactionTime,
      ),
      reviewField(
        'subtotal',
        'subtotal',
        'reviewReceipt.subtotal',
        'number',
        'tabular-nums',
        null,
        receipt.subtotal,
      ),
      reviewField(
        'totalTax',
        'totalTax',
        'reviewReceipt.tax',
        'number',
        'tabular-nums',
        null,
        receipt.totalTax,
      ),
      reviewField('tip', 'tip', 'reviewReceipt.tip', 'number', 'tabular-nums', null, receipt.tip),
      reviewField(
        'total',
        'total',
        'reviewReceipt.total',
        'number',
        'text-xl font-bold tabular-nums',
        null,
        receipt.total,
        receipt.totalsCheck,
      ),
    ].sort(
      (a, b) =>
        (a.confidence ?? Number.POSITIVE_INFINITY) - (b.confidence ?? Number.POSITIVE_INFINITY),
    );
  });

  protected readonly lowConfidenceCount = computed(
    () => this.orderedFields().filter((field) => field.isLow).length,
  );

  protected readonly pendingDuplicate = computed(
    () =>
      this.receipt()?.duplicates.find((duplicate) => duplicate.resolution === 'Pending') ?? null,
  );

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

  protected readonly pickingCategory = signal(false);

  protected readonly categorySaving = signal(false);
  protected readonly categoryFailure = signal<ReviewFailure | null>(null);

  protected readonly learnedRule = signal<{
    readonly merchant: string;
    readonly category: string;
    readonly previousCategoryId: string | null;
  } | null>(null);

  protected readonly image = signal<string | null>(null);

  protected readonly loading = signal(false);
  protected readonly failure = signal<ReviewFailure | null>(null);

  protected readonly missing = signal(false);

  protected readonly viewing = signal(false);

  protected readonly saving = signal(false);
  protected readonly saveFailure = signal<ReviewFailure | null>(null);
  protected readonly saved = signal(false);

  protected readonly items = signal<readonly EditableReceiptItem[]>([]);

  private nextNewItemKey = 0;

  private sequence = 0;

  protected readonly form = this.formBuilder.group({
    merchant: this.formBuilder.control('', { nonNullable: true }),
    transactionDate: this.formBuilder.control('', { nonNullable: true }),
    transactionTime: this.formBuilder.control('', { nonNullable: true }),
    currencyCode: this.formBuilder.control('', { nonNullable: true }),
    subtotal: this.formBuilder.control<number | null>(null),
    totalTax: this.formBuilder.control<number | null>(null),
    tip: this.formBuilder.control<number | null>(null),
    total: this.formBuilder.control<number | null>(null),
  });

  constructor() {
    effect(() => {
      const receiptId = this.receiptId();

      untracked(() => this.forgetImage());

      if (receiptId !== '') {
        this.fetch(receiptId);
      }
    });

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

  protected readonly editingItem = signal<string | null>(null);

  protected readonly itemName = itemName;

  protected itemConfidence(value: number | null): string | null {
    return value !== null && value < LOW_CONFIDENCE_THRESHOLD
      ? String(Math.round(value * 100))
      : null;
  }

  protected quantityLabel(value: number): string {
    return value.toLocaleString(this.translations.language());
  }

  protected priceLabel(price: number | null): string {
    return itemAmount(price, this.form.controls.currencyCode.value, this.translations.language());
  }

  protected incompleteItems(): boolean {
    const total = this.form.controls.total.value;
    const items = this.items();
    if (total === null || !items.length) return false;
    return (
      items.some((item) => item.totalPrice === null) ||
      Math.round(total * 100) !==
        items.reduce((sum, item) => sum + Math.round((item.totalPrice ?? 0) * 100), 0)
    );
  }

  protected addItem(): void {
    const item: EditableReceiptItem = {
      key: `new-${this.nextNewItemKey++}`,
      id: null,
      description: '',
      quantity: null,
      unitPrice: null,
      totalPrice: null,
      vatRate: null,
      productCode: null,
      confidence: null,
    };

    this.items.update((items) => [...items, item]);
    this.editingItem.set(item.key);
  }

  protected removeItem(key: string): void {
    this.editingItem.set(null);
    this.items.update((items) => items.filter((item) => item.key !== key));
  }

  protected updateItemDescription(key: string, event: Event): void {
    const description = (event.target as HTMLInputElement).value;

    this.patchItem(key, { description });
  }

  protected updateItemQuantity(key: string, event: Event): void {
    this.patchItem(key, { quantity: numberFromInput(event) });
  }

  protected updateItemPrice(key: string, event: Event): void {
    this.patchItem(key, { totalPrice: numberFromInput(event) });
  }

  private patchItem(key: string, patch: Partial<EditableReceiptItem>): void {
    this.items.update((items) =>
      items.map((item) => (item.key === key ? { ...item, ...patch } : item)),
    );
  }

  protected save(): void {
    const receiptId = this.receiptId();
    const receipt = this.receipt();

    if (receiptId === '' || receipt === null || this.saving()) {
      return;
    }

    const values = this.form.getRawValue();
    const merchant = values.merchant.trim();
    const transactionDate = values.transactionDate.trim();
    const transactionTime = values.transactionTime.trim();
    const currencyCode = values.currencyCode.trim();

    const hasAmount =
      values.subtotal !== null ||
      values.totalTax !== null ||
      values.tip !== null ||
      values.total !== null;

    this.saved.set(false);

    if (hasAmount && currencyCode === '') {
      this.saveFailure.set({ key: 'reviewReceipt.currencyRequired', traceId: null });

      return;
    }

    const corrections: ReceiptCorrections = {
      merchant: merchant === '' ? null : merchant,
      transactionDate: transactionDate === '' ? null : transactionDate,
      transactionTime: transactionTime === '' ? null : transactionTime,
      currencyCode: currencyCode === '' ? null : currencyCode.toUpperCase(),
      subtotal: values.subtotal,
      totalTax: values.totalTax,
      tip: values.tip,
      total: values.total,
      items: this.items().map(itemCorrectionOf),
    };

    this.saving.set(true);
    this.saveFailure.set(null);

    this.receipts
      .update(receiptId, corrections)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.saved.set(true);
          this.refetch(receiptId);
        },
        error: (error: unknown) => {
          this.saving.set(false);
          this.saveFailure.set(actionFailureOf(error));
        },
      });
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
          this.refetch(receiptId, !silent && result.ruleLearned, previousCategoryId);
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

  private fetch(receiptId: string): void {
    const sequence = ++this.sequence;

    this.loading.set(true);
    this.failure.set(null);
    this.missing.set(false);
    this.saveFailure.set(null);
    this.saved.set(false);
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
          this.applyReceipt(receipt);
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

  private refetch(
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

          this.applyReceipt(receipt);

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

  private applyReceipt(receipt: Receipt): void {
    this.receipt.set(receipt);
    this.editingItem.set(null);
    this.items.set(receipt.items.map(editableItemOf));

    this.form.reset({
      merchant: receipt.merchant?.value ?? '',
      transactionDate: receipt.transactionDate?.value ?? '',
      transactionTime: receipt.transactionTime?.value ?? '',
      currencyCode: receipt.currencyCode ?? '',
      subtotal: receipt.subtotal?.value ?? null,
      totalTax: receipt.totalTax?.value ?? null,
      tip: receipt.tip?.value ?? null,
      total: receipt.total?.value ?? null,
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

function failureOf(error: unknown): ReviewFailure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}

function actionFailureOf(error: unknown): ReviewFailure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  const code = errorCodeOf(error);

  if (code === ErrorCode.NotFound || code === ErrorCode.InvalidState) {
    return { key: 'reviewReceipt.notOpen', traceId: null };
  }

  if (code === ErrorCode.ValidationFailed) {
    return { key: 'error.validationFailed', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}

function categoryFailureOf(error: unknown): ReviewFailure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  const code = errorCodeOf(error);

  if (code === ErrorCode.CategoryNotFound) {
    return { key: 'reviewReceipt.categoryStale', traceId: null };
  }

  if (code === ErrorCode.NotFound || code === ErrorCode.InvalidState) {
    return { key: 'reviewReceipt.notOpen', traceId: null };
  }

  return {
    key: 'reviewReceipt.categoryFailed',
    traceId: problemDetailsOf(error)?.traceId ?? null,
  };
}
