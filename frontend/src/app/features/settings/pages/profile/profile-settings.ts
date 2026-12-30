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
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { AuthService } from '../../../../core/auth/auth.service';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { Profile, UserProfile } from '../../data-access/profile';

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

@Component({
  selector: 'app-profile-settings',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule],
  templateUrl: './profile-settings.html',
})
export class ProfileSettings {
  private readonly profile = inject(Profile);
  private readonly auth = inject(AuthService);
  private readonly location = inject(Location);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = inject(TranslationService).t;

  protected readonly loading = signal(true);
  protected readonly failure = signal<Failure | null>(null);

  protected readonly saving = signal(false);
  protected readonly saveFailed = signal(false);
  protected readonly saved = signal(false);

  private readonly loaded = signal<UserProfile | null>(null);

  protected readonly homeCity = signal('');

  protected readonly email = computed(() => this.auth.user()?.email ?? '');

  protected readonly displayName = computed(() => this.loaded()?.displayName ?? null);
  protected readonly emailVerified = computed(() => this.loaded()?.emailVerified ?? false);

  protected readonly avatar = computed(() => {
    const source = (this.displayName()?.trim() || this.email().trim()) ?? '';
    return source.charAt(0).toUpperCase() || '?';
  });

  protected readonly dirty = computed(() => {
    const loaded = this.loaded();
    return loaded !== null && this.homeCity().trim() !== (loaded.homeCity ?? '');
  });

  constructor() {
    this.fetch();
  }

  protected back(): void {
    this.location.back();
  }

  protected reload(): void {
    this.fetch();
  }

  protected onHomeCityInput(value: string): void {
    this.homeCity.set(value);
    this.saved.set(false);
    this.saveFailed.set(false);
  }

  protected save(): void {
    const loaded = this.loaded();

    if (loaded === null || this.saving() || !this.dirty()) {
      return;
    }

    const trimmed = this.homeCity().trim();

    this.saving.set(true);
    this.saveFailed.set(false);
    this.saved.set(false);

    this.profile
      .save({
        displayName: loaded.displayName,
        languageCode: loaded.languageCode,
        currencyCode: loaded.currencyCode,
        homeCity: trimmed === '' ? null : trimmed,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (profile) => {
          this.saving.set(false);
          this.loaded.set(profile);
          this.homeCity.set(profile.homeCity ?? '');
          this.saved.set(true);
        },
        error: () => {
          this.saving.set(false);
          this.saveFailed.set(true);
        },
      });
  }

  private fetch(): void {
    this.loading.set(true);
    this.failure.set(null);

    this.profile
      .get()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (profile) => {
          this.loading.set(false);
          this.loaded.set(profile);
          this.homeCity.set(profile.homeCity ?? '');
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
