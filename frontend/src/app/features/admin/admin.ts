import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { TranslationService } from '../../core/i18n/translation.service';
import { TranslationKey } from '../../core/i18n/translations';

interface AdminNavItem {
  readonly route: string;
  readonly labelKey: TranslationKey;
  readonly icon: string;
}

const ADMIN_NAV: readonly AdminNavItem[] = [
  { route: '/admin', labelKey: 'admin.nav.overview', icon: '▦' },
  { route: '/admin/quota', labelKey: 'admin.nav.quota', icon: '⏳' },
  { route: '/admin/users', labelKey: 'admin.nav.users', icon: '👥' },
  { route: '/admin/receipts', labelKey: 'admin.nav.receipts', icon: '🧾' },
  { route: '/admin/processing', labelKey: 'admin.nav.processing', icon: '⚙' },
  { route: '/admin/merchants', labelKey: 'admin.nav.merchants', icon: '🏪' },
  { route: '/admin/rules', labelKey: 'admin.nav.rules', icon: '🏷' },
  { route: '/admin/health', labelKey: 'admin.nav.health', icon: '💚' },
  { route: '/admin/audit', labelKey: 'admin.nav.audit', icon: '📜' },
  { route: '/admin/settings', labelKey: 'admin.nav.settings', icon: '⚙' },
];

@Component({
  selector: 'app-admin',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  template: `
    <a class="skip-link" href="#admin-content">{{ t('a11y.skipToContent') }}</a>

    <div class="flex min-h-dvh">
      <div class="bg-ink flex w-56 flex-shrink-0 flex-col px-3 py-4">
        <div class="flex items-center gap-2 px-2 pb-5">
          <div
            class="bg-brand flex h-8 w-8 items-center justify-center rounded-lg text-sm font-bold text-white"
            aria-hidden="true"
          >
            K
          </div>
          <div>
            <div class="text-sm font-bold text-white">{{ t('common.appName') }}</div>
            <div class="text-2xs text-muted">{{ t('admin.brandSubtitle') }}</div>
          </div>
        </div>

        <nav class="flex flex-col gap-1" [attr.aria-label]="t('a11y.adminNav')">
          @for (item of nav; track item.route) {
            <a
              class="admin-nav"
              [routerLink]="item.route"
              routerLinkActive="active"
              [routerLinkActiveOptions]="{ exact: item.route === '/admin' }"
              ariaCurrentWhenActive="page"
            >
              <span aria-hidden="true">{{ item.icon }}</span>
              {{ t(item.labelKey) }}
            </a>
          }
        </nav>
      </div>

      <main id="admin-content" tabindex="-1" class="min-w-0 flex-1 overflow-y-auto p-6">
        <router-outlet />
      </main>
    </div>
  `,
})
export class Admin {
  protected readonly t = inject(TranslationService).t;
  protected readonly nav = ADMIN_NAV;
}
