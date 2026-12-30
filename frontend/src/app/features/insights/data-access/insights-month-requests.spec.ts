import { Observable } from 'rxjs';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { CategoryInsights } from './category-insights';
import { InsightsHub } from './insights-hub';
import { InsightsPeriod } from './insights-period';
import { ItemInsights } from './item-insights';
import { MerchantInsights } from './merchant-insights';
import { PlacesInsightsApi } from './places-insights';
import { SpendingInsights } from './spending-insights';
import { VatInsightsApi } from './vat-insights';

describe('selected insight month across reports', () => {
  let http: HttpTestingController;
  beforeEach(() => {
    sessionStorage.clear();
    sessionStorage.setItem('kvitton.insights.month', 'current');
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    const period = TestBed.inject(InsightsPeriod);
    period.observeCurrent('2026-10-01');
    period.select('2026-07');
  });
  afterEach(() => {
    http.verify();
    sessionStorage.clear();
  });
  it('uses all history for totals and chart without a monthly calendar', () => {
    TestBed.inject(InsightsPeriod).choose('all');
    TestBed.inject(InsightsHub).summary().subscribe();
    const summary = http.expectOne((r) => r.url.endsWith('/summary'));
    expect(summary.request.params.get('from')).toBe('1900-01-01');
    summary.flush({});
    TestBed.inject(SpendingInsights)
      .chartDays()
      .subscribe((days) => expect(days[0].date).toBe('2020-06-15'));
    const trend = http.expectOne((r) => r.url.endsWith('/spending-trend'));
    expect(trend.request.params.get('start')).toBe('1900-01-01');
    expect(trend.request.params.get('end')).toBe(summary.request.params.get('to'));
    trend.flush({ points: [{ from: '2020-06-15', totalSpent: 90, receiptCount: 1 }] });
  });
  it('sends July purchase-date bounds to every hub card and drilldown', () => {
    const hub = TestBed.inject(InsightsHub);
    const calls: Observable<unknown>[] = [
      hub.summary(),
      hub.categoryBreakdown(),
      hub.merchantBreakdown(),
      hub.topItems(),
      hub.trips(),
      hub.vat(),
      TestBed.inject(CategoryInsights).breakdown(),
      TestBed.inject(MerchantInsights).breakdown(),
      TestBed.inject(MerchantInsights).get('shop'),
      TestBed.inject(ItemInsights).top(),
      TestBed.inject(ItemInsights).priceHistory('milk & eggs'),
      TestBed.inject(PlacesInsightsApi).places(),
      TestBed.inject(PlacesInsightsApi).trips(),
      TestBed.inject(VatInsightsApi).report(true),
    ];
    calls.forEach((call) => call.subscribe());
    const requests = http.match(() => true);
    expect(requests.length).toBe(calls.length);
    for (const request of requests) {
      expect(request.request.params.get('from')).toBe('2026-07-01');
      expect(request.request.params.get('to')).toBe('2026-07-31');
      if (request.request.url.endsWith('price-history'))
        expect(request.request.params.get('normalisedName')).toBe('milk & eggs');
      request.flush({});
    }
  });
  it('anchors the calendar and every trend granularity in July, retaining other filters', () => {
    const api = TestBed.inject(SpendingInsights);
    api.calendar().subscribe();
    const calendar = http.expectOne((r) => r.url.endsWith('/calendar'));
    expect(calendar.request.params.get('year')).toBe('2026');
    expect(calendar.request.params.get('month')).toBe('7');
    calendar.flush({});
    for (const granularity of ['week', 'month', 'year'] as const) {
      api.trend(granularity).subscribe();
      const trend = http.expectOne((r) => r.url.endsWith('/spending-trend'));
      expect(trend.request.params.get('end')).toBe('2026-07-31');
      expect(trend.request.params.get('granularity')).toBe(granularity);
      trend.flush({});
    }
    TestBed.inject(VatInsightsApi).report(true).subscribe();
    const vat = http.expectOne((r) => r.url.endsWith('/vat'));
    expect(vat.request.params.get('businessOnly')).toBe('true');
    vat.flush({});
  });
});
