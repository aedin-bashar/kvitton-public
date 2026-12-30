import { errorCodeOf } from '../../../../core/api/problem-details';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import {
  AbstractControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  Validators,
} from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HOME_ROUTE } from '../../../../core/auth/auth.paths';
import { AuthService } from '../../../../core/auth/auth.service';
import { LanguageSwitcher } from '../../../../core/i18n/language-switcher';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { AuthFailure, authFailure } from '../../auth-errors';
import { rememberPendingEmail } from '../../pending-email';
import { LegalLinks } from '../../../legal/legal-links';

@Component({
  selector: 'app-login',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, LanguageSwitcher, LegalLinks],
  templateUrl: './login.html',
})
export class Login {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  protected readonly t = inject(TranslationService).t;

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required]],
    code: [''],
  });

  protected readonly needsCode = signal(false);
  protected readonly rememberMe = signal(true);

  protected readonly showPassword = signal(false);
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly failure = signal<AuthFailure | null>(null);

  protected submit(): void {
    this.submitted.set(true);
    this.failure.set(null);

    if (this.form.invalid || this.busy()) {
      return;
    }

    const { email, password, code } = this.form.getRawValue();

    this.busy.set(true);

    this.auth
      .login({
        email: email.trim(),
        password,
        rememberMe: this.rememberMe(),
        ...(this.needsCode() ? { code: code.trim() } : {}),
      })
      .subscribe({
        next: () => {
          rememberPendingEmail(email.trim());
          this.leave();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          const reason = errorCodeOf(error);
          if (reason === 'auth.second_factor_required') {
            this.needsCode.set(true);
            return;
          }
          if (this.needsCode() && reason === 'auth.invalid_credentials') {
            this.form.controls.code.reset();
            this.failure.set({ key: 'security.invalid', traceId: null });
            return;
          }
          this.failure.set(authFailure(error));
        },
      });
  }

  protected showError(control: AbstractControl): boolean {
    return this.submitted() && control.invalid;
  }

  protected toggleVisibility(): void {
    this.showPassword.update((shown) => !shown);
  }

  protected toggleRememberMe(): void {
    this.rememberMe.update((remember) => !remember);
  }

  private returnUrl(): string {
    const requested = this.route.snapshot.queryParamMap.get('returnUrl');

    if (requested === null || !requested.startsWith('/')) {
      return HOME_ROUTE;
    }

    return requested.startsWith('//') || requested.startsWith('/\\') ? HOME_ROUTE : requested;
  }

  private leave(): void {
    this.router.navigateByUrl(this.returnUrl()).then(
      () => this.busy.set(false),
      () => {
        this.busy.set(false);
        this.failure.set({ key: 'error.unexpected', traceId: null });
      },
    );
  }
}
