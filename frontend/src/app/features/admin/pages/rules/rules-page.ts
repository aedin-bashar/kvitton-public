import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { forkJoin } from 'rxjs';
import { problemDetailsOf } from '../../../../core/api/problem-details';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { AdminCategory, AdminCategoryRule, AdminRulesApi } from '../../data-access/admin-rules';

type Slot<T> = T | 'error' | null;

interface Failure {
  readonly key: TranslationKey;
  readonly traceId: string | null;
}

const MATCH_TYPES = ['MerchantExact', 'MerchantContains', 'ItemContains', 'Regex'] as const;

@Component({
  selector: 'app-rules-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './rules-page.html',
})
export class RulesPage {
  private readonly api = inject(AdminRulesApi);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;
  protected readonly matchTypes = MATCH_TYPES;

  protected categoryName(category: AdminCategory): string {
    return this.translations.language() === 'en' ? category.nameEn : category.nameSv;
  }

  protected ruleCategoryName(rule: AdminCategoryRule): string {
    return this.translations.language() === 'en' ? rule.categoryNameEn : rule.categoryNameSv;
  }

  private readonly data =
    signal<Slot<{ categories: readonly AdminCategory[]; rules: readonly AdminCategoryRule[] }>>(
      null,
    );
  protected readonly failed = signal<Failure | null>(null);
  protected readonly loading = () => this.data() === null;

  protected readonly categories = () => {
    const value = this.data();

    return value === null || value === 'error' ? [] : value.categories;
  };

  protected readonly rules = () => {
    const value = this.data();

    return value === null || value === 'error' ? [] : value.rules;
  };

  protected readonly creating = signal(false);
  protected readonly newCategoryId = signal('');
  protected readonly newMatchType = signal<string>(MATCH_TYPES[0]);
  protected readonly newPattern = signal('');
  protected readonly newPriority = signal(0);
  protected readonly createSaving = signal(false);

  protected readonly editingId = signal<string | null>(null);
  protected readonly editCategoryId = signal('');
  protected readonly editMatchType = signal<string>(MATCH_TYPES[0]);
  protected readonly editPattern = signal('');
  protected readonly editPriority = signal(0);
  protected readonly editSaving = signal(false);

  protected readonly confirmingDeleteId = signal<string | null>(null);
  protected readonly deleting = signal(false);

  constructor() {
    this.load();
  }

  protected reload(): void {
    this.load();
  }

  protected startCreate(): void {
    this.creating.set(true);
    this.editingId.set(null);
    this.newCategoryId.set(this.categories()[0]?.id ?? '');
    this.newMatchType.set(MATCH_TYPES[0]);
    this.newPattern.set('');
    this.newPriority.set(0);
  }

  protected cancelCreate(): void {
    this.creating.set(false);
  }

  protected setNewCategoryId(value: string): void {
    this.newCategoryId.set(value);
  }

  protected setNewMatchType(value: string): void {
    this.newMatchType.set(value);
  }

  protected setNewPattern(value: string): void {
    this.newPattern.set(value);
  }

  protected setNewPriority(value: string): void {
    const parsed = Number(value);
    this.newPriority.set(Number.isFinite(parsed) ? Math.floor(parsed) : 0);
  }

  protected saveCreate(): void {
    if (!this.newCategoryId() || !this.newPattern()) {
      return;
    }

    this.createSaving.set(true);

    this.api
      .createRule({
        categoryId: this.newCategoryId(),
        matchType: this.newMatchType(),
        pattern: this.newPattern(),
        priority: this.newPriority(),
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.createSaving.set(false);
          this.creating.set(false);
          this.load();
        },
        error: () => this.createSaving.set(false),
      });
  }

  protected startEdit(rule: AdminCategoryRule): void {
    this.creating.set(false);
    this.editingId.set(rule.id);
    this.editCategoryId.set(rule.categoryId);
    this.editMatchType.set(rule.matchType);
    this.editPattern.set(rule.pattern);
    this.editPriority.set(rule.priority);
  }

  protected cancelEdit(): void {
    this.editingId.set(null);
  }

  protected setEditCategoryId(value: string): void {
    this.editCategoryId.set(value);
  }

  protected setEditMatchType(value: string): void {
    this.editMatchType.set(value);
  }

  protected setEditPattern(value: string): void {
    this.editPattern.set(value);
  }

  protected setEditPriority(value: string): void {
    const parsed = Number(value);
    this.editPriority.set(Number.isFinite(parsed) ? Math.floor(parsed) : 0);
  }

  protected saveEdit(id: string): void {
    this.editSaving.set(true);

    this.api
      .updateRule(id, {
        categoryId: this.editCategoryId(),
        matchType: this.editMatchType(),
        pattern: this.editPattern(),
        priority: this.editPriority(),
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.editSaving.set(false);
          this.editingId.set(null);
          this.load();
        },
        error: () => this.editSaving.set(false),
      });
  }

  protected askDelete(id: string): void {
    this.confirmingDeleteId.set(id);
  }

  protected cancelDelete(): void {
    this.confirmingDeleteId.set(null);
  }

  protected confirmDelete(id: string): void {
    this.deleting.set(true);

    this.api
      .deleteRule(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.deleting.set(false);
          this.confirmingDeleteId.set(null);
          this.load();
        },
        error: () => this.deleting.set(false),
      });
  }

  private load(): void {
    this.failed.set(null);

    forkJoin({ categories: this.api.categories(), rules: this.api.rules({ pageSize: 100 }) })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ categories, rules }) => this.data.set({ categories, rules: rules.rules }),
        error: (error: unknown) => {
          this.data.set('error');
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
