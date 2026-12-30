import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { TranslationService } from '../i18n/translation.service';
import { NAV_SECTIONS } from './nav-sections';

@Component({
  selector: 'app-bottom-nav',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, RouterLinkActive],
  template: `
    <nav class="bottom-nav" [attr.aria-label]="t('a11y.mainNav')">
      @for (section of sections; track section.route) {
        <a
          class="nav-item"
          [routerLink]="section.route"
          routerLinkActive="active"
          ariaCurrentWhenActive="page"
          [attr.aria-label]="section.kind === 'capture' ? t(section.labelKey) : null"
        >
          @if (section.kind === 'capture') {
            <span class="nav-fab" aria-hidden="true">
              <svg
                width="26"
                height="26"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                stroke-width="2.2"
                stroke-linecap="round"
              >
                <path d="M12 5v14M5 12h14" />
              </svg>
            </span>
          } @else {
            <svg
              class="nav-icon shrink-0"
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
          }
        </a>
      }
    </nav>
  `,
})
export class BottomNav {
  protected readonly t = inject(TranslationService).t;
  protected readonly sections = NAV_SECTIONS;
}
