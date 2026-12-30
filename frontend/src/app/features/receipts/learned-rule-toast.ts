import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { TranslationService } from '../../core/i18n/translation.service';

@Component({
  selector: 'app-learned-rule-toast',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './learned-rule-toast.html',
})
export class LearnedRuleToast {
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;

  readonly merchant = input.required<string>();

  readonly category = input.required<string>();

  readonly canUndo = input<boolean>(false);

  readonly undo = output<void>();

  readonly dismissed = output<void>();
}
