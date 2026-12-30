import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router, RouterLink, RouterOutlet } from '@angular/router';
import { TranslationService } from '../i18n/translation.service';
import { OfflineUploadSync } from '../offline/offline-upload-sync';
import { PwaInstallBanner } from '../pwa/pwa-install-banner';
import { UploadOverlay } from '../../features/capture/upload-overlay';
import { BottomNav } from './bottom-nav';
import { LogoutButton } from './logout-button';
import { SideNav } from './side-nav';

@Component({
  selector: 'app-shell',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(window:keydown.control.k)': 'search($event)',
    '(window:keydown.meta.k)': 'search($event)',
  },
  imports: [
    RouterLink,
    RouterOutlet,
    BottomNav,
    SideNav,
    LogoutButton,
    PwaInstallBanner,
    UploadOverlay,
  ],
  template: `
    <a class="skip-link" href="#main-content">{{ t('a11y.skipToContent') }}</a>

    <div class="md:flex">
      <app-side-nav class="hidden md:block" />

      <main
        id="main-content"
        tabindex="-1"
        class="min-w-0 flex-1 pb-[calc(76px+env(safe-area-inset-bottom))] md:pb-0"
      >
        <header class="bg-surface border-b">
          <div class="mx-auto flex min-h-16 max-w-6xl items-center justify-end gap-3 px-4 md:px-8">
            <a class="wordmark mr-auto min-h-11 md:hidden" routerLink="/home"
              ><img src="favicon.svg" width="28" height="30" alt="" />{{ t('common.appName') }}</a
            >
            <button
              type="button"
              class="flex min-h-11 min-w-11 cursor-pointer items-center justify-center gap-2 text-sm font-semibold uppercase"
              [attr.aria-label]="t('a11y.language') + ' · Svenska / English'"
              (click)="translations.use(translations.language() === 'sv' ? 'en' : 'sv')"
            >
              <svg
                width="19"
                height="19"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                stroke-width="1.7"
                aria-hidden="true"
              >
                <circle cx="12" cy="12" r="10" />
                <ellipse cx="12" cy="12" rx="4" ry="10" />
                <path d="M2 12h20" />
              </svg>
              {{ translations.language() }}
            </button>
            <a
              routerLink="/warranties"
              class="flex size-11 items-center justify-center rounded-full border"
              [attr.aria-label]="t('more.warranties')"
            >
              <svg
                width="20"
                height="20"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                stroke-linejoin="round"
                stroke-width="1.8"
                aria-hidden="true"
              >
                <path d="M5 10a7 7 0 0 1 14 0q0 5 2 7H3q2-2 2-7M10 20q2 3 4 0" />
              </svg>
            </a>
            <span class="hidden h-6 border-l md:block" aria-hidden="true"></span>
            <button
              appLogout
              type="button"
              class="text-danger hidden min-h-11 cursor-pointer items-center gap-2 rounded-xl px-3 text-sm font-semibold hover:bg-red-50 focus-visible:bg-red-50 disabled:opacity-60 md:flex"
            >
              <svg
                width="20"
                height="20"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                stroke-width="1.8"
                stroke-linecap="round"
                stroke-linejoin="round"
                aria-hidden="true"
              >
                <path d="M10 4H5a2 2 0 0 0-2 2v12a2 2 0 0 0 2 2h5M9 12h12m-5-5 5 5-5 5" />
              </svg>
            </button>
          </div>
        </header>
        <div class="mx-auto w-full max-w-6xl md:px-4 md:py-4">
          <app-pwa-install-banner />
          <router-outlet />
        </div>
      </main>
    </div>

    <app-bottom-nav class="md:hidden" />
    <app-upload-overlay />
  `,
})
export class AppShell {
  protected readonly translations = inject(TranslationService);
  protected readonly t = this.translations.t;
  private readonly router = inject(Router);
  protected search(event: Event): void {
    event.preventDefault();
    void this.router.navigateByUrl('/search');
  }

  constructor() {
    inject(OfflineUploadSync);
  }
}
