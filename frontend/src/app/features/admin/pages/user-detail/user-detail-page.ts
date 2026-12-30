import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  effect,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { AdminUserDetail, AdminUsersApi } from '../../data-access/admin-users';

type Slot<T> = T | 'error' | null;

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

@Component({
  selector: 'app-user-detail-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  templateUrl: './user-detail-page.html',
})
export class UserDetailPage {
  private readonly api = inject(AdminUsersApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  private readonly userId = toSignal(
    this.route.paramMap.pipe(map((parameters) => parameters.get('id') ?? '')),
    { initialValue: '' },
  );

  private readonly data = signal<Slot<AdminUserDetail>>(null);
  protected readonly failed = signal<Failure | null>(null);
  protected readonly loading = () => this.data() === null;

  protected readonly user = () => {
    const value = this.data();

    return value === null || value === 'error' ? null : value;
  };

  protected readonly memberSince = () => {
    const profile = this.user()?.profile;

    return profile === null || profile === undefined ? null : this.date(profile.createdAtUtc);
  };

  protected readonly receiptCountFor = (status: string): number =>
    this.user()?.receipts.byStatus.find((tally) => tally.status === status)?.count ?? 0;

  protected readonly quotaUsedPercent = () => {
    const quota = this.user()?.quota;

    return quota === undefined || quota.effectiveCap === 0
      ? 0
      : Math.round((quota.pagesUsed / quota.effectiveCap) * 100);
  };

  protected readonly showCapForm = signal(false);
  protected readonly capInput = signal(0);
  protected readonly capSaving = signal(false);

  protected readonly showBonusForm = signal(false);
  protected readonly bonusInput = signal(5);
  protected readonly bonusSaving = signal(false);

  protected readonly lockSaving = signal(false);
  protected readonly roleSaving = signal(false);

  protected readonly deleteConfirming = signal(false);
  protected readonly deleteConfirmEmail = signal('');
  protected readonly deleteSaving = signal(false);

  protected readonly actionError = signal<string | null>(null);

  constructor() {
    effect(() => this.load(this.userId()));
  }

  protected reload(): void {
    this.load(this.userId());
  }

  protected openCapForm(): void {
    this.showBonusForm.set(false);
    this.capInput.set(this.user()?.quota.capOverride ?? this.user()?.quota.effectiveCap ?? 25);
    this.showCapForm.set(true);
  }

  protected cancelCapForm(): void {
    this.showCapForm.set(false);
  }

  protected setCapInput(value: string): void {
    const parsed = Number(value);

    if (Number.isFinite(parsed) && parsed >= 0) {
      this.capInput.set(Math.floor(parsed));
    }
  }

  protected saveCap(): void {
    this.capSaving.set(true);
    this.actionError.set(null);

    this.api
      .setQuotaCap(this.userId(), this.capInput())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.capSaving.set(false);
          this.showCapForm.set(false);
          this.load(this.userId());
        },
        error: (error: unknown) => {
          this.capSaving.set(false);
          this.actionError.set(this.t(failureOf(error).key));
        },
      });
  }

  protected openBonusForm(): void {
    this.showCapForm.set(false);
    this.bonusInput.set(5);
    this.showBonusForm.set(true);
  }

  protected cancelBonusForm(): void {
    this.showBonusForm.set(false);
  }

  protected setBonusInput(value: string): void {
    const parsed = Number(value);

    if (Number.isFinite(parsed) && parsed >= 1) {
      this.bonusInput.set(Math.floor(parsed));
    }
  }

  protected saveBonus(): void {
    this.bonusSaving.set(true);
    this.actionError.set(null);

    this.api
      .grantBonusPages(this.userId(), this.bonusInput())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.bonusSaving.set(false);
          this.showBonusForm.set(false);
          this.load(this.userId());
        },
        error: (error: unknown) => {
          this.bonusSaving.set(false);
          this.actionError.set(this.t(failureOf(error).key));
        },
      });
  }

  protected toggleLock(): void {
    const user = this.user();

    if (user === null) {
      return;
    }

    this.lockSaving.set(true);
    this.actionError.set(null);

    const request = user.lockedOut ? this.api.unlock(this.userId()) : this.api.lock(this.userId());

    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.lockSaving.set(false);
        this.load(this.userId());
      },
      error: (error: unknown) => {
        this.lockSaving.set(false);
        this.actionError.set(this.t(failureOf(error).key));
      },
    });
  }

  protected toggleAdminRole(): void {
    const user = this.user();

    if (user === null) {
      return;
    }

    const nextRoles = user.roles.includes('Admin')
      ? user.roles.filter((role) => role !== 'Admin')
      : [...user.roles, 'Admin'];

    this.roleSaving.set(true);
    this.actionError.set(null);

    this.api
      .setRoles(this.userId(), nextRoles)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.roleSaving.set(false);
          this.load(this.userId());
        },
        error: (error: unknown) => {
          this.roleSaving.set(false);
          this.actionError.set(this.t(failureOf(error).key));
        },
      });
  }

  protected askDelete(): void {
    this.deleteConfirming.set(true);
    this.deleteConfirmEmail.set('');
  }

  protected cancelDelete(): void {
    this.deleteConfirming.set(false);
  }

  protected setDeleteConfirmEmail(value: string): void {
    this.deleteConfirmEmail.set(value);
  }

  protected canConfirmDelete(): boolean {
    return (
      this.deleteConfirmEmail().trim().toLowerCase() === (this.user()?.email.toLowerCase() ?? '')
    );
  }

  protected confirmDelete(): void {
    if (!this.canConfirmDelete()) {
      return;
    }

    this.deleteSaving.set(true);
    this.actionError.set(null);

    this.api
      .delete(this.userId())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => this.router.navigateByUrl('/admin/users'),
        error: (error: unknown) => {
          this.deleteSaving.set(false);
          this.actionError.set(this.t(failureOf(error).key));
        },
      });
  }

  private load(userId: string): void {
    this.failed.set(null);

    this.api
      .get(userId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (user) => this.data.set(user),
        error: (error: unknown) => {
          this.data.set('error');
          this.failed.set(failureOf(error));
        },
      });
  }

  private date(value: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
      year: 'numeric',
    }).format(new Date(value));
  }
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
