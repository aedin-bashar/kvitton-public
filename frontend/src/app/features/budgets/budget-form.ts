import { A11yModule } from '@angular/cdk/a11y';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { TranslationService } from '../../core/i18n/translation.service';
import { TranslationKey } from '../../core/i18n/translations';
import { Category, categoryName } from '../receipts/data-access/categories';
import { Budget, BudgetPeriodType, BudgetsApi } from './data-access/budgets';

interface CategoryOption {
  readonly id: string;
  readonly name: string;
  readonly colorHex: string;
}

@Component({
  selector: 'app-budget-form',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [A11yModule, FormsModule],
  templateUrl: './budget-form.html',
})
export class BudgetForm {
  private readonly budgets = inject(BudgetsApi);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  readonly budget = input<Budget | null>(null);

  readonly categories = input<readonly Category[]>([]);

  readonly reportingCurrency = input('SEK');

  readonly changed = output<void>();

  readonly closed = output<void>();

  protected readonly categoryId = signal<string | null>(null);
  protected readonly periodType = signal<BudgetPeriodType>('monthly');
  protected readonly amount = signal('');
  protected readonly startDate = signal(today());

  protected readonly saving = signal(false);
  protected readonly confirmingDelete = signal(false);
  protected readonly failure = signal<TranslationKey | null>(null);

  protected readonly editing = computed(() => this.budget() !== null);

  protected readonly currencyCode = computed(
    () => this.budget()?.currencyCode ?? this.reportingCurrency(),
  );

  protected readonly options = computed<readonly CategoryOption[]>(() => {
    const language = this.translations.language();

    return this.categories()
      .filter((category) => category.isActive || category.id === this.budget()?.categoryId)
      .map((category) => ({
        id: category.id,
        name: categoryName(category, language),
        colorHex: category.colorHex,
      }));
  });

  protected readonly canSave = computed(() => this.parsedAmount() !== null);

  private seeded = false;

  constructor() {
    effect(() => {
      const existing = this.budget();

      if (existing !== null && !this.seeded) {
        this.seeded = true;
        this.categoryId.set(existing.categoryId);
        this.periodType.set(existing.periodType);
        this.amount.set(String(existing.amountLimit));
      }
    });
  }

  protected close(): void {
    this.closed.emit();
  }

  protected setPeriod(periodType: BudgetPeriodType): void {
    this.periodType.set(periodType);
  }

  protected save(): void {
    const limit = this.parsedAmount();

    if (limit === null || this.saving()) {
      return;
    }

    this.saving.set(true);
    this.failure.set(null);

    const existing = this.budget();
    const request =
      existing === null
        ? this.budgets.create({
            categoryId: this.categoryId(),
            periodType: this.periodType(),
            amountLimit: limit,
            currencyCode: this.currencyCode(),
            startDate: this.startDate(),
          })
        : this.budgets.update(existing.id, {
            categoryId: this.categoryId(),
            periodType: this.periodType(),
            amountLimit: limit,
          });

    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.saving.set(false);
        this.changed.emit();
      },
      error: (error: unknown) => this.fail(error),
    });
  }

  protected requestDelete(): void {
    if (!this.confirmingDelete()) {
      this.confirmingDelete.set(true);

      return;
    }

    const existing = this.budget();

    if (existing === null || this.saving()) {
      return;
    }

    this.saving.set(true);
    this.failure.set(null);

    this.budgets
      .remove(existing.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.changed.emit();
        },
        error: (error: unknown) => this.fail(error),
      });
  }

  private fail(error: unknown): void {
    this.saving.set(false);
    this.confirmingDelete.set(false);
    this.failure.set(
      error instanceof HttpErrorResponse && error.status === 0
        ? 'error.offline'
        : 'budgets.form.saveError',
    );
  }

  private parsedAmount(): number | null {
    const value = Number(this.amount().trim().replace(',', '.'));

    return Number.isFinite(value) && value > 0 ? value : null;
  }
}

function today(): string {
  const now = new Date();
  const local = new Date(now.getTime() - now.getTimezoneOffset() * 60_000);

  return local.toISOString().slice(0, 10);
}
