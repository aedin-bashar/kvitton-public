import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { SearchResults } from '../../data-access/search';
import { SearchPage } from './search-page';

function results(over: Partial<SearchResults> = {}): SearchResults {
  return {
    query: 'batterier',
    merchants: [
      {
        merchantId: 'm1111111-1111-1111-1111-111111111111',
        name: 'Clas Ohlson',
        city: 'Insjön',
        visits: 3,
        totalSpent: 312,
        currencyCode: 'SEK',
        lastVisit: '2026-06-12',
      },
    ],
    moreMerchants: false,
    items: [
      {
        receiptId: 'r1111111-1111-1111-1111-111111111111',
        description: 'Batterier AA 4-pack',
        merchantName: 'Clas Ohlson',
        date: '2026-06-12',
        unitPrice: 89,
        totalPrice: 89,
        currencyCode: 'SEK',
      },
    ],
    moreItems: false,
    receipts: [],
    moreReceipts: false,
    ...over,
  };
}

describe('the search view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    vi.useFakeTimers();

    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    vi.useRealTimers();
    localStorage.clear();
    http.verify();
  });

  function render(): ComponentFixture<SearchPage> {
    const fixture = TestBed.createComponent(SearchPage);
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<SearchPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  function search(
    fixture: ComponentFixture<SearchPage>,
    term: string,
    over: Partial<SearchResults> = {},
  ): void {
    const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
    input.value = term;
    input.dispatchEvent(new Event('input'));

    vi.advanceTimersByTime(400);

    const request = http.expectOne((candidate) => candidate.url === '/api/search');
    expect(request.request.params.get('q')).toBe(term);
    request.flush(results({ query: term.trim(), ...over }));

    fixture.detectChanges();
  }

  it('shows the tip and no request until the term is long enough', () => {
    const fixture = render();

    const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
    input.value = 'b';
    input.dispatchEvent(new Event('input'));
    vi.advanceTimersByTime(400);

    http.expectNone((candidate) => candidate.url === '/api/search');
    expect(text(fixture)).toContain('Sök på belopp ("742"), butik eller vara.');
  });

  it('lists the item and merchant groups with a count line', () => {
    const fixture = render();

    search(fixture, 'batterier');

    const body = text(fixture);
    expect(body).toContain('Varor: 1 · Butiker: 1');
    expect(body).toContain('Batterier AA 4-pack');
    expect(body).toContain('Clas Ohlson · 12 juni 2026');
    expect(body).toContain('89,00');
    expect(body).toContain('3 besök');
  });

  it('adds a + to a group that has more than it shows', () => {
    const fixture = render();

    search(fixture, 'vara', { moreItems: true });

    expect(text(fixture)).toContain('Varor: 1+');
  });

  it('shows the money group for a numeric term', () => {
    const fixture = render();

    search(fixture, '742', {
      merchants: [],
      items: [],
      receipts: [
        {
          receiptId: 'r2222222-2222-2222-2222-222222222222',
          merchantName: 'ICA Maxi',
          status: 'NeedsReview',
          date: '2026-07-27',
          total: 742.5,
          currencyCode: 'SEK',
        },
      ],
    });

    const body = text(fixture);
    expect(body).toContain('Belopp: 1');
    expect(body).toContain('ICA Maxi');
    expect(body).toContain('742,50');
  });

  it('remembers a completed search as a chip and repeats it when tapped', () => {
    const fixture = render();

    search(fixture, 'batterier');

    const clear = fixture.nativeElement.querySelector('button[aria-label="Rensa sökfältet"]');
    clear.click();
    fixture.detectChanges();

    const chip = [...fixture.nativeElement.querySelectorAll('button.chip')].find(
      (node) => (node as HTMLElement).textContent?.trim() === 'batterier',
    ) as HTMLButtonElement;
    expect(chip).toBeTruthy();

    chip.click();
    vi.advanceTimersByTime(400);
    http.expectOne((candidate) => candidate.url === '/api/search').flush(results());
    fixture.detectChanges();

    expect(text(fixture)).toContain('Batterier AA 4-pack');
  });

  it('shows an empty state when nothing matched', () => {
    const fixture = render();

    search(fixture, 'zzz', { merchants: [], items: [], receipts: [] });

    expect(text(fixture)).toContain('Inga träffar');
    expect(text(fixture)).toContain('Inget kvitto matchar "zzz".');
  });

  it('offers a retry when the read fails', () => {
    const fixture = render();

    const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
    input.value = 'batterier';
    input.dispatchEvent(new Event('input'));
    vi.advanceTimersByTime(400);

    http
      .expectOne((candidate) => candidate.url === '/api/search')
      .flush(null, { status: 500, statusText: 'Server Error' });
    fixture.detectChanges();

    expect(text(fixture)).toContain('Sökningen kunde inte genomföras.');

    const retry = [...fixture.nativeElement.querySelectorAll('button')].find(
      (node: HTMLButtonElement) => node.textContent?.trim() === 'Försök igen',
    ) as HTMLButtonElement;

    retry.click();
    http.expectOne((candidate) => candidate.url === '/api/search').flush(results());
    fixture.detectChanges();

    expect(text(fixture)).toContain('Batterier AA 4-pack');
  });

  it('says it in English too', () => {
    const fixture = render();

    search(fixture, 'batterier');
    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('Items: 1 · Shops: 1');
    expect(body).toContain('3 visits');
  });
});
