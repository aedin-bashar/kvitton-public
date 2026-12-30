export function itemName(name: string): string {
  if (name !== name.toUpperCase()) return name;
  return (name.slice(0, 1) + name.slice(1).toLowerCase())
    .replace(/\besl\b/g, 'ESL')
    .replace(/(\d)(st|kg|ml|l|g)\b/g, '$1 $2');
}

export function itemAmount(price: number | null, code: string | null, language: string): string {
  if (price === null) return '—';
  const currency = code?.trim().toUpperCase() ?? '';
  return price.toLocaleString(language === 'sv' ? 'sv-SE' : 'en-GB', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
    ...(/^[A-Z]{3}$/.test(currency) ? ({ style: 'currency', currency } as const) : {}),
  });
}
