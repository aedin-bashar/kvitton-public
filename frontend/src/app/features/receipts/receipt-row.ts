import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslationService } from '../../core/i18n/translation.service';
import { simpleReceiptStatus } from '../../shared/models/receipt-status';
import { formatMoney, formatShortDate } from '../../shared/format/money';
import { ReceiptListItem } from './data-access/receipts';
import { ReceiptThumbnail } from './receipt-thumbnail';

@Component({
  selector: 'app-receipt-row',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, ReceiptThumbnail],
  template: `
    <a
      class="hover:bg-page flex min-h-16 items-center gap-3 px-4 py-3"
      [routerLink]="['/receipts', item().id]"
    >
      <app-receipt-thumbnail [receiptId]="item().id" />
      <span class="min-w-0 flex-1">
        <span class="block truncate text-sm font-semibold">{{ merchant() }}</span>
        <span class="text-muted block truncate text-xs">
          {{ date() }}
          @if (category(); as name) {
            · {{ name }}
          }
        </span>
      </span>
      <span class="flex shrink-0 flex-col items-end gap-1">
        @if (item().totalAmount !== null) {
          <span class="text-sm font-bold tabular-nums">{{ amount() }}</span>
        }
        @if (status(); as badge) {
          <span class="chip {{ badge.className }}">{{ t(badge.key) }}</span>
        }
      </span>
    </a>
  `,
})
export class ReceiptRow {
  private readonly translations = inject(TranslationService);
  protected readonly t = this.translations.t;

  readonly item = input.required<ReceiptListItem>();

  protected readonly status = computed(() => simpleReceiptStatus(this.item().status));

  protected readonly merchant = computed(() => {
    const item = this.item();
    if (item.merchantName) return item.merchantName;
    return simpleReceiptStatus(item.status)?.key === 'status.reading'
      ? this.t('receipts.reading')
      : this.t('receipts.unknownMerchant');
  });

  protected readonly date = computed(() =>
    formatShortDate(
      this.item().purchaseDate ?? this.item().uploadedAtUtc,
      this.translations.language(),
    ),
  );

  protected readonly category = computed(() => {
    const item = this.item();
    return (
      (this.translations.language() === 'en' ? item.categoryNameEn : item.categoryNameSv) ?? null
    );
  });

  protected readonly amount = computed(() =>
    formatMoney(this.item().totalAmount, this.item().currencyCode, this.translations.language()),
  );
}
