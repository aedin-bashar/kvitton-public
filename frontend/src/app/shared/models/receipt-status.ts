import { TranslationKey } from '../../core/i18n/translations';

export const RECEIPT_STATUS_WAITING_FOR_QUOTA = 'WaitingForQuota';

export const RECEIPT_STATUS_LABELS: Readonly<Record<string, TranslationKey>> = {
  Uploaded: 'status.uploaded',
  Queued: 'status.queued',
  Processing: 'status.processing',
  WaitingForQuota: 'status.waitingForQuota',
  NeedsReview: 'status.needsReview',
  Confirmed: 'status.confirmed',
  Failed: 'status.failed',
};

const RECEIPT_STATUSES_IN_FLIGHT: readonly string[] = ['Queued', 'Processing'];

export function receiptIsInFlight(status: string): boolean {
  return RECEIPT_STATUSES_IN_FLIGHT.includes(status);
}

export const RECEIPT_STATUSES: readonly string[] = Object.keys(RECEIPT_STATUS_LABELS);

export interface ReceiptStatusChip {
  readonly className: string;
  readonly glyph: string;
}

const RECEIPT_STATUS_CHIPS: Readonly<Record<string, ReceiptStatusChip>> = {
  Uploaded: { className: 'chip-queued', glyph: '⏱' },
  Queued: { className: 'chip-queued', glyph: '⏱' },
  Processing: { className: 'chip-processing', glyph: '◐' },
  WaitingForQuota: { className: 'chip-waiting', glyph: '⏳' },
  NeedsReview: { className: 'chip-saved', glyph: '✓' },
  Confirmed: { className: 'chip-saved', glyph: '✓' },
  Failed: { className: 'chip-failed', glyph: '⚠' },
};

export function receiptStatusLabel(status: string): TranslationKey | null {
  return RECEIPT_STATUS_LABELS[status] ?? null;
}

export function receiptStatusChip(status: string): ReceiptStatusChip | null {
  return RECEIPT_STATUS_CHIPS[status] ?? null;
}

interface WaitingExplanation {
  readonly dated: TranslationKey;
  readonly undated: TranslationKey;
}

const RECEIPT_WAITING_EXPLANATIONS: Readonly<Record<string, WaitingExplanation>> = {
  MonthlyFreeQuotaExhausted: {
    dated: 'waiting.monthlyQuota',
    undated: 'waiting.monthlyQuota.undated',
  },
  UserMonthlyCapReached: { dated: 'waiting.userCap', undated: 'waiting.userCap.undated' },
  ProviderUnavailable: { dated: 'waiting.provider', undated: 'waiting.provider' },
};

export function receiptWaitingExplanation(
  reason: string | null,
  retryDateKnown: boolean,
): TranslationKey {
  const explanation = reason === null ? undefined : RECEIPT_WAITING_EXPLANATIONS[reason];

  if (explanation === undefined) {
    return 'waiting.unknown';
  }

  return retryDateKnown ? explanation.dated : explanation.undated;
}

export interface SimpleReceiptStatus {
  readonly key: TranslationKey;
  readonly className: string;
}

export function simpleReceiptStatus(status: string): SimpleReceiptStatus | null {
  switch (status) {
    case 'Uploaded':
    case 'Queued':
    case 'Processing':
      return { key: 'status.reading', className: 'chip-processing' };
    case 'WaitingForQuota':
      return { key: 'status.waiting', className: 'chip-waiting' };
    case 'Failed':
      return { key: 'status.failed', className: 'chip-failed' };
    default:
      return null;
  }
}
