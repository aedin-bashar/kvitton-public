import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslationService } from '../../core/i18n/translation.service';
import { RECEIPTS_ROUTE } from '../capture/capture.paths';
import { SearchSession } from './search-session';

/** The hits of a non-idle search: loading, failure with retry, empty state, or grouped results. */
@Component({
  selector: 'app-search-results',
  host: { class: 'block' },
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  templateUrl: './search-results.html',
})
export class SearchResultsView {
  readonly session = input.required<SearchSession>();

  protected readonly t = inject(TranslationService).t;
  protected readonly receiptsRoute = RECEIPTS_ROUTE;
}
