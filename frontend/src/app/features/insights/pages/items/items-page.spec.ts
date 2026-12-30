import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideEchartsCore } from 'ngx-echarts';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { echarts } from '../../../../shared/charts/echarts';
import { ItemBreakdown, ItemPriceHistory } from '../../data-access/item-insights';
import { ItemsPage } from './items-page';

function breakdown(over: Partial<ItemBreakdown> = {}): ItemBreakdown {
  return {
    from: '2026-07-01',
    to: '2026-07-31',
    currencyCode: 'SEK',
    itemCount: 3,
    linesCounted: 120,
    linesWithoutTotal: 0,
    linesWithoutKey: 0,
    receiptsWithItems: 28,
    averageItemsPerReceipt: 4.3,
    averageItemPrice: 24.5,
    items: [
      {
        normalisedName: 'arla mellanmjölk',
        label: 'Arla Mellanmjölk 1,5 l',
        timesBought: 24,
        totalSpent: 442,
        firstUnitPrice: 16.6,
        latestUnitPrice: 18.9,
        priceChangePercent: 14,
      },
      {
        normalisedName: 'kaffe zoégas',
        label: 'Kaffe Zoégas 450 g',
        timesBought: 14,
        totalSpent: 1106,
        firstUnitPrice: 72,
        latestUnitPrice: 79,
        priceChangePercent: 9,
      },
      {
        normalisedName: 'ägg frigående',
        label: 'Ägg Frigående 12-p',
        timesBought: 18,
        totalSpent: 808,
        firstUnitPrice: 44.9,
        latestUnitPrice: 44.9,
        priceChangePercent: 0,
      },
    ],
    ...over,
  };
}

function history(over: Partial<ItemPriceHistory> = {}): ItemPriceHistory {
  return {
    normalisedName: 'arla mellanmjölk',
    label: 'Arla Mellanmjölk 1,5 l',
    currencyCode: 'SEK',
    timesBought: 19,
    totalSpent: 340,
    purchasesWithoutUnitPrice: 0,
    purchasesWithoutMerchant: 0,
    firstPurchase: '2026-01-08',
    latestPurchase: '2026-07-22',
    firstUnitPrice: 16.6,
    latestUnitPrice: 18.9,
    lowestUnitPrice: 16.5,
    highestUnitPrice: 18.9,
    priceChangePercent: 14,
    merchants: [
      {
        merchantId: 'a1111111-1111-1111-1111-111111111111',
        name: 'Willys Hornsberg',
        timesBought: 6,
        totalSpent: 99,
        firstUnitPrice: 16,
        latestUnitPrice: 16.5,
        lowestUnitPrice: 16,
        priceChangePercent: 3,
        points: [
          { date: '2026-02-03', unitPrice: 16 },
          { date: '2026-06-11', unitPrice: 16.5 },
        ],
      },
      {
        merchantId: 'b2222222-2222-2222-2222-222222222222',
        name: 'ICA Maxi Lindhagen',
        timesBought: 13,
        totalSpent: 241,
        firstUnitPrice: 16.6,
        latestUnitPrice: 18.9,
        lowestUnitPrice: 16.6,
        priceChangePercent: 14,
        points: [
          { date: '2026-01-08', unitPrice: 16.6 },
          { date: '2026-04-19', unitPrice: 17.5 },
          { date: '2026-07-22', unitPrice: 18.9 },
        ],
      },
    ],
    ...over,
  };
}

