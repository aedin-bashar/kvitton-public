import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { TranslationService } from '../i18n/translation.service';
import { AutoUpload } from '../../features/capture/auto-upload';
import { NAV_SECTIONS } from './nav-sections';

@Component({
  selector: 'app-side-nav',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, RouterLinkActive],
  template: `
    <div
      class="border-line bg-surface sticky top-0 flex h-dvh w-56 flex-col overflow-y-auto lg:w-60 border-r px-3 py-4"
    >
      <div class="wordmark mb-8 px-3 pt-1">
        <img src="favicon.svg" width="34" height="36" alt="" />{{ t('common.appName') }}
      </div>

      <nav class="flex flex-1 flex-col gap-1.5" [attr.aria-label]="t('a11y.mainNav')">
        <label
          class="bg-brand hover:bg-brand-dark order-last mt-auto flex min-h-11 cursor-pointer items-center justify-center gap-2 rounded-xl text-sm font-semibold text-white focus-within:outline-2 focus-within:outline-offset-2"
        >
          <svg
            width="18"
            height="18"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            stroke-width="2.2"
            stroke-linecap="round"
            aria-hidden="true"
          >
            <path d="M12 5v14M5 12h14" />
          </svg>
          {{ t('upload.button') }}
          <input
            class="sr-only"
            type="file"
            accept="image/*"
            multiple
            (change)="uploads.pick($event)"
          />
        </label>
        <p class="text-xs text-muted order-last mt-1 px-1 text-center">{{ t('upload.hint') }}</p>

        @for (section of sections; track section.route) {
          <a
            class="side-nav-item"
            [routerLink]="section.route"
            routerLinkActive="active"
            ariaCurrentWhenActive="page"
          >
            <svg
              class="shrink-0"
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
              <path [attr.d]="section.icon" />
            </svg>
            {{ t(section.labelKey) }}
          </a>
        }
      </nav>
    </div>
  `,
})
export class SideNav {
  protected readonly t = inject(TranslationService).t;

  protected readonly uploads = inject(AutoUpload);

  protected readonly sections = [
    ...NAV_SECTIONS.filter((section) => section.kind === 'section' && section.route !== '/more'),
    {
      route: '/warranties',
      labelKey: 'more.warranties',
      icon: 'M12 2 4 5v6q0 7 8 11 8-4 8-11V5z M8 12l3 3 5-6',
    },
    ...NAV_SECTIONS.filter((section) => section.route === '/more'),
  ] as const;
}
