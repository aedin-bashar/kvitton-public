import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { MerchantBreakdown } from '../../data-access/merchant-insights';
import { MerchantsPage } from './merchants-page';

function breakdown(over: Partial<MerchantBreakdown> = {}): MerchantBreakdown {
  return {
    from: '2026-07-01',
    to: '2026-07-31',
    currencyCode: 'SEK',
    totalSpent: 5000,
    receiptCount: 20,
    receiptsWithoutTotal: 0,
    receiptsWithoutMerchant: 0,
    merchantCount: 3,
    merchants: [
      {
        merchantId: 'a1111111-1111-1111-1111-111111111111',
        name: 'ICA Maxi Lindhagen',
        totalSpent: 1284,
        visits: 7,
        averageBasket: 183,
      },
      {
        merchantId: 'b2222222-2222-2222-2222-222222222222',
        name: 'Circle K Bromma',
        totalSpent: 989,
        visits: 2,
        averageBasket: 495,
      },
      {
        merchantId: 'c3333333-3333-3333-3333-333333333333',
        name: 'Espresso House',
        totalSpent: 468,
        visits: 6,
        averageBasket: 78,
      },
    ],
    newMerchants: [
      {
        merchantId: 'c3333333-3333-3333-3333-333333333333',
        name: 'Espresso House',
        firstVisit: '2026-07-14',
      },
    ],
    newMerchantCount: 1,
    ...over,
  };
}

describe('the merchants view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    sessionStorage.setItem('kvitton.insights.month', 'current');

    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  async function render(
    answer: MerchantBreakdown = breakdown(),
  ): Promise<ComponentFixture<MerchantsPage>> {
    const fixture = TestBed.createComponent(MerchantsPage);
    fixture.detectChanges();

    http.expectOne('/api/insights/by-merchant').flush(answer);

    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<MerchantsPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  function rowNames(fixture: ComponentFixture<MerchantsPage>): string[] {
    return [...fixture.nativeElement.querySelectorAll('a span.text-sm.font-medium')].map(
      (span) => (span as HTMLElement).textContent?.trim() ?? '',
    );
  }

  it('lists the shops by spend, with the visit line and the new-shops list', async () => {
    const fixture = await render();
    const body = text(fixture);

    expect(rowNames(fixture)[0]).toBe('ICA Maxi Lindhagen');
    expect(body).toContain('1 284 kr');
    expect(body).toContain('7 besök · snitt 183 kr');
    expect(body).toContain('Nya butiker i juli');
    expect(body).toContain('Första besöket 14 juli');
  });

  it('re-sorts to the visit ranking when "Besök" is pressed, no second request', async () => {
    const fixture = await render();

    const visits = [...fixture.nativeElement.querySelectorAll('button')].find(
      (button: HTMLButtonElement) => button.textContent?.trim() === 'Besök',
    ) as HTMLButtonElement;

    visits.click();
    fixture.detectChanges();

    expect(rowNames(fixture)).toEqual(['ICA Maxi Lindhagen', 'Espresso House', 'Circle K Bromma']);
    http.verify();
  });

  it('links every row to the merchant page', async () => {
    const fixture = await render();

    const link = [...fixture.nativeElement.querySelectorAll('a')].find(
      (anchor: HTMLAnchorElement) =>
        anchor
          .getAttribute('href')
          ?.includes('/insights/merchants/a1111111-1111-1111-1111-111111111111'),
    );

    expect(link).toBeDefined();
  });

  it('shows an empty state for a month with no shops', async () => {
    const fixture = await render(
      breakdown({ merchants: [], newMerchants: [], merchantCount: 0, newMerchantCount: 0 }),
    );

    expect(text(fixture)).toContain('Inga butiker under perioden');
  });

  it('offers a retry when the read fails', async () => {
    const fixture = TestBed.createComponent(MerchantsPage);
    fixture.detectChanges();

    http
      .expectOne('/api/insights/by-merchant')
      .flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Butikerna kunde inte hämtas.');

    const retry = [...fixture.nativeElement.querySelectorAll('button')].find(
      (button: HTMLButtonElement) => button.textContent?.trim() === 'Försök igen',
    ) as HTMLButtonElement;

    retry.click();
    http.expectOne('/api/insights/by-merchant').flush(breakdown());
    await fixture.whenStable();
  });

  it('says it in English too', async () => {
    const fixture = await render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    expect(text(fixture)).toContain('New shops in July');
    expect(text(fixture)).toContain('7 visits · avg 183 kr');
  });
});
