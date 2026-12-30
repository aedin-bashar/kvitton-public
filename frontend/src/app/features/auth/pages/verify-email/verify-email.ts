import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { ErrorCode, errorCodeOf } from '../../../../core/api/problem-details';
import { LOGIN_ROUTE, HOME_ROUTE } from '../../../../core/auth/auth.paths';
import { AuthService } from '../../../../core/auth/auth.service';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { AuthFailure, authFailure } from '../../auth-errors';
import { forgetPendingEmail, recallPendingEmail } from '../../pending-email';

type VerifyState = 'checking' | 'sent' | 'done' | 'invalid';

@Component({
  selector: 'app-verify-email',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './verify-email.html',
})
export class VerifyEmail implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly t = inject(TranslationService).t;

  protected readonly state = signal<VerifyState>('checking');

  protected readonly alreadyVerified = signal(false);

  protected readonly expired = signal(false);

  protected readonly busy = signal(false);
  protected readonly resent = signal(false);
  protected readonly failure = signal<AuthFailure | null>(null);

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: [recallPendingEmail() ?? '', [Validators.required, Validators.email]],
  });

  protected readonly knownAddress = signal(recallPendingEmail());

  protected readonly submitted = signal(false);

  ngOnInit(): void {
    const userId = this.route.snapshot.queryParamMap.get('userId')?.trim() ?? '';
    const token = this.route.snapshot.queryParamMap.get('token')?.trim() ?? '';

    if (userId === '' || token === '') {
      this.state.set('sent');

      return;
    }

    this.auth.verifyEmail({ userId, token }).subscribe({
      next: (result) => {
        this.alreadyVerified.set(result.alreadyVerified);
        this.state.set('done');
        forgetPendingEmail();
        this.continue();
      },
      error: (error: unknown) => {
        this.expired.set(errorCodeOf(error) === ErrorCode.TokenExpired);
        this.failure.set(authFailure(error));
        this.state.set('invalid');
      },
    });
  }

  protected showError(): boolean {
    return this.submitted() && this.form.controls.email.invalid;
  }

  protected resend(): void {
    this.submitted.set(true);
    this.failure.set(null);
    this.resent.set(false);

    if (this.form.invalid || this.busy()) {
      return;
    }

    this.busy.set(true);

    this.auth.resendVerification({ email: this.form.getRawValue().email.trim() }).subscribe({
      next: () => {
        this.busy.set(false);
        this.resent.set(true);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.failure.set(authFailure(error));
      },
    });
  }

  private continue(): void {
    if (!this.auth.isAuthenticated()) {
      return;
    }

    this.auth.refresh().subscribe({
      next: () => this.goTo(HOME_ROUTE),
      error: () => this.goTo(LOGIN_ROUTE),
    });
  }

  private goTo(path: string): void {
    this.router.navigate([path]).catch(() => {});
  }
}
