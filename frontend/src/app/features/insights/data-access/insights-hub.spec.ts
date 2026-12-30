import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Observable } from 'rxjs';
import { InsightsHub } from './insights-hub';

describe('InsightsHub', () => {
  let hub: InsightsHub;
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.setItem('kvitton.insights.month', 'current');
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    hub = TestBed.inject(InsightsHub);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function assertsPlainGet(call: Observable<unknown>, url: string): void {
    call.subscribe(() => undefined);

    const request = http.expectOne(url);

    expect(request.request.method).toBe('GET');
    expect(request.request.params.keys()).toEqual([]);

    request.flush({});
  }

  it('asks for the spending summary', () =>
    assertsPlainGet(hub.summary(), '/api/insights/summary'));

  it('asks for the forecast', () => assertsPlainGet(hub.forecast(), '/api/insights/forecast'));

  it('asks for the category breakdown', () =>
    assertsPlainGet(hub.categoryBreakdown(), '/api/insights/by-category'));

  it('asks for the merchant breakdown', () =>
    assertsPlainGet(hub.merchantBreakdown(), '/api/insights/by-merchant'));

  it('asks for the top items', () => assertsPlainGet(hub.topItems(), '/api/insights/items/top'));

  it('bounds detected trips to the current month', () => {
    hub.trips().subscribe();
    const request = http.expectOne((request) => request.url === '/api/insights/trips');
    expect(request.request.params.get('from')).toMatch(/^\d{4}-\d{2}-01$/);
    expect(request.request.params.get('to')).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    request.flush({});
  });

  it('asks for the VAT report', () => assertsPlainGet(hub.vat(), '/api/insights/vat'));
});
