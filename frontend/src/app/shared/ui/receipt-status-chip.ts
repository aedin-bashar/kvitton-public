import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { TranslationService } from '../../core/i18n/translation.service';
import {
  RECEIPT_STATUS_WAITING_FOR_QUOTA,
  receiptStatusChip,
  receiptStatusLabel,
  receiptWaitingExplanation,
} from '../models/receipt-status';

let tooltips = 0;

@Component({
  selector: 'app-receipt-status-chip',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './receipt-status-chip.html',
  host: { class: 'tip-anchor', '(mouseleave)': 'restore()' },
})
export class ReceiptStatusChip {
  private readonly translations = inject(TranslationService);

  readonly status = input.required<string>();

  readonly waitingReason = input<string | null>(null);

  readonly nextAutomaticRetryAtUtc = input<string | null>(null);

  protected readonly tooltipId = `receipt-status-tooltip-${++tooltips}`;

  protected readonly dismissed = signal(false);

  protected readonly label = computed(() => {
    const key = receiptStatusLabel(this.status());

    return key === null ? null : this.translations.t(key);
  });

  protected readonly className = computed(
    () => receiptStatusChip(this.status())?.className ?? 'chip-queued',
  );

  protected readonly glyph = computed(() => receiptStatusChip(this.status())?.glyph ?? '');

  protected readonly waiting = computed(
    () => this.status() === RECEIPT_STATUS_WAITING_FOR_QUOTA && this.label() !== null,
  );

  protected readonly explanation = computed(() => {
    const at = this.nextAutomaticRetryAtUtc();
    const key = receiptWaitingExplanation(this.waitingReason(), at !== null);

    return at === null
      ? this.translations.t(key)
      : this.translations.t(key, { date: this.renewsLabel(at) });
  });

  protected dismiss(): void {
    this.dismissed.set(true);
  }

  protected restore(): void {
    this.dismissed.set(false);
  }

  private renewsLabel(at: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
    }).format(new Date(at));
  }
}
