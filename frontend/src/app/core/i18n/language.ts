export const LANGUAGES = ['sv', 'en'] as const;

export type Language = (typeof LANGUAGES)[number];

export const DEFAULT_LANGUAGE: Language = 'sv';

export const LANGUAGE_LABELS: Readonly<Record<Language, string>> = {
  sv: 'Svenska',
  en: 'English',
};

export const LANGUAGE_STORAGE_KEY = 'kvitton.language';

export function isLanguage(value: unknown): value is Language {
  return typeof value === 'string' && (LANGUAGES as readonly string[]).includes(value);
}
