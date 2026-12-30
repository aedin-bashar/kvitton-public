export function formatMoney(
  value: number | null | undefined,
  currency: string | null | undefined,
  language: string,
  whole = false,
): string {
  if (value === null || value === undefined || !Number.isFinite(value)) {
    return '—';
  }

  const digits = whole || Number.isInteger(value) ? 0 : 2;

  try {
    return new Intl.NumberFormat(language, {
      style: 'currency',
      currency: currency ?? 'SEK',
      minimumFractionDigits: digits,
      maximumFractionDigits: digits,
    }).format(value);
  } catch {
    return new Intl.NumberFormat(language, { maximumFractionDigits: digits }).format(value);
  }
}

export function amountFormatter(language: string): (value: unknown) => string {
  const format = new Intl.NumberFormat(language, { maximumFractionDigits: 2 });

  return (value) => (typeof value === 'number' ? format.format(value) : '—');
}

export function formatShortDate(value: string | null | undefined, language: string): string {
  if (!value) {
    return '—';
  }

  const parsed = new Date(value.length === 10 ? `${value}T12:00:00Z` : value);

  return Number.isNaN(parsed.getTime())
    ? '—'
    : new Intl.DateTimeFormat(language, { day: 'numeric', month: 'short' }).format(parsed);
}
