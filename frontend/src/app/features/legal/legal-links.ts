import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslationService } from '../../core/i18n/translation.service';

@Component({
  selector: 'app-legal-links',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <nav
      class="text-2xs text-faint flex items-center justify-center"
      [attr.aria-label]="t('legal.linksLabel')"
    >
      <a class="text-brand-dark inline-flex min-h-11 items-center px-2" routerLink="/legal/privacy">
        {{ t('legal.privacyLink') }}
      </a>
      <span aria-hidden="true">·</span>
      <a class="text-brand-dark inline-flex min-h-11 items-center px-2" routerLink="/legal/terms">
        {{ t('legal.termsLink') }}
      </a>
    </nav>
  `,
})
export class LegalLinks {
  protected readonly t = inject(TranslationService).t;
}
