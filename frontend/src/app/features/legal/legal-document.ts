import { Location } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LanguageSwitcher } from '../../core/i18n/language-switcher';
import { TranslationService } from '../../core/i18n/translation.service';
import { TranslationKey } from '../../core/i18n/translations';

export interface LegalSection {
  readonly heading: TranslationKey;
  readonly body: readonly TranslationKey[];
  readonly link?: { readonly href: string; readonly label: TranslationKey };
}

@Component({
  selector: 'app-legal-document',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, LanguageSwitcher],
  template: `
    <div class="mx-auto flex min-h-dvh w-full max-w-md flex-col">
      <div class="flex items-center px-4 py-2">
        <button
          type="button"
          class="text-brand flex min-h-11 items-center text-sm font-semibold"
          (click)="back()"
        >
          {{ t('legal.back') }}
        </button>
      </div>

      <div class="px-5 pb-4">
        <h1 class="text-2xl font-bold">{{ t(title()) }}</h1>
        <p class="text-2xs text-faint mt-1">{{ t(updated()) }}</p>
        <p class="text-muted mt-3 text-sm">{{ t(intro()) }}</p>

        @for (section of sections(); track section.heading) {
          <section class="mt-5">
            <h2 class="text-sm font-semibold">{{ t(section.heading) }}</h2>
            @for (paragraph of section.body; track paragraph) {
              <p class="text-xs text-muted mt-1.5 leading-relaxed">{{ t(paragraph) }}</p>
            }
            @if (section.link; as link) {
              <a
                class="text-brand-dark inline-flex min-h-11 items-center text-xs font-semibold"
                [href]="link.href"
                target="_blank"
                rel="noopener"
              >
                {{ t(link.label) }}
              </a>
            }
          </section>
        }

        <a
          class="text-brand-dark mt-8 inline-flex min-h-11 items-center text-sm font-semibold"
          [routerLink]="otherLink()"
        >
          {{ t(otherLabel()) }} ›
        </a>
      </div>

      <div class="mt-auto px-5 pt-6 pb-4">
        <app-language-switcher variant="inline" />
      </div>
    </div>
  `,
})
export class LegalDocument {
  private readonly location = inject(Location);

  protected readonly t = inject(TranslationService).t;

  readonly title = input.required<TranslationKey>();
  readonly updated = input.required<TranslationKey>();
  readonly intro = input.required<TranslationKey>();
  readonly sections = input.required<readonly LegalSection[]>();
  readonly otherLink = input.required<string>();
  readonly otherLabel = input.required<TranslationKey>();

  protected back(): void {
    this.location.back();
  }
}
