import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  Validators,
} from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../../core/auth/auth.service';
import { LanguageSwitcher } from '../../../../core/i18n/language-switcher';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { AuthFailure, authFailure } from '../../auth-errors';
import { passwordPolicyValidator, passwordRules, passwordStrength } from '../../password-policy';
import { rememberPendingEmail } from '../../pending-email';
import { LegalLinks } from '../../../legal/legal-links';

const STRENGTH_BARS = [1, 2, 3, 4] as const;

@Component({
  selector: 'app-register',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, LanguageSwitcher, LegalLinks],
  templateUrl: './register.html',
})
export class Register {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly t = inject(TranslationService).t;

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, passwordPolicyValidator]],
  });

  private readonly password = toSignal(this.form.controls.password.valueChanges, {
    initialValue: '',
  });

  protected readonly bars = STRENGTH_BARS;
  protected readonly rules = computed(() => passwordRules(this.password()));
  protected readonly strength = computed(() => passwordStrength(this.password()));

  protected readonly consented = signal(false);
  protected readonly showPassword = signal(false);
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly failure = signal<AuthFailure | null>(null);

  protected submit(): void {
    this.submitted.set(true);
    this.failure.set(null);

    if (this.form.invalid || !this.consented() || this.busy()) {
      return;
    }

    const { email, password } = this.form.getRawValue();
    const address = email.trim();

    this.busy.set(true);

    this.auth.register({ email: address, password }).subscribe({
      next: () => {
        rememberPendingEmail(address);

        this.router.navigate(['/verify-email']).then(
          () => this.busy.set(false),
          () => this.busy.set(false),
        );
      },
      error: (error: unknown) => {
        this.busy.set(false);

        this.failure.set(authFailure(error, 'form.password.policy'));
      },
    });
  }

  protected showError(control: AbstractControl): boolean {
    return this.submitted() && control.invalid;
  }

  protected toggleVisibility(): void {
    this.showPassword.update((shown) => !shown);
  }

  protected toggleConsent(): void {
    this.consented.update((consented) => !consented);
  }
}
