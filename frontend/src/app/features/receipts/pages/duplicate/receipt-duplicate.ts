import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  WritableSignal,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { ErrorCode, errorCodeOf, problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { ReceiptStatusChip } from '../../../../shared/ui/receipt-status-chip';
import { RECEIPTS_ROUTE } from '../../../capture/capture.paths';
import { Receipt, ReceiptDuplicate as DuplicateFlag, Receipts } from '../../data-access/receipts';

interface CompareFailure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface DifferenceRow {
  readonly labelKey: TranslationKey;
  readonly text: string;
}

@Component({
  selector: 'app-receipt-duplicate',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, ReceiptStatusChip],
  templateUrl: './receipt-duplicate.html',
})
export class ReceiptDuplicate {
  private readonly receipts = inject(Receipts);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;
  protected readonly receiptsRoute = RECEIPTS_ROUTE;

  private readonly receiptId = toSignal(
    this.route.paramMap.pipe(map((parameters) => parameters.get('id') ?? '')),
    { initialValue: '' },
  );

  protected readonly reviewRoute = computed(() => [this.receiptsRoute, this.receiptId(), 'review']);

  protected readonly copy = signal<Receipt | null>(null);

  protected readonly original = signal<Receipt | null>(null);

  protected readonly duplicate = signal<DuplicateFlag | null>(null);

  protected readonly copyImage = signal<string | null>(null);
  protected readonly originalImage = signal<string | null>(null);

  protected readonly loading = signal(false);
  protected readonly failure = signal<CompareFailure | null>(null);

  protected readonly missing = signal(false);

  protected readonly nothing = signal(false);

  protected readonly resolving = signal(false);
  protected readonly resolveFailure = signal<CompareFailure | null>(null);

  private sequence = 0;

  protected readonly merchantName = computed(() => {
    const name = this.copy()?.merchant?.value ?? this.original()?.merchant?.value ?? null;

    return name ?? this.t('receipts.unknownMerchant');
  });

  protected readonly differences = computed<readonly DifferenceRow[]>(() => {
    const original = this.original();
    const copy = this.copy();

    if (original === null || copy === null) {
      return [];
    }

    return [
      this.textRow(
        'duplicateCompare.merchant',
        'duplicateCompare.merchantIdentical',
        original.merchant?.value ?? null,
        copy.merchant?.value ?? null,
      ),
      this.dateRow(original.transactionDate?.value ?? null, copy.transactionDate?.value ?? null),
      this.totalRow(original.total?.value ?? null, copy.total?.value ?? null),
    ];
  });

  constructor() {
    effect(() => {
      const receiptId = this.receiptId();

      untracked(() => this.forgetImages());

      if (receiptId !== '') {
        this.fetch(receiptId);
      }
    });

    this.destroyRef.onDestroy(() => this.forgetImages());
  }

  protected reload(): void {
    const receiptId = this.receiptId();

    if (receiptId !== '') {
      this.fetch(receiptId);
    }
  }

  protected keepBoth(): void {
    const receiptId = this.receiptId();
    const duplicate = this.duplicate();

    if (receiptId === '' || duplicate === null || this.resolving()) {
      return;
    }

    this.resolving.set(true);
    this.resolveFailure.set(null);

    this.receipts
      .resolveDuplicate(receiptId, {
        matchedReceiptId: duplicate.matchedReceiptId,
        resolution: 'KeptBoth',
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.resolving.set(false);
          void this.router.navigate(this.reviewRoute());
        },
        error: (error: unknown) => {
          this.resolving.set(false);
          this.resolveFailure.set(resolveFailureOf(error));
        },
      });
  }

  protected meta(receipt: Receipt): string {
    const count = receipt.items.length;

    if (receipt.transactionTime === null) {
      return this.t('reviewReceipt.items', { count });
    }

    return this.t('duplicateCompare.timeAndItems', {
      time: receipt.transactionTime.value.slice(0, 5),
      count,
    });
  }

  protected date(receipt: Receipt): string | null {
    return receipt.transactionDate === null ? null : this.formatDate(receipt.transactionDate.value);
  }

  protected total(receipt: Receipt): string | null {
    return receipt.total === null ? null : this.formatAmount(receipt.total.value);
  }

  private textRow(
    labelKey: TranslationKey,
    identicalKey: TranslationKey,
    a: string | null,
    b: string | null,
  ): DifferenceRow {
    return {
      labelKey,
      text: a !== null && a === b ? this.t(identicalKey) : `${a ?? '—'} / ${b ?? '—'}`,
    };
  }

  private dateRow(a: string | null, b: string | null): DifferenceRow {
    return {
      labelKey: 'duplicateCompare.date',
      text:
        a !== null && a === b
          ? this.t('duplicateCompare.dateIdentical')
          : `${this.formatDate(a)} / ${this.formatDate(b)}`,
    };
  }

  private totalRow(a: number | null, b: number | null): DifferenceRow {
    const identical = a !== null && b !== null && Math.abs(a - b) < 0.005;

    return {
      labelKey: 'duplicateCompare.total',
      text: identical
        ? this.t('duplicateCompare.totalIdentical')
        : `${this.formatAmount(a)} / ${this.formatAmount(b)}`,
    };
  }

  private formatDate(value: string | null): string {
    if (value === null) {
      return '—';
    }

    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
    }).format(new Date(`${value}T00:00:00`));
  }

  private formatAmount(value: number | null): string {
    if (value === null) {
      return '—';
    }

    return new Intl.NumberFormat(this.translations.language(), {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(value);
  }

  private fetch(receiptId: string): void {
    const sequence = ++this.sequence;

    this.loading.set(true);
    this.failure.set(null);
    this.missing.set(false);
    this.nothing.set(false);
    this.resolveFailure.set(null);
    this.copy.set(null);
    this.original.set(null);
    this.duplicate.set(null);

    this.receipts
      .get(receiptId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (receipt) => {
          if (sequence !== this.sequence) {
            return;
          }

          this.loading.set(false);
          this.copy.set(receipt);

          const pending = receipt.duplicates.find((entry) => entry.resolution === 'Pending');

          if (pending === undefined) {
            this.nothing.set(true);

            return;
          }

          this.fetchImage(receiptId, sequence, this.copyImage);
          this.duplicate.set(pending);
          this.fetchOriginal(pending.matchedReceiptId, sequence);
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

  private fetchOriginal(matchedReceiptId: string, sequence: number): void {
    this.receipts
      .get(matchedReceiptId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (receipt) => {
          if (sequence !== this.sequence) {
            return;
          }

          this.original.set(receipt);
          this.fetchImage(matchedReceiptId, sequence, this.originalImage);
        },
        error: (error: unknown) => {
          if (sequence !== this.sequence) {
            return;
          }

          this.failure.set(failureOf(error));
        },
      });
  }

  private fetchImage(
    receiptId: string,
    sequence: number,
    into: WritableSignal<string | null>,
  ): void {
    this.receipts
      .thumbnail(receiptId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (blob) => {
          if (sequence !== this.sequence) {
            return;
          }

          into.set(URL.createObjectURL(blob));
        },
        error: () => undefined,
      });
  }

  private forgetImages(): void {
    for (const image of [this.copyImage, this.originalImage]) {
      const current = image();

      if (current !== null) {
        URL.revokeObjectURL(current);
        image.set(null);
      }
    }
  }
}

function failureOf(error: unknown): CompareFailure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}

function resolveFailureOf(error: unknown): CompareFailure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  const code = errorCodeOf(error);

  if (code === ErrorCode.NotFound || code === ErrorCode.InvalidState) {
    return { key: 'duplicateCompare.staleWarning', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
