import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MerchantInsights, MerchantSpending } from './merchant-insights';

const page: MerchantSpending = {
  merchantId: '5c1d3e4a-0000-4000-8000-0000000000d1',
  name: 'ICA Maxi Lindhagen',
  address: 'Lindhagensgatan 76',
  postalCode: '112 18',
  city: 'Stockholm',
  countryCode: 'SE',
  currencyCode: 'SEK',
  totalSpent: 12480,
  visits: 47,
  averageBasket: 265.53,
  firstVisit: '2026-01-08',
  lastVisit: '2026-07-27',
  usualItems: [{ description: 'Arla Mellanmjölk 1,5 l', timesBought: 19, lastPrice: 18.9 }],
};

describe('MerchantInsights', () => {
  let merchants: MerchantInsights;
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.setItem('kvitton.insights.month', 'current');
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    merchants = TestBed.inject(MerchantInsights);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for one merchant with a plain GET', () => {
    const answers: MerchantSpending[] = [];

    merchants.get(page.merchantId).subscribe((answer) => answers.push(answer));

    const request = http.expectOne(
      (request) => request.url === `/api/insights/merchants/${page.merchantId}`,
    );

    expect(request.request.method).toBe('GET');

    request.flush(page);

    expect(answers).toEqual([page]);
  });
});
