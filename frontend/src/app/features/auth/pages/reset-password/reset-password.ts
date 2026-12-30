import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  OnInit,
  signal,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ErrorCode, errorCodeOf } from '../../../../core/api/problem-details';
import { AuthService } from '../../../../core/auth/auth.service';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { AuthFailure, authFailure } from '../../auth-errors';
import { passwordPolicyValidator, passwordRules, passwordStrength } from '../../password-policy';
import { forgetPendingEmail, recallPendingEmail } from '../../pending-email';

const STRENGTH_BARS = [1, 2, 3, 4] as const;

function passwordsMatch(group: AbstractControl): ValidationErrors | null {
  const password = group.get('password')?.value as string;
  const repeat = group.get('repeat')?.value as string;

  return repeat.length === 0 || password === repeat ? null : { mismatch: true };
}

@Component({
  selector: 'app-reset-password',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './reset-password.html',
})
export class ResetPassword implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly route = inject(ActivatedRoute);

  protected readonly t = inject(TranslationService).t;

  protected readonly form = inject(NonNullableFormBuilder).group(
    {
      password: ['', [Validators.required, passwordPolicyValidator]],
      repeat: ['', [Validators.required]],
    },
    { validators: passwordsMatch },
  );

  private readonly password = toSignal(this.form.controls.password.valueChanges, {
    initialValue: '',
  });

  protected readonly bars = STRENGTH_BARS;
  protected readonly rules = computed(() => passwordRules(this.password()));
  protected readonly strength = computed(() => passwordStrength(this.password()));

  protected readonly address = signal(recallPendingEmail());

  protected readonly state = signal<'form' | 'invalid' | 'done'>('form');
  protected readonly showPassword = signal(false);
  protected readonly submitted = signal(false);
  protected readonly busy = signal(false);
  protected readonly failure = signal<AuthFailure | null>(null);

  private userId = '';
  private token = '';

  ngOnInit(): void {
    this.userId = this.route.snapshot.queryParamMap.get('userId')?.trim() ?? '';
    this.token = this.route.snapshot.queryParamMap.get('token')?.trim() ?? '';

    if (this.userId === '' || this.token === '') {
      this.state.set('invalid');
    }
  }

  protected submit(): void {
    this.submitted.set(true);
    this.failure.set(null);

    if (this.form.invalid || this.busy()) {
      return;
    }

    this.busy.set(true);

    this.auth
      .resetPassword({
        userId: this.userId,
        token: this.token,
        newPassword: this.form.getRawValue().password,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.state.set('done');
          forgetPendingEmail();
        },
        error: (error: unknown) => {
          this.busy.set(false);

          if (errorCodeOf(error) === ErrorCode.TokenExpired) {
            this.state.set('invalid');

            return;
          }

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
}
