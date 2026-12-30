import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslationService } from '../i18n/translation.service';
import { PwaInstall } from './pwa-install';

@Component({
  selector: 'app-pwa-install-banner',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './pwa-install-banner.html',
})
export class PwaInstallBanner {
  protected readonly t = inject(TranslationService).t;
  protected readonly pwa = inject(PwaInstall);
}
