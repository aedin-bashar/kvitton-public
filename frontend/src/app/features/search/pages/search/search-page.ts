import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { RECEIPTS_ROUTE } from '../../../capture/capture.paths';
import { SearchResultsView } from '../../search-results';
import { SearchSession } from '../../search-session';

const RECENT_LIMIT = 6;

const RECENT_KEY = 'kvitton.search.recent';

@Component({
  selector: 'app-search-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, SearchResultsView],
  providers: [SearchSession],
  templateUrl: './search-page.html',
})
export class SearchPage {
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;
  protected readonly receiptsRoute = RECEIPTS_ROUTE;

  protected readonly search = inject(SearchSession);
  protected readonly recent = signal<readonly string[]>(this.readRecent());

  private readonly field = viewChild<ElementRef<HTMLInputElement>>('field');

  constructor() {
    this.search.onSearched = (term) => this.remember(term);
  }

  protected clear(): void {
    this.search.input('');
    this.field()?.nativeElement.focus();
  }

  protected repeat(term: string): void {
    this.search.input(term);
  }

  private remember(term: string): void {
    const next = [term, ...this.recent().filter((entry) => entry !== term)].slice(0, RECENT_LIMIT);

    this.recent.set(next);

    try {
      localStorage.setItem(RECENT_KEY, JSON.stringify(next));
    } catch {}
  }

  private readRecent(): readonly string[] {
    try {
      const raw = localStorage.getItem(RECENT_KEY);
      const parsed: unknown = raw === null ? [] : JSON.parse(raw);

      return Array.isArray(parsed)
        ? parsed
            .filter((entry): entry is string => typeof entry === 'string')
            .slice(0, RECENT_LIMIT)
        : [];
    } catch {
      return [];
    }
  }
}
