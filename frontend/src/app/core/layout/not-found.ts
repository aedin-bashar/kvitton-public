import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslationService } from '../i18n/translation.service';

@Component({
  selector: 'app-not-found',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <main class="mx-auto flex min-h-dvh w-full max-w-md flex-col justify-center">
      <div class="empty">
        <div class="text-3xl" aria-hidden="true">🧾</div>
        <h1 class="text-2xl font-bold">{{ t('notFound.title') }}</h1>
        <p class="text-muted text-sm">{{ t('notFound.body') }}</p>
        <a class="btn-primary mt-2 w-auto px-4" routerLink="/">{{ t('notFound.home') }}</a>
      </div>
    </main>
  `,
})
export class NotFound {
  protected readonly t = inject(TranslationService).t;
}
