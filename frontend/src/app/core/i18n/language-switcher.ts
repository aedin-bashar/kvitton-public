import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { Language, LANGUAGE_LABELS, LANGUAGES } from './language';
import { TranslationService } from './translation.service';

@Component({
  selector: 'app-language-switcher',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (variant() === 'segmented') {
      <div class="seg" role="group" [attr.aria-label]="t('a11y.language')">
        @for (option of languages; track option) {
          <button
            type="button"
            class="seg-opt"
            [class.active]="option === language()"
            [attr.aria-pressed]="option === language()"
            (click)="use(option)"
          >
            {{ labels[option] }}
          </button>
        }
      </div>
    } @else {
      <div class="text-center" role="group" [attr.aria-label]="t('a11y.language')">
        @for (option of languages; track option; let last = $last) {
          @if (option === language()) {
            <span class="text-2xs text-faint">{{ labels[option] }}</span>
          } @else {
            <button
              type="button"
              class="text-2xs text-brand-dark inline-flex min-h-11 items-center px-2 font-semibold"
              (click)="use(option)"
            >
              {{ labels[option] }}
            </button>
          }
          @if (!last) {
            <span class="text-2xs text-faint" aria-hidden="true"> · </span>
          }
        }
      </div>
    }
  `,
})
export class LanguageSwitcher {
  private readonly translation = inject(TranslationService);

  readonly variant = input<'segmented' | 'inline'>('segmented');

  protected readonly languages = LANGUAGES;
  protected readonly labels = LANGUAGE_LABELS;
  protected readonly language = this.translation.language;
  protected readonly t = this.translation.t;

  protected use(language: Language): void {
    this.translation.use(language);
  }
}
