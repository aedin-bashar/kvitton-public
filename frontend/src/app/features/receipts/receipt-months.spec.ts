import { ReceiptListItem } from './data-access/receipts';
import { groupByMonth } from './receipt-months';

function uploaded(id: string, at: string): ReceiptListItem {
  return {
    id,
    status: 'Queued',
    waitingReason: null,
    failureReason: null,
    nextAutomaticRetryAtUtc: null,
    uploadedAtUtc: at,
    merchantName: null,
    totalAmount: null,
    currencyCode: null,
  };
}

function localIso(year: number, month: number, day: number, hour: number, minute: number): string {
  return new Date(year, month - 1, day, hour, minute).toISOString();
}

describe('groupByMonth', () => {
  it('puts a month’s receipts under one heading, in the order they arrived', () => {
    const months = groupByMonth([
      uploaded('a', localIso(2026, 7, 28, 9, 12)),
      uploaded('b', localIso(2026, 7, 25, 17, 4)),
      uploaded('c', localIso(2026, 6, 30, 8, 0)),
    ]);

    expect(months.map((month) => month.key)).toEqual(['2026-07', '2026-06']);
    expect(months[0].items.map((item) => item.id)).toEqual(['a', 'b']);
    expect(months[1].items.map((item) => item.id)).toEqual(['c']);
  });

  it('keeps the server’s order rather than imposing one', () => {
    const months = groupByMonth([
      uploaded('c', localIso(2026, 6, 30, 8, 0)),
      uploaded('b', localIso(2026, 7, 25, 17, 4)),
      uploaded('a', localIso(2026, 7, 28, 9, 12)),
    ]);

    expect(months.map((month) => month.key)).toEqual(['2026-06', '2026-07']);
    expect(months[1].items.map((item) => item.id)).toEqual(['b', 'a']);
  });

  it('never opens a second heading for a month it already has', () => {
    const months = groupByMonth([
      uploaded('a', localIso(2026, 7, 28, 9, 12)),
      uploaded('c', localIso(2026, 6, 30, 8, 0)),
      uploaded('b', localIso(2026, 7, 2, 11, 30)),
    ]);

    expect(months.map((month) => month.key)).toEqual(['2026-07', '2026-06']);
    expect(months[0].items.map((item) => item.id)).toEqual(['a', 'b']);
  });

  it('reads the instant in the browser’s own zone', () => {
    const justAfterMidnight = localIso(2026, 8, 1, 0, 30);

    expect(groupByMonth([uploaded('a', justAfterMidnight)])[0].key).toBe('2026-08');
  });

  it('has nothing to group when there is nothing', () => {
    expect(groupByMonth([])).toEqual([]);
  });
});
