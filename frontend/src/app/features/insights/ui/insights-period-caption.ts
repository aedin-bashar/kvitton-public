import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslationService } from '../../../core/i18n/translation.service';
import { InsightsPeriod } from '../data-access/insights-period';
@Component({
  selector: 'app-insights-period-caption',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<p class="text-muted px-4 pt-2 text-xs">
    {{ t('insightsPeriod.selected') }}
    {{ period.selected() ? period.label() : t('insightsPeriod.current') }}
  </p>`,
})
export class InsightsPeriodCaption {
  protected readonly period = inject(InsightsPeriod);
  protected readonly t = inject(TranslationService).t;
}
