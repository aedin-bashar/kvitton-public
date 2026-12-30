import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideEchartsCore } from 'ngx-echarts';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { echarts } from '../../../../shared/charts/echarts';
import { CategoryBreakdown, CategorySlice } from '../../data-access/category-insights';
import { CategoriesPage } from './categories-page';

function slice(over: Partial<CategorySlice>): CategorySlice {
  return {
    categoryId: '11111111-1111-1111-1111-111111111111',
    key: 'livsmedel',
    nameSv: 'Livsmedel',
    nameEn: 'Groceries',
    iconName: 'shopping-cart',
    colorHex: '#0d9488',
    totalSpent: 1842,
    receiptCount: 12,
    sharePercentage: 43,
    previousTotalSpent: 1810,
    previousReceiptCount: 11,
    changeAmount: 32,
    changePercentage: 1.8,
    ...over,
  };
}

function breakdown(over: Partial<CategoryBreakdown> = {}): CategoryBreakdown {
  return {
    from: '2026-07-01',
    to: '2026-07-31',
    previousFrom: '2026-06-01',
    previousTo: '2026-06-30',
    currencyCode: 'SEK',
    totalSpent: 4280,
    receiptCount: 32,
    receiptsWithoutTotal: 0,
    categories: [
      slice({}),
      slice({
        categoryId: '22222222-2222-2222-2222-222222222222',
        nameSv: 'Restaurang',
        nameEn: 'Restaurants',
        colorHex: '#6366f1',
        totalSpent: 751,
        sharePercentage: 18,
        previousTotalSpent: 411,
        changeAmount: 340,
      }),
      slice({
        categoryId: null,
        key: null,
        nameSv: null,
        nameEn: null,
        colorHex: null,
        totalSpent: 0,
        receiptCount: 2,
        sharePercentage: 0,
        previousTotalSpent: 0,
        changeAmount: 0,
      }),
    ],
    ...over,
  };
}

describe('the categories view', () => {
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
    answer: CategoryBreakdown = breakdown(),
  ): Promise<ComponentFixture<CategoriesPage>> {
    const fixture = TestBed.createComponent(CategoriesPage);
    fixture.detectChanges();

    http.expectOne('/api/insights/by-category').flush(answer);

    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<CategoriesPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('draws the donut, the legend and the biggest movers', async () => {
    const fixture = await render();
    const body = text(fixture);

    expect(fixture.nativeElement.querySelector('app-chart')).not.toBeNull();
    expect(body).toContain('Livsmedel');
    expect(body).toContain('43 %');
    expect(body).toContain('Största förändringar');
    expect(body).toContain('751 kr · var 411 kr i juni');
    expect(body).toContain('↑ 340');
  });

  it('links a legend row to the receipt list filtered by that category', async () => {
    const fixture = await render();

    const link = [...fixture.nativeElement.querySelectorAll('a')].find(
      (anchor: HTMLAnchorElement) =>
        anchor.getAttribute('href')?.includes('category=11111111-1111-1111-1111-111111111111'),
    );

    expect(link).toBeDefined();
  });

  it('shows the uncategorised hint and links it to ?category=none', async () => {
    const fixture = await render();

    expect(text(fixture)).toContain('2 kvitton saknar kategori');

    const hint = [...fixture.nativeElement.querySelectorAll('a')].find(
      (anchor: HTMLAnchorElement) => anchor.getAttribute('href')?.includes('category=none'),
    );

    expect(hint).toBeDefined();
  });

  it('gives the donut a visually-hidden table alternative (binding rule 9)', async () => {
    const fixture = await render();

    const table = fixture.nativeElement.querySelector('app-chart figcaption table') as HTMLElement;

    expect(table.getAttribute('aria-label')).toBe('Utgifter per kategori under perioden');
    expect([...table.querySelectorAll('thead th')].map((th) => th.textContent)).toEqual([
      'Kategori',
      'Andel',
      'Belopp',
    ]);

    const rows = [...table.querySelectorAll('tbody tr')].map((row) =>
      [...row.querySelectorAll('td')].map((cell) => cell.textContent?.replace(/\s+/g, ' ')),
    );

    expect(rows).toEqual([
      ['Livsmedel', '43 %', '1 842 kr'],
      ['Restaurang', '18 %', '751 kr'],
    ]);
  });

  it('shows an empty state when nothing was spent this month', async () => {
    const fixture = await render(breakdown({ totalSpent: 0, categories: [] }));

    expect(text(fixture)).toContain('Inga utgifter under perioden');
    expect(fixture.nativeElement.querySelector('app-chart')).toBeNull();
  });

  it('offers a retry when the read fails', async () => {
    const fixture = TestBed.createComponent(CategoriesPage);
    fixture.detectChanges();

    http
      .expectOne('/api/insights/by-category')
      .flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Kategorierna kunde inte hämtas.');

    const retry = [...fixture.nativeElement.querySelectorAll('button')].find(
      (button: HTMLButtonElement) => button.textContent?.trim() === 'Försök igen',
    ) as HTMLButtonElement;

    retry.click();
    http.expectOne('/api/insights/by-category').flush(breakdown());
    await fixture.whenStable();
  });

  it('says it in English too', async () => {
    const fixture = await render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    expect(text(fixture)).toContain('Biggest changes');
    expect(text(fixture)).toContain('Groceries');
  });
});
