import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { ErrorCode, errorCodeOf, problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { RECEIPTS_ROUTE } from '../../../capture/capture.paths';
import { ReceiptThumbnail } from '../../receipt-thumbnail';
import { Receipt, Receipts } from '../../data-access/receipts';

interface DeleteFailure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

@Component({
  selector: 'app-receipt-delete',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, ReceiptThumbnail],
  templateUrl: './receipt-delete.html',
})
export class ReceiptDelete {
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

  protected readonly detailRoute = () => [this.receiptsRoute, this.receiptId()];

  protected readonly receipt = signal<Receipt | null>(null);
  protected readonly loading = signal(false);
  protected readonly failure = signal<DeleteFailure | null>(null);

  protected readonly deleting = signal(false);
  protected readonly deleteFailure = signal<DeleteFailure | null>(null);

  private sequence = 0;

  constructor() {
    const receiptId = this.receiptId();

    if (receiptId !== '') {
      this.fetch(receiptId);
    }
  }

  protected reload(): void {
    const receiptId = this.receiptId();

    if (receiptId !== '') {
      this.fetch(receiptId);
    }
  }

  protected confirmDelete(): void {
    const receiptId = this.receiptId();

    if (receiptId === '' || this.deleting()) {
      return;
    }

    this.deleting.set(true);
    this.deleteFailure.set(null);

    this.receipts
      .remove(receiptId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => this.leave(),
        error: (error: unknown) => {
          if (errorCodeOf(error) === ErrorCode.NotFound) {
            this.leave();

            return;
          }

          this.deleting.set(false);
          this.deleteFailure.set(deleteFailureOf(error));
        },
      });
  }

  protected cancelDelete(): void {
    void this.router.navigate(this.detailRoute());
  }

  protected date(receipt: Receipt): string | null {
    if (receipt.transactionDate === null) {
      return null;
    }

    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
      year: 'numeric',
    }).format(new Date(`${receipt.transactionDate.value}T00:00:00`));
  }

  protected total(receipt: Receipt): string | null {
    if (receipt.total === null) {
      return null;
    }

    return new Intl.NumberFormat(this.translations.language(), {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(receipt.total.value);
  }

  private leave(): void {
    void this.router.navigate([this.receiptsRoute]);
  }

  private fetch(receiptId: string): void {
    const sequence = ++this.sequence;

    this.loading.set(true);
    this.failure.set(null);
    this.deleteFailure.set(null);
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
        },
        error: (error: unknown) => {
          if (sequence !== this.sequence) {
            return;
          }

          this.loading.set(false);

          if (errorCodeOf(error) === ErrorCode.NotFound) {
            this.leave();

            return;
          }

          this.failure.set(failureOf(error));
        },
      });
  }
}

function failureOf(error: unknown): DeleteFailure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}

function deleteFailureOf(error: unknown): DeleteFailure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'delete.failed', traceId: problemDetailsOf(error)?.traceId ?? null };
}
