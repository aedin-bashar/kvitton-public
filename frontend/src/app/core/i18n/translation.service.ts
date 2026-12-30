import { DOCUMENT } from '@angular/common';
import { inject, Injectable, signal } from '@angular/core';
import { DEFAULT_LANGUAGE, isLanguage, Language, LANGUAGE_STORAGE_KEY } from './language';
import { catalogue, TranslationKey } from './translations';

export type TranslationParams = Readonly<Record<string, string | number>>;

@Injectable({ providedIn: 'root' })
export class TranslationService {
  private readonly document = inject(DOCUMENT);

  private readonly current = signal<Language>(DEFAULT_LANGUAGE);

  readonly language = this.current.asReadonly();

  constructor() {
    this.apply(readStoredLanguage());
  }

  readonly t = (key: TranslationKey, params?: TranslationParams): string => {
    const text = catalogue(this.current())[key];

    if (params === undefined) {
      return text;
    }

    return text.replaceAll(/\{(\w+)\}/g, (placeholder, name: string) =>
      Object.hasOwn(params, name) ? String(params[name]) : placeholder,
    );
  };

  use(language: Language): void {
    this.apply(language);

    try {
      globalThis.localStorage?.setItem(LANGUAGE_STORAGE_KEY, language);
    } catch {}
  }

  private apply(language: Language): void {
    this.current.set(language);
    this.document.documentElement.lang = language;

    this.document
      .querySelector('link[rel="manifest"]')
      ?.setAttribute('href', `manifest.${language}.webmanifest`);
  }
}

function readStoredLanguage(): Language {
  let stored: string | null = null;

  try {
    stored = globalThis.localStorage?.getItem(LANGUAGE_STORAGE_KEY) ?? null;
  } catch {
    stored = null;
  }

  return isLanguage(stored) ? stored : DEFAULT_LANGUAGE;
}
