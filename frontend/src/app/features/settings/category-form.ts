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
import { Categories, Category } from '../receipts/data-access/categories';

@Component({
  selector: 'app-category-form',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [A11yModule, FormsModule],
  templateUrl: './category-form.html',
})
export class CategoryForm {
  private readonly categories = inject(Categories);
  private readonly translations = inject(TranslationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly t = this.translations.t;

  readonly category = input<Category | null>(null);

  readonly saved = output<Category>();

  readonly closed = output<void>();

  protected readonly nameSv = signal('');
  protected readonly nameEn = signal('');
  protected readonly colorHex = signal('#0d9488');
  protected readonly active = signal(true);

  protected readonly saving = signal(false);

  protected readonly failure = signal<TranslationKey | null>(null);

  protected readonly canSave = computed(
    () => this.nameSv().trim().length > 0 && this.nameEn().trim().length > 0,
  );

  protected readonly editing = computed(() => this.category() !== null);

  private seeded = false;

  constructor() {
    effect(() => {
      const existing = this.category();

      if (existing !== null && !this.seeded) {
        this.seeded = true;
        this.nameSv.set(existing.nameSv);
        this.nameEn.set(existing.nameEn);
        this.colorHex.set(existing.colorHex);
        this.active.set(existing.isActive);
      }
    });
  }

  protected close(): void {
    this.closed.emit();
  }

  protected save(): void {
    if (!this.canSave() || this.saving()) {
      return;
    }

    this.saving.set(true);
    this.failure.set(null);

    const existing = this.category();
    const edit = {
      nameSv: this.nameSv().trim(),
      nameEn: this.nameEn().trim(),
      iconName: existing?.iconName ?? 'tag',
      isActive: this.active(),
      colorHex: this.colorHex(),
    };

    const request =
      existing === null ? this.categories.create(edit) : this.categories.update(existing.id, edit);

    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (category) => {
        this.saving.set(false);
        this.saved.emit(category);
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.failure.set(
          error instanceof HttpErrorResponse && error.status === 0
            ? 'error.offline'
            : 'categoryForm.saveError',
        );
      },
    });
  }
}
