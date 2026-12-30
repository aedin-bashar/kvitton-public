import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../../core/auth/auth.service';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { AuthFailure, authFailure } from '../../auth-errors';
import { rememberPendingEmail } from '../../pending-email';

@Component({
  selector: 'app-forgot-password',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './forgot-password.html',
})
export class ForgotPassword {
  private readonly auth = inject(AuthService);

  protected readonly t = inject(TranslationService).t;

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
  });

  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly failure = signal<AuthFailure | null>(null);

  protected readonly sentTo = signal<string | null>(null);

  protected showError(): boolean {
    return this.submitted() && this.form.controls.email.invalid;
  }

  protected submit(): void {
    this.submitted.set(true);
    this.failure.set(null);

    if (this.form.invalid || this.busy()) {
      return;
    }

    const address = this.form.getRawValue().email.trim();

    this.busy.set(true);

    this.auth.forgotPassword({ email: address }).subscribe({
      next: () => {
        this.busy.set(false);
        this.sentTo.set(address);

        rememberPendingEmail(address);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.failure.set(authFailure(error));
      },
    });
  }
}
