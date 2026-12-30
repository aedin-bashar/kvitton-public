import { Location } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { describeDevice } from './device-label';
import { meetsPolicy, passwordRules } from '../../../auth/password-policy';
import { AuthSession, SecurityOverview } from '../../../../core/auth/auth.models';
import { AuthService } from '../../../../core/auth/auth.service';
import { LOGIN_ROUTE } from '../../../../core/auth/auth.paths';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

@Component({
  selector: 'app-security-settings',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule],
  templateUrl: './security-settings.html',
})
export class SecuritySettings {
  private readonly auth = inject(AuthService);
  private readonly location = inject(Location);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;

  protected readonly loading = signal(true);
  protected readonly failure = signal<Failure | null>(null);
  protected readonly sessions = signal<readonly AuthSession[]>([]);

  protected readonly security = signal<SecurityOverview | null>(null);
  protected readonly overviewError = signal(false);
  protected readonly revokeError = signal(false);
  protected readonly othersOnly = signal(false);
  protected readonly repeat = signal('');
  protected readonly visible = signal(false);
  protected readonly rules = computed(() => passwordRules(this.newPassword()));
  protected readonly revoking = signal<string | null>(null);

  protected readonly passwordFormOpen = signal(false);
  protected readonly currentPassword = signal('');
  protected readonly newPassword = signal('');
  protected readonly changing = signal(false);
  protected readonly passwordChanged = signal(false);

  protected readonly currentPasswordError = signal<TranslationKey | null>(null);
  protected readonly newPasswordError = signal<TranslationKey | null>(null);
  protected readonly changeFailure = signal<Failure | null>(null);

  protected readonly canSubmitPassword = computed(
    () =>
      !this.changing() &&
      this.currentPassword().trim().length > 0 &&
      meetsPolicy(this.newPassword()) &&
      this.repeat() === this.newPassword(),
  );

  protected readonly confirmingLogoutAll = signal(false);
  protected readonly loggingOutAll = signal(false);

  constructor() {
    this.fetchSessions();
    this.loadOverview();
  }

  protected loadOverview(): void {
    this.overviewError.set(false);
    this.auth
      .security()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (overview) => this.security.set(overview),
        error: () => this.overviewError.set(true),
      });
  }

  protected device(agent: string | null) {
    return describeDevice(agent, this.t('settingsSecurity.unknownDevice'));
  }

  protected back(): void {
    this.location.back();
  }

  protected reload(): void {
    this.fetchSessions();
  }

  protected togglePasswordForm(): void {
    const open = !this.passwordFormOpen();
    this.passwordFormOpen.set(open);

    if (!open) {
      this.resetPasswordForm();
    } else {
      this.passwordChanged.set(false);
    }
  }

  protected onCurrentPasswordInput(value: string): void {
    this.currentPassword.set(value);
    this.currentPasswordError.set(null);
    this.changeFailure.set(null);
  }

  protected onNewPasswordInput(value: string): void {
    this.newPassword.set(value);
    this.newPasswordError.set(null);
    this.changeFailure.set(null);
  }

  protected submitPasswordChange(): void {
    if (!this.canSubmitPassword()) {
      return;
    }

    this.changing.set(true);
    this.currentPasswordError.set(null);
    this.newPasswordError.set(null);
    this.changeFailure.set(null);

    this.auth
      .changePassword({
        currentPassword: this.currentPassword(),
        newPassword: this.newPassword(),
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.changing.set(false);
          this.resetPasswordForm();
          this.passwordFormOpen.set(false);
          this.passwordChanged.set(true);
          this.loadOverview();
          this.fetchSessions();
        },
        error: (error: unknown) => {
          this.changing.set(false);
          this.applyChangeError(error);
        },
      });
  }

  private applyChangeError(error: unknown): void {
    if (error instanceof HttpErrorResponse && error.status === 0) {
      this.changeFailure.set({ key: 'error.offline', traceId: null });
      return;
    }

    const problem = problemDetailsOf(error);
    const fieldErrors = problem?.errors;

    if (problem?.errorCode === 'validation.failed' && fieldErrors) {
      if (fieldErrors['currentPassword']?.length) {
        this.currentPasswordError.set('settingsSecurity.currentPasswordWrong');
      }
      if (fieldErrors['newPassword']?.length) {
        this.newPasswordError.set('settingsSecurity.newPasswordRejected');
      }
      if (this.currentPasswordError() || this.newPasswordError()) {
        return;
      }
    }

    this.changeFailure.set({
      key: 'error.unexpected',
      traceId: problem?.traceId ?? null,
    });
  }

  private resetPasswordForm(): void {
    this.currentPassword.set('');
    this.newPassword.set('');
    this.repeat.set('');
    this.visible.set(false);
    this.currentPasswordError.set(null);
    this.newPasswordError.set(null);
    this.changeFailure.set(null);
  }

  protected revokeSession(session: AuthSession): void {
    if (session.isCurrent || this.revoking() !== null) {
      return;
    }

    this.revokeError.set(false);
    this.revoking.set(session.id);

    this.auth
      .revokeSession(session.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.revoking.set(null);
          this.fetchSessions();
        },
        error: () => {
          this.revoking.set(null);
          this.revokeError.set(true);
        },
      });
  }

  protected formatDate(value: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      year: 'numeric',
      day: 'numeric',
      month: 'long',
      hour: '2-digit',
      minute: '2-digit',
    }).format(new Date(value));
  }

  protected askLogoutAll(others = false): void {
    this.othersOnly.set(others);
    this.revokeError.set(false);
    this.confirmingLogoutAll.set(true);
  }

  protected cancelLogoutAll(): void {
    this.confirmingLogoutAll.set(false);
  }

  protected confirmLogoutAll(): void {
    if (this.loggingOutAll()) {
      return;
    }

    this.loggingOutAll.set(true);

    this.revokeError.set(false);
    const others = this.othersOnly();
    (others ? this.auth.logoutOthers() : this.auth.logoutAll())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.loggingOutAll.set(false);
          this.cancelLogoutAll();
          if (others) this.fetchSessions();
          else void this.router.navigateByUrl(LOGIN_ROUTE);
        },
        error: () => {
          this.loggingOutAll.set(false);
          this.revokeError.set(true);
        },
      });
  }

  private fetchSessions(): void {
    this.loading.set(true);
    this.failure.set(null);

    this.auth
      .listSessions()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (sessions) => {
          this.loading.set(false);
          this.sessions.set(sessions);
        },
        error: (error: unknown) => {
          this.loading.set(false);
          this.failure.set(failureOf(error));
        },
      });
  }
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
