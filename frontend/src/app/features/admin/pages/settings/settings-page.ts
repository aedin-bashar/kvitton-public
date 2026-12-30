import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { forkJoin } from 'rxjs';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { AdminQuotaApi } from '../../data-access/admin-quota';
import { AdminSettings, AdminSettingsApi } from '../../data-access/admin-settings';

type Slot<T> = T | 'error' | null;

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

@Component({
  selector: 'app-settings-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './settings-page.html',
})
export class SettingsPage {
  private readonly api = inject(AdminSettingsApi);
  private readonly quotaApi = inject(AdminQuotaApi);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  private readonly loaded = signal<Slot<AdminSettings>>(null);
  protected readonly failed = signal<Failure | null>(null);
  protected readonly loading = () => this.loaded() === null;

  protected readonly globalLimit = signal<number | null>(null);

  protected readonly signupOpen = signal(true);
  protected readonly defaultUserMonthlyPages = signal(25);
  protected readonly maintenanceBannerText = signal('');

  protected readonly saving = signal(false);
  protected readonly saved = signal(false);
  protected readonly saveFailed = signal(false);

  protected readonly sendingTest = signal(false);
  protected readonly testResult = signal<{ sent: boolean } | null>(null);

  constructor() {
    this.load();
  }

  protected toggleSignupOpen(): void {
    this.signupOpen.set(!this.signupOpen());
  }

  protected setDefaultUserMonthlyPages(value: string): void {
    const parsed = Number(value);

    if (Number.isFinite(parsed) && parsed >= 1) {
      this.defaultUserMonthlyPages.set(Math.floor(parsed));
    }
  }

  protected setBannerText(value: string): void {
    this.maintenanceBannerText.set(value);
  }

  protected reload(): void {
    this.load();
  }

  protected save(): void {
    this.saving.set(true);
    this.saved.set(false);
    this.saveFailed.set(false);

    this.api
      .update({
        signupOpen: this.signupOpen(),
        defaultUserMonthlyPages: this.defaultUserMonthlyPages(),
        maintenanceBannerText: this.maintenanceBannerText(),
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.saved.set(true);
        },
        error: () => {
          this.saving.set(false);
          this.saveFailed.set(true);
        },
      });
  }

  protected sendTestEmail(): void {
    this.sendingTest.set(true);
    this.testResult.set(null);

    this.api
      .sendTestEmail()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (outcome) => {
          this.sendingTest.set(false);
          this.testResult.set({ sent: outcome.sent });
        },
        error: () => {
          this.sendingTest.set(false);
          this.testResult.set({ sent: false });
        },
      });
  }

  private load(): void {
    this.failed.set(null);

    forkJoin({ settings: this.api.get(), quota: this.quotaApi.get() })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ settings, quota }) => {
          this.loaded.set(settings);
          this.signupOpen.set(settings.signupOpen);
          this.defaultUserMonthlyPages.set(settings.defaultUserMonthlyPages);
          this.maintenanceBannerText.set(settings.maintenanceBannerText);
          this.globalLimit.set(quota.global.limitPages);
        },
        error: (error: unknown) => {
          this.loaded.set('error');
          this.failed.set(failureOf(error));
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