describe('the items view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    sessionStorage.setItem('kvitton.insights.month', 'current');

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideEchartsCore({ echarts }),
      ],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  async function render(
    over: {
      top?: Partial<ItemBreakdown>;
      history?: Partial<ItemPriceHistory>;
    } = {},
  ): Promise<ComponentFixture<ItemsPage>> {
    const fixture = TestBed.createComponent(ItemsPage);
    fixture.detectChanges();

    http.expectOne('/api/insights/items/top').flush(breakdown(over.top));

    const priceHistory = http.expectOne(
      (request) => request.url === '/api/insights/items/price-history',
    );
    expect(priceHistory.request.params.get('normalisedName')).toBe('arla mellanmjölk');
    priceHistory.flush(history(over.history));

    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<ItemsPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  function rowLabels(fixture: ComponentFixture<ItemsPage>): string[] {
    return [...fixture.nativeElement.querySelectorAll('button[aria-pressed] .font-medium')].map(
      (node) => (node as HTMLElement).textContent?.trim() ?? '',
    );
  }

  it('lists the most-bought items with the köp/total line and the change chip', async () => {
    const fixture = await render();
    const body = text(fixture);

    expect(rowLabels(fixture)).toEqual([
      'Arla Mellanmjölk 1,5 l',
      'Kaffe Zoégas 450 g',
      'Ägg Frigående 12-p',
    ]);
    expect(body).toContain('24 köp · 442 kr totalt');
    expect(body).toContain('↑ 14 %');
    expect(body).toContain('→ 0 %');
  });

  it('shows the amber alert counting the items that have grown dearer', async () => {
    const fixture = await render();

    expect(text(fixture)).toContain('2 varor du köper ofta har blivit dyrare.');
  });

  it('opens on the first item — chart, price span and the shop comparison', async () => {
    const fixture = await render();
    const body = text(fixture);

    expect(fixture.nativeElement.querySelector('app-chart')).not.toBeNull();
    expect(body).toContain('16,60 kr → 18,90 kr');
    expect(body).toContain('Samma vara, olika butiker');
    expect(body).toContain('Baserat på dina egna kvitton, inte på listpriser.');
    const comparisonNames = [...fixture.nativeElement.querySelectorAll('.progress')].map((bar) =>
      (bar.parentElement?.querySelector('span') as HTMLElement)?.textContent?.trim(),
    );
    expect(comparisonNames[0]).toBe('Willys Hornsberg');
  });

  it('gives the price chart a visually-hidden table alternative (binding rule 9)', async () => {
    const fixture = await render();

    const table = fixture.nativeElement.querySelector('app-chart figcaption table') as HTMLElement;

    expect(table.getAttribute('aria-label')).toBe('Prishistorik för Arla Mellanmjölk 1,5 l');
    expect([...table.querySelectorAll('thead th')].map((th) => th.textContent)).toEqual([
      'Månad',
      'Willys Hornsberg',
      'ICA Maxi Lindhagen',
    ]);

    const cells = [...table.querySelectorAll('tbody tr')].map((row) =>
      [...row.querySelectorAll('td')]
        .slice(1)
        .map((cell) => cell.textContent?.replace(/\s+/g, ' ')),
    );

    expect(cells).toEqual([
      ['—', '16,60 kr'],
      ['16,00 kr', '—'],
      ['—', '17,50 kr'],
      ['16,50 kr', '—'],
      ['—', '18,90 kr'],
    ]);
  });

  it('swaps to another item’s price history when its row is tapped, one request at a time', async () => {
    const fixture = await render();

    const zoegas = [...fixture.nativeElement.querySelectorAll('button[aria-pressed]')].find(
      (button) => (button as HTMLElement).textContent?.includes('Kaffe Zoégas 450 g'),
    ) as HTMLButtonElement;

    zoegas.click();
    fixture.detectChanges();

    const request = http.expectOne(
      (candidate) => candidate.url === '/api/insights/items/price-history',
    );
    expect(request.request.params.get('normalisedName')).toBe('kaffe zoégas');
    request.flush(history({ normalisedName: 'kaffe zoégas', label: 'Kaffe Zoégas 450 g' }));

    await fixture.whenStable();
    fixture.detectChanges();

    const chart = fixture.nativeElement.querySelector('app-chart figure');
    expect(chart?.getAttribute('aria-label')).toBe('Prishistorik för Kaffe Zoégas 450 g');
  });

  it('shows an empty state for a month with no items', async () => {
    const fixture = TestBed.createComponent(ItemsPage);
    fixture.detectChanges();

    http.expectOne('/api/insights/items/top').flush(breakdown({ items: [], itemCount: 0 }));
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Inga varor än');
  });

  it('offers a retry when the items read fails', async () => {
    const fixture = TestBed.createComponent(ItemsPage);
    fixture.detectChanges();

    http
      .expectOne('/api/insights/items/top')
      .flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Varorna kunde inte hämtas.');

    const retry = [...fixture.nativeElement.querySelectorAll('button')].find(
      (button: HTMLButtonElement) => button.textContent?.trim() === 'Försök igen',
    ) as HTMLButtonElement;

    retry.click();
    http.expectOne('/api/insights/items/top').flush(breakdown({ items: [], itemCount: 0 }));
    await fixture.whenStable();
  });

  it('retries just the detail card when the price-history read fails', async () => {
    const fixture = TestBed.createComponent(ItemsPage);
    fixture.detectChanges();

    http.expectOne('/api/insights/items/top').flush(breakdown());
    http
      .expectOne((request) => request.url === '/api/insights/items/price-history')
      .flush(null, { status: 500, statusText: 'Server Error' });

    await fixture.whenStable();
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('Mest köpta varor');
    expect(body).toContain('Prishistoriken kunde inte hämtas.');
  });

  it('says it in English too', async () => {
    const fixture = await render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('Most bought items');
    expect(body).toContain('Same item, different shops');
    expect(body).toContain('2 items you buy often have become more expensive.');
  });
});
