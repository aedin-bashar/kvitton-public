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
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { Categories, Category, categoryName } from '../../../receipts/data-access/categories';
import { CategoryRules, LearnedRule } from '../../data-access/category-rules';
import { CategoryForm } from '../../category-form';

type Tab = 'categories' | 'rules';

type FormState =
  { readonly open: false } | { readonly open: true; readonly category: Category | null };

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

interface CategoryRow {
  readonly id: string;
  readonly name: string;
  readonly colorHex: string;
  readonly isSystem: boolean;
  readonly isActive: boolean;
  readonly source: Category;
}

interface RuleRow {
  readonly id: string;
  readonly merchant: string;
  readonly category: string;
  readonly colorHex: string;
  readonly timesApplied: number;
}

@Component({
  selector: 'app-categories-settings',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CategoryForm],
  templateUrl: './categories-settings.html',
})
export class CategoriesSettings {
  private readonly categories = inject(Categories);
  private readonly rules = inject(CategoryRules);
  private readonly location = inject(Location);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  protected readonly tab = signal<Tab>('categories');
  protected readonly form = signal<FormState>({ open: false });

  protected readonly loading = signal(true);
  protected readonly failure = signal<Failure | null>(null);

  protected readonly removing = signal<string | null>(null);
  protected readonly deleteFailed = signal(false);

  private readonly categoryList = signal<readonly Category[]>([]);
  private readonly ruleList = signal<readonly LearnedRule[]>([]);

  protected readonly categoryRows = computed<readonly CategoryRow[]>(() => {
    const language = this.translations.language();

    return this.categoryList().map((category) => ({
      id: category.id,
      name: categoryName(category, language),
      colorHex: category.colorHex,
      isSystem: category.isSystem,
      isActive: category.isActive,
      source: category,
    }));
  });

  protected readonly ruleRows = computed<readonly RuleRow[]>(() => {
    const language = this.translations.language();

    return this.ruleList().map((rule) => ({
      id: rule.id,
      merchant: rule.merchant ?? rule.merchantKey,
      category: language === 'sv' ? rule.categoryNameSv : rule.categoryNameEn,
      colorHex: rule.categoryColorHex,
      timesApplied: rule.timesApplied,
    }));
  });

  constructor() {
    this.fetch();
  }

  protected showTab(tab: Tab): void {
    this.tab.set(tab);
  }

  protected back(): void {
    this.location.back();
  }

  protected reload(): void {
    this.fetch();
  }

  protected addCategory(): void {
    this.form.set({ open: true, category: null });
  }

  protected editCategory(row: CategoryRow): void {
    if (!row.isSystem) {
      this.form.set({ open: true, category: row.source });
    }
  }

  protected closeForm(): void {
    this.form.set({ open: false });
  }

  protected onSaved(): void {
    this.closeForm();
    this.fetchCategories();
  }

  protected removeRule(id: string): void {
    if (this.removing() !== null) {
      return;
    }

    this.removing.set(id);
    this.deleteFailed.set(false);

    this.rules
      .remove(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.removing.set(null);
          this.ruleList.update((rules) => rules.filter((rule) => rule.id !== id));
        },
        error: () => {
          this.removing.set(null);
          this.deleteFailed.set(true);
        },
      });
  }

  private fetch(): void {
    this.loading.set(true);
    this.failure.set(null);

    this.categories
      .listForManagement()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (categories) => {
          this.categoryList.set(categories);
          this.fetchRules();
        },
        error: (error: unknown) => {
          this.loading.set(false);
          this.failure.set(failureOf(error));
        },
      });
  }

  private fetchRules(): void {
    this.rules
      .list()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (rules) => {
          this.loading.set(false);
          this.ruleList.set(rules);
        },
        error: (error: unknown) => {
          this.loading.set(false);
          this.failure.set(failureOf(error));
        },
      });
  }

  private fetchCategories(): void {
    this.categories
      .listForManagement()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (categories) => this.categoryList.set(categories),
      });
  }
}

function failureOf(error: unknown): Failure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  return { key: 'error.unexpected', traceId: problemDetailsOf(error)?.traceId ?? null };
}
