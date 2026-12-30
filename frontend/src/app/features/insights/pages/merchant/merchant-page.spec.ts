import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import { MerchantSpending } from '../../data-access/merchant-insights';
import { MerchantPage } from './merchant-page';

const ID = '5c1d3e4a-0000-4000-8000-0000000000d1';

let route: BehaviorSubject<ReturnType<typeof convertToParamMap>>;
let query: BehaviorSubject<ReturnType<typeof convertToParamMap>>;

function page(over: Partial<MerchantSpending> = {}): MerchantSpending {
  return {
    merchantId: ID,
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
    usualItems: [
      { description: 'Arla Mellanmjölk 1,5 l', timesBought: 19, lastPrice: 18.9 },
      { description: 'Kaffe Zoégas 450 g', timesBought: 11, lastPrice: null },
    ],
    ...over,
  };
}

function text(fixture: ComponentFixture<MerchantPage>): string {
  return (fixture.nativeElement as HTMLElement).textContent ?? '';
}

describe('the merchant page', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    sessionStorage.setItem('kvitton.insights.month', 'current');

    route = new BehaviorSubject(convertToParamMap({ id: ID }));
    query = new BehaviorSubject(convertToParamMap({}));

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: ActivatedRoute,
          useValue: { paramMap: route.asObservable(), queryParamMap: query.asObservable() },
        },
      ],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  function request(id = ID): TestRequest {
    return http.expectOne((request) => request.url === `/api/insights/merchants/${id}`);
  }

  async function render(answer: MerchantSpending): Promise<ComponentFixture<MerchantPage>> {
    const fixture = TestBed.createComponent(MerchantPage);
    fixture.detectChanges();

    request().flush(answer);

    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  it('draws the name, the address, the totals and the first-and-last-visit line', async () => {
    const fixture = await render(page());
    const body = text(fixture);

    expect(body).toContain('ICA Maxi Lindhagen');
    expect(body).toContain('Lindhagensgatan 76, Stockholm');
    expect(body).toContain('Besök');
    expect(body).toContain('47');
    expect(body).toContain('Första besöket');
  });

  it('lists the usual items with their counts, and a price only when there is one', async () => {
    const fixture = await render(page());
    const body = text(fixture);

    expect(body).toContain('Du köper oftast');
    expect(body).toContain('Arla Mellanmjölk 1,5 l');
    expect(body).toContain('19 gånger');
    expect(body).toContain('Kaffe Zoégas 450 g');
  });

  it('links "show all receipts" at the receipt list, carrying the merchant id', async () => {
    const fixture = await render(page());

    const link = (fixture.nativeElement as HTMLElement).querySelector<HTMLAnchorElement>(
      'a.btn-ghost[href*="/receipts"]',
    );

    expect(link).not.toBeNull();
    expect(link!.getAttribute('href')).toContain(`merchant=${ID}`);
    expect(link!.textContent).toContain('47');
  });

  it('shows the "no data" screen for a shop the caller has no receipts from', async () => {
    const fixture = TestBed.createComponent(MerchantPage);
    fixture.detectChanges();

    request().flush({ errorCode: 'merchant.not_found' }, { status: 404, statusText: 'Not Found' });

    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Ingen data för butiken');
  });

  it('offers a retry on an unexpected failure', async () => {
    const fixture = TestBed.createComponent(MerchantPage);
    fixture.detectChanges();

    request().flush(
      { errorCode: 'internal.error', traceId: 'abc-123' },
      { status: 500, statusText: 'Server Error' },
    );

    await fixture.whenStable();
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('Något gick fel');
    expect(body).toContain('abc-123');

    (fixture.nativeElement as HTMLElement)
      .querySelector<HTMLButtonElement>('button.btn-ghost')!
      .click();

    request().flush(page());
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('ICA Maxi Lindhagen');
  });

  it('scopes the shop to the insights month by default', () => {
    const fixture = TestBed.createComponent(MerchantPage);
    fixture.detectChanges();

    const sent = request();
    expect(sent.request.params.has('from')).toBe(true);
    expect(sent.request.params.has('to')).toBe(true);
    expect(text(fixture)).toContain('Vald period:');
    sent.flush(page());
  });

  it('shows the whole history when opened from search or a receipt', async () => {
    query.next(convertToParamMap({ period: 'all' }));
    const fixture = TestBed.createComponent(MerchantPage);
    fixture.detectChanges();

    const sent = request();
    expect(sent.request.params.keys()).toEqual([]);
    sent.flush(page({ visits: 1, totalSpent: 549 }));
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Visar hela historiken');
    expect(text(fixture)).not.toContain('Vald månad:');
    expect(text(fixture)).not.toContain('Ingen data för butiken');
  });
});
