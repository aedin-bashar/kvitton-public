import { HttpErrorResponse } from '@angular/common/http';
import { Location } from '@angular/common';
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
import { Router, RouterLink } from '@angular/router';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { AuthService } from '../../../../core/auth/auth.service';
import { LOGIN_ROUTE } from '../../../../core/auth/auth.paths';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { FileSaver } from '../../../export/data-access/file-saver';
import { Account } from '../../data-access/account';

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

@Component({
  selector: 'app-data-settings',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink],
  templateUrl: './data-settings.html',
})
export class DataSettings {
  private readonly account = inject(Account);
  private readonly saver = inject(FileSaver);
  private readonly auth = inject(AuthService);
  private readonly location = inject(Location);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;

  protected readonly exporting = signal(false);
  protected readonly exported = signal(false);
  protected readonly exportFailure = signal<Failure | null>(null);

  protected readonly confirmingDelete = signal(false);
  protected readonly confirmText = signal('');
  protected readonly deleting = signal(false);
  protected readonly deleteFailure = signal<Failure | null>(null);

  protected readonly email = computed(() => this.auth.user()?.email ?? '');

  protected readonly canConfirmDelete = computed(() => {
    const target = this.email().trim().toLowerCase();
    return (
      !this.deleting() && target.length > 0 && this.confirmText().trim().toLowerCase() === target
    );
  });

  protected back(): void {
    this.location.back();
  }

  protected downloadMyData(): void {
    if (this.exporting()) {
      return;
    }

    this.exporting.set(true);
    this.exported.set(false);
    this.exportFailure.set(null);

    this.account
      .exportMyData()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (file) => {
          this.saver.save(file);
          this.exporting.set(false);
          this.exported.set(true);
        },
        error: (error: unknown) => {
          this.exporting.set(false);
          this.exportFailure.set(failureOf(error));
        },
      });
  }

  protected askDelete(): void {
    this.confirmingDelete.set(true);
    this.deleteFailure.set(null);
  }

  protected cancelDelete(): void {
    this.confirmingDelete.set(false);
    this.confirmText.set('');
    this.deleteFailure.set(null);
  }

  protected onConfirmTextInput(value: string): void {
    this.confirmText.set(value);
    this.deleteFailure.set(null);
  }

  protected confirmDelete(): void {
    if (!this.canConfirmDelete()) {
      return;
    }

    this.deleting.set(true);
    this.deleteFailure.set(null);

    this.account
      .deleteMyAccount()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.auth.forget();
          void this.router.navigateByUrl(LOGIN_ROUTE);
        },
        error: (error: unknown) => {
          this.deleting.set(false);
          this.deleteFailure.set(failureOf(error));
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
