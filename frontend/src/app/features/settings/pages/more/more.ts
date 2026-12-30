import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../../core/auth/auth.service';
import { LogoutButton } from '../../../../core/layout/logout-button';
import { LanguageSwitcher } from '../../../../core/i18n/language-switcher';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { Profile, UserProfile } from '../../data-access/profile';

interface MoreLink {
  readonly labelKey: TranslationKey;
  readonly route: string;
  readonly icon: string;
  readonly iconBg: string;
}

interface MoreSection {
  readonly headingKey: TranslationKey;
  readonly links: readonly MoreLink[];
}

@Component({
  selector: 'app-more',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, LanguageSwitcher, LogoutButton],
  templateUrl: './more.html',
})
export class More {
  private readonly auth = inject(AuthService);
  private readonly profile = inject(Profile);
  private readonly destroyRef = inject(DestroyRef);

  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;

  protected readonly email = computed(() => this.auth.user()?.email ?? null);

  private readonly loaded = signal<UserProfile | null>(null);

  protected readonly displayName = computed(() => this.loaded()?.displayName ?? null);

  protected readonly emailVerified = computed(() => this.loaded()?.emailVerified ?? false);

  protected readonly avatar = computed(() => {
    const source = (this.displayName()?.trim() || this.email()?.trim()) ?? '';
    return source.charAt(0).toUpperCase() || '?';
  });

  protected readonly currencyCode = computed(() => this.loaded()?.currencyCode ?? null);

  protected readonly dateSample = computed(() =>
    new Intl.DateTimeFormat(this.translations.language()).format(new Date()),
  );

  protected readonly settingsProfile = '/settings/profile';
  protected readonly settingsData = '/settings/data';

  protected readonly sections: readonly MoreSection[] = [
    {
      headingKey: 'more.sectionAccount',
      links: [
        {
          labelKey: 'more.profile',
          route: '/settings/profile',
          icon: 'M8 8a4 4 0 1 0 8 0 4 4 0 1 0-8 0M4 21q0-6 8-6t8 6',
          iconBg: 'bg-slate-100',
        },
        {
          labelKey: 'more.security',
          route: '/settings/security',
          icon: 'M5 10h14v11H5zM8 10V7a4 4 0 0 1 8 0v3M12 14v3',
          iconBg: 'bg-slate-100',
        },
        {
          labelKey: 'more.sessions',
          route: '/settings/security',
          icon: 'M6 2h12v20H6zM11 18h2',
          iconBg: 'bg-slate-100',
        },
      ],
    },
    {
      headingKey: 'more.sectionApp',
      links: [
        {
          route: '/map',
          labelKey: 'insightsMap.title',
          icon: 'M3 5l6-2 6 2 6-2v16l-6 2-6-2-6 2zM9 3v16m6-14v16',
          iconBg: 'bg-blue-50',
        },
        {
          labelKey: 'more.warranties',
          route: '/warranties',
          icon: 'M12 2 4 5v6q0 7 8 11 8-4 8-11V5z M8 12l3 3 5-6',
          iconBg: 'bg-amber-50',
        },
        {
          labelKey: 'more.categories',
          route: '/settings/categories',
          icon: 'M3 3h8l10 10-8 8L3 11zM8 7v1',
          iconBg: 'bg-green-50',
        },
        {
          labelKey: 'more.preferences',
          route: '/settings/preferences',
          icon: 'M4 6h16M4 12h16M4 18h16M9 4v4m6 2v4m-6 2v4',
          iconBg: 'bg-blue-50',
        },
        {
          labelKey: 'more.export',
          route: '/export',
          icon: 'M12 3v13m-5-5 5 5 5-5M4 17v4h16v-4',
          iconBg: 'bg-slate-100',
        },
      ],
    },
  ];

  constructor() {
    this.profile
      .get()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (profile) => this.loaded.set(profile),
        error: () => this.loaded.set(null),
      });
  }
}
