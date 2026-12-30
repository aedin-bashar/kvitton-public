import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LanguageSwitcher } from '../../../../core/i18n/language-switcher';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { LegalLinks } from '../../../legal/legal-links';

@Component({
  selector: 'app-landing',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, LanguageSwitcher, LegalLinks],
  templateUrl: './landing.html',
})
export class Landing {
  protected readonly t = inject(TranslationService).t;
}
