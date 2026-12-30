import { A11yModule } from '@angular/cdk/a11y';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslationService } from '../../core/i18n/translation.service';
import { TranslationKey } from '../../core/i18n/translations';
import { Categories, Category, categoryName } from './data-access/categories';

interface CategoryOption {
  readonly id: string;
  readonly name: string;
  readonly colorHex: string;
  readonly current: boolean;
}

@Component({
  selector: 'app-category-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [A11yModule],
  templateUrl: './category-picker.html',
})
export class CategoryPicker {
  private readonly categories = inject(Categories);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  readonly currentCategoryId = input<string | null>(null);

  readonly picked = output<string>();

  readonly closed = output<void>();

  protected readonly loading = signal(true);

  protected readonly failure = signal<TranslationKey | null>(null);

  private readonly categoryList = signal<readonly Category[]>([]);

  protected readonly options = computed<readonly CategoryOption[]>(() => {
    const language = this.translations.language();
    const current = this.currentCategoryId();

    return this.categoryList().map((category) => ({
      id: category.id,
      name: categoryName(category, language),
      colorHex: category.colorHex,
      current: category.id === current,
    }));
  });

  constructor() {
    this.fetch();
  }

  protected reload(): void {
    this.fetch();
  }

  protected close(): void {
    this.closed.emit();
  }

  protected choose(id: string): void {
    if (id === this.currentCategoryId()) {
      this.closed.emit();

      return;
    }

    this.picked.emit(id);
  }

  private fetch(): void {
    this.loading.set(true);
    this.failure.set(null);

    this.categories
      .list()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (categories) => {
          this.loading.set(false);
          this.categoryList.set(categories);
        },
        error: (error: unknown) => {
          this.loading.set(false);
          this.failure.set(
            error instanceof HttpErrorResponse && error.status === 0
              ? 'error.offline'
              : 'error.unexpected',
          );
        },
      });
  }
}
