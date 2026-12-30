import { TestBed } from '@angular/core/testing';
import { LANGUAGE_STORAGE_KEY } from './language';
import { TranslationService } from './translation.service';
import { en, sv } from './translations';

describe('TranslationService', () => {
  beforeEach(() => {
    localStorage.clear();
    document.documentElement.lang = '';
  });

  function create(): TranslationService {
    TestBed.resetTestingModule();

    return TestBed.inject(TranslationService);
  }

  it('starts in Swedish', () => {
    const translation = create();

    expect(translation.language()).toBe('sv');
    expect(translation.t('login.title')).toBe('Logga in');
  });

  it('restores a stored choice', () => {
    localStorage.setItem(LANGUAGE_STORAGE_KEY, 'en');

    expect(create().t('login.title')).toBe('Log in');
  });

  it('ignores a stored value that is not a language', () => {
    localStorage.setItem(LANGUAGE_STORAGE_KEY, 'de');

    expect(create().language()).toBe('sv');
  });

  it('remembers a switch and keeps <html lang> in step', () => {
    const translation = create();

    translation.use('en');

    expect(translation.t('login.title')).toBe('Log in');
    expect(localStorage.getItem(LANGUAGE_STORAGE_KEY)).toBe('en');
    expect(document.documentElement.lang).toBe('en');
  });

  describe('the manifest link', () => {
    let link: HTMLLinkElement;

    beforeEach(() => {
      link = document.createElement('link');
      link.rel = 'manifest';
      document.head.appendChild(link);
    });

    afterEach(() => {
      document.head.removeChild(link);
    });

    it('points at the Swedish manifest on a fresh visit', () => {
      create();

      expect(link.getAttribute('href')).toBe('manifest.sv.webmanifest');
    });

    it('points at the stored language on restore', () => {
      localStorage.setItem(LANGUAGE_STORAGE_KEY, 'en');

      create();

      expect(link.getAttribute('href')).toBe('manifest.en.webmanifest');
    });

    it('follows a switch made after load', () => {
      const translation = create();

      translation.use('en');

      expect(link.getAttribute('href')).toBe('manifest.en.webmanifest');
    });

    it('does nothing if no manifest link is present, rather than throwing', () => {
      document.head.removeChild(link);

      expect(() => create().use('en')).not.toThrow();

      document.head.appendChild(link);
    });
  });

  it('substitutes placeholders', () => {
    const translation = create();

    expect(translation.t('error.rateLimited', { seconds: 60 })).toContain('60');
    expect(translation.t('reset.forAddress', { email: 'a@example.com' })).toBe('För a@example.com');
  });

  it('leaves a placeholder alone when nothing fills it', () => {
    expect(create().t('reset.forAddress', { other: 'x' })).toBe('För {email}');
  });

  describe('the catalogues', () => {
    it('have the same keys and no empty strings', () => {
      expect(Object.keys(en).sort()).toEqual(Object.keys(sv).sort());

      for (const [key, text] of Object.entries(sv)) {
        expect(text.length, `sv ${key}`).toBeGreaterThan(0);
        expect(en[key as keyof typeof en].length, `en ${key}`).toBeGreaterThan(0);
      }
    });

    it('use the same placeholders in both languages', () => {
      const placeholders = (text: string): string[] =>
        [...text.matchAll(/\{(\w+)\}/g)].map((match) => match[1]).sort();

      for (const [key, text] of Object.entries(sv)) {
        expect(placeholders(en[key as keyof typeof en]), key).toEqual(placeholders(text));
      }
    });
  });
});
