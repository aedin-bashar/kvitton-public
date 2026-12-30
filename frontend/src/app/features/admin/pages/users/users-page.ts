import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { AdminUserSummary, AdminUsersApi } from '../../data-access/admin-users';

type Slot<T> = T | 'error' | null;
type StatusFilter = 'all' | 'unverified' | 'locked';

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface UserRow {
  readonly id: string;
  readonly email: string;
  readonly initials: string;
  readonly roleKey: TranslationKey;
  readonly statusChip: string;
  readonly statusKey: TranslationKey;
  readonly receiptCount: number;
  readonly quotaLabel: string;
  readonly quotaWarn: boolean;
  readonly created: string;
}

const PAGE_SIZE = 25;

@Component({
  selector: 'app-users-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  templateUrl: './users-page.html',
})
export class UsersPage {
  private readonly api = inject(AdminUsersApi);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  private readonly data =
    signal<Slot<{ rows: readonly AdminUserSummary[]; totalCount: number }>>(null);
  protected readonly failed = signal<Failure | null>(null);
  protected readonly loading = () => this.data() === null;

  protected readonly search = signal('');
  protected readonly statusFilter = signal<StatusFilter>('all');
  protected readonly pageNumber = signal(1);

  protected readonly filters: readonly {
    readonly value: StatusFilter;
    readonly labelKey: TranslationKey;
  }[] = [
    { value: 'all', labelKey: 'admin.users.filterAll' },
    { value: 'unverified', labelKey: 'admin.users.filterUnverified' },
    { value: 'locked', labelKey: 'admin.users.filterLocked' },
  ];

  protected readonly totalCount = () => {
    const value = this.data();

    return value === null || value === 'error' ? 0 : value.totalCount;
  };

  protected readonly rows = (): readonly UserRow[] => {
    const value = this.data();

    return value === null || value === 'error' ? [] : value.rows.map((row) => this.toRow(row));
  };

  constructor() {
    this.load();
  }

  protected onSearch(term: string): void {
    this.search.set(term);
    this.pageNumber.set(1);
    this.load();
  }

  protected setFilter(filter: StatusFilter): void {
    this.statusFilter.set(filter);
    this.pageNumber.set(1);
    this.load();
  }

  protected reload(): void {
    this.load();
  }

  protected previousPage(): void {
    if (this.pageNumber() > 1) {
      this.pageNumber.set(this.pageNumber() - 1);
      this.load();
    }
  }

  protected nextPage(): void {
    if (this.pageNumber() * PAGE_SIZE < this.totalCount()) {
      this.pageNumber.set(this.pageNumber() + 1);
      this.load();
    }
  }

  private load(): void {
    this.failed.set(null);

    const filter = this.statusFilter();

    this.api
      .list({
        search: this.search() || undefined,
        verified: filter === 'unverified' ? false : undefined,
        locked: filter === 'locked' ? true : undefined,
        sort: 'pagesUsed',
        page: this.pageNumber(),
        pageSize: PAGE_SIZE,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => this.data.set({ rows: result.users, totalCount: result.totalCount }),
        error: (error: unknown) => {
          this.data.set('error');
          this.failed.set(failureOf(error));
        },
      });
  }

  private toRow(user: AdminUserSummary): UserRow {
    const status = user.lockedOut ? 'locked' : user.emailVerified ? 'verified' : 'unverified';

    return {
      id: user.id,
      email: user.email,
      initials: user.email.slice(0, 2).toUpperCase(),
      roleKey: user.roles.includes('Admin') ? 'admin.users.roleAdmin' : 'admin.users.roleUser',
      statusChip:
        status === 'locked' ? 'chip-failed' : status === 'verified' ? 'chip-saved' : 'chip-waiting',
      statusKey:
        status === 'locked'
          ? 'admin.users.statusLocked'
          : status === 'verified'
            ? 'admin.users.statusVerified'
            : 'admin.users.statusUnverified',
      receiptCount: user.receiptCount,
      quotaLabel: `${user.pagesUsed}/${user.effectiveCap}`,
      quotaWarn: user.pagesUsed >= user.effectiveCap,
      created: user.createdAtUtc === null ? '—' : this.date(user.createdAtUtc),
    };
  }

  private date(value: string): string {
    return new Intl.DateTimeFormat(this.translations.language(), {
      day: 'numeric',
      month: 'long',
    }).format(new Date(value));
  }
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
