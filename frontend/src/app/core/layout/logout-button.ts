import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { LOGIN_ROUTE } from '../auth/auth.paths';
import { AuthService } from '../auth/auth.service';
import { TranslationService } from '../i18n/translation.service';

@Component({
  selector: 'button[appLogout]',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[disabled]': 'loggingOut()',
    '(click)': 'logout()',
  },
  template: `
    <ng-content />
    {{ loggingOut() ? t('more.loggingOut') : t('more.logout') }}
  `,
})
export class LogoutButton {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = inject(TranslationService).t;
  protected readonly loggingOut = signal(false);

  protected logout(): void {
    if (this.loggingOut()) {
      return;
    }

    this.loggingOut.set(true);
    this.auth
      .logout()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        void this.router.navigateByUrl(LOGIN_ROUTE);
      });
  }
}
