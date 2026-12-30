import { ReceiptListItem } from './data-access/receipts';

export interface ReceiptMonth {
  readonly key: string;

  readonly start: Date;

  readonly items: readonly ReceiptListItem[];
}

export function groupByMonth(items: readonly ReceiptListItem[]): readonly ReceiptMonth[] {
  const months = new Map<string, { start: Date; items: ReceiptListItem[] }>();

  for (const item of items) {
    const uploaded = new Date(item.uploadedAtUtc);
    const key = monthKey(uploaded);
    const month = months.get(key);

    if (month === undefined) {
      months.set(key, {
        start: new Date(uploaded.getFullYear(), uploaded.getMonth(), 1, 12),
        items: [item],
      });
    } else {
      month.items.push(item);
    }
  }

  return [...months].map(([key, month]) => ({ key, start: month.start, items: month.items }));
}

function monthKey(date: Date): string {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}`;
}
