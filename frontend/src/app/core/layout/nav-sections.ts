import { TranslationKey } from '../i18n/translations';
import { HOME_ROUTE } from '../auth/auth.paths';

export interface NavSection {
  readonly route: string;
  readonly labelKey: TranslationKey;
  readonly icon?: string;
  readonly kind: 'section' | 'capture';
}

export const NAV_SECTIONS: readonly NavSection[] = [
  {
    route: HOME_ROUTE,
    labelKey: 'nav.home',
    icon: 'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
    kind: 'section',
  },
  {
    route: '/receipts',
    labelKey: 'nav.receipts',
    icon: 'M5 21V3l3 2 4-2 4 2 3-2v18l-3-2-4 2-4-2z M9 9h6M9 13h5',
    kind: 'section',
  },
  { route: '/capture', labelKey: 'nav.capture', kind: 'capture' },
  {
    route: '/insights',
    labelKey: 'nav.insights',
    icon: 'M4 20v-7m5 7V8m5 12V4m5 16V10',
    kind: 'section',
  },
  {
    route: '/map',
    labelKey: 'insightsMap.title',
    icon: 'M3 5l6-2 6 2 6-2v16l-6 2-6-2-6 2zM9 3v16m6-14v16',
    kind: 'section',
  },
  { route: '/more', labelKey: 'nav.more', icon: 'M3 6h18M3 12h18M3 18h18', kind: 'section' },
];
