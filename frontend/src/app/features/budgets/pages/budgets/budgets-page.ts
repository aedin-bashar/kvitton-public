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
import { forkJoin } from 'rxjs';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { Categories, Category, categoryName } from '../../../receipts/data-access/categories';
import { Profile } from '../../../settings/data-access/profile';
import { Budget, BudgetsApi } from '../../data-access/budgets';
import { BudgetForm } from '../../budget-form';

type Slot<T> = T | 'error' | null;

type FormState = { readonly open: false } | { readonly open: true; readonly budget: Budget | null };

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface HeroCard {
  readonly budget: Budget;
  readonly periodLabel: string;
  readonly spent: string;
  readonly ofLimit: string;
  readonly fill: number;
  readonly caption: string;
}

interface CategoryCard {
  readonly budget: Budget;
  readonly name: string;
  readonly colorHex: string;
  readonly ratio: string;
  readonly fill: number;
  readonly caption: string;
  readonly over: boolean;
}

@Component({
  selector: 'app-budgets-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BudgetForm],
  templateUrl: './budgets-page.html',
})
export class BudgetsPage {
  private readonly budgetsApi = inject(BudgetsApi);
  private readonly categoriesApi = inject(Categories);
  private readonly profileApi = inject(Profile);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  private readonly data = signal<
    Slot<{
      budgets: readonly Budget[];
      categories: readonly Category[];
      reportingCurrency: string;
    }>
  >(null);

  protected readonly form = signal<FormState>({ open: false });

  protected readonly loading = computed(() => this.data() === null);
  protected readonly failed = signal<Failure | null>(null);

  private readonly known = computed(() => {
    const value = this.data();

    return value === null || value === 'error' ? null : value;
  });

  protected readonly budgets = computed<readonly Budget[]>(() => this.known()?.budgets ?? []);

  protected readonly categories = computed<readonly Category[]>(
    () => this.known()?.categories ?? [],
  );

  protected readonly reportingCurrency = computed(
    () => this.budgets()[0]?.currencyCode ?? this.known()?.reportingCurrency ?? 'SEK',
  );

  protected readonly empty = computed(() => this.known() !== null && this.budgets().length === 0);

  private readonly total = computed(
    () => this.budgets().find((budget) => budget.categoryId === null) ?? null,
  );

  protected readonly hero = computed<HeroCard | null>(() => {
    void this.translations.language();
    const budget = this.total();

    if (budget === null) {
      return null;
    }

    const p = budget.progress;

    return {
      budget,
      periodLabel: this.periodLabel(budget),
      spent: this.whole(p.spent),
      ofLimit: this.t('budgets.ofLimit', {
        amount: this.money(p.limit, budget.currencyCode),
      }),
      fill: this.fill(p.fractionUsed),
      caption: this.caption(budget),
    };
  });

  protected readonly categoryCards = computed<readonly CategoryCard[]>(() => {
    void this.translations.language();
    const language = this.translations.language();
    const byId = new Map(this.categories().map((category) => [category.id, category]));

    return this.budgets()
      .filter((budget) => budget.categoryId !== null)
      .map<CategoryCard>((budget) => {
        const category = budget.categoryId === null ? undefined : byId.get(budget.categoryId);
        const p = budget.progress;

        return {
          budget,
          name: category ? categoryName(category, language) : this.t('budgets.unknownCategory'),
          colorHex: category?.colorHex ?? '#94a3b8',
          ratio: this.t('budgets.ratio', {
            spent: this.whole(p.spent),
            limit: this.whole(p.limit),
          }),
          fill: this.fill(p.fractionUsed),
          caption: this.caption(budget),
          over: p.isOverBudget,
        };
      });
  });

  protected readonly projectionNote = computed<string | null>(() => {
    void this.translations.language();
    const budget = this.total();

    if (budget === null) {
      return null;
    }

    const p = budget.progress;

    if (!p.isProjectedToExceed || p.isOverBudget) {
      return null;
    }

    return this.t(
      budget.periodType === 'weekly' ? 'budgets.projectionWeek' : 'budgets.projection',
      {
        period: this.periodName(budget),
        projected: this.money(p.projected, budget.currencyCode),
        over: this.money(p.projectedOverspend, budget.currencyCode),
      },
    );
  });

  constructor() {
    this.load();
  }

  protected reload(): void {
    this.load();
  }

  protected add(): void {
    this.form.set({ open: true, budget: null });
  }

  protected edit(budget: Budget): void {
    this.form.set({ open: true, budget });
  }

  protected closeForm(): void {
    this.form.set({ open: false });
  }

  protected onChanged(): void {
    this.closeForm();
    this.load();
  }

  private load(): void {
    this.data.set(null);
    this.failed.set(null);

    forkJoin({
      budgets: this.budgetsApi.list(),
      categories: this.categoriesApi.listForManagement(),
      profile: this.profileApi.get(),
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ budgets, categories, profile }) =>
          this.data.set({ budgets, categories, reportingCurrency: profile.currencyCode }),
        error: (error: unknown) => {
          this.data.set('error');
          this.failed.set(failureOf(error));
        },
      });
  }

  private periodLabel(budget: Budget): string {
    return budget.periodType === 'weekly'
      ? this.t('budgets.weekTotal')
      : this.t('budgets.monthTotal', { month: this.periodName(budget) });
  }

  private periodName(budget: Budget): string {
    return new Intl.DateTimeFormat(this.translations.language(), { month: 'long' }).format(
      new Date(`${budget.progress.periodStart}T00:00:00`),
    );
  }

  private caption(budget: Budget): string {
    const p = budget.progress;
    const currency = budget.currencyCode;

    if (p.isOverBudget) {
      return this.t('budgets.over', { amount: this.money(-p.remaining, currency) });
    }

    const remaining = this.t('budgets.remaining', { amount: this.money(p.remaining, currency) });

    if (budget.categoryId === null) {
      const days =
        p.daysRemaining === 1
          ? this.t('budgets.oneDayLeft')
          : this.t('budgets.daysLeft', { count: p.daysRemaining });

      return `${remaining} · ${days}`;
    }

    if (!p.isProjectedToExceed && p.daysRemaining > 0) {
      return `${remaining} · ${this.t('budgets.onTrack')}`;
    }

    return remaining;
  }

  private fill(fraction: number): number {
    return Math.max(0, Math.min(100, Math.round(fraction * 100)));
  }

  private money(value: number, code: string): string {
    if (code !== 'SEK') {
      return new Intl.NumberFormat(this.translations.language(), {
        style: 'currency',
        currency: code,
        maximumFractionDigits: 0,
      }).format(value);
    }

    return this.t('budgets.kronor', { amount: this.whole(value) });
  }

  private whole(value: number): string {
    return new Intl.NumberFormat(this.translations.language(), {
      maximumFractionDigits: 0,
    }).format(value);
  }
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
