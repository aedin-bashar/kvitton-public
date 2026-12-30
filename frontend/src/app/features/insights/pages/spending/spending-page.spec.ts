import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideEchartsCore } from 'ngx-echarts';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { echarts } from '../../../../shared/charts/echarts';
import { CalendarInsights, SpendingTrend } from '../../data-access/spending-insights';
import { SpendingPage } from './spending-page';

function trend(over: Partial<SpendingTrend> = {}): SpendingTrend {
  return {
    granularity: 'month',
    from: '2025-09-01',
    to: '2026-08-31',
    currencyCode: 'SEK',
    points: [
      {
        key: '2026-07',
        from: '2026-07-01',
        to: '2026-07-31',
        totalSpent: 3821,
        receiptCount: 28,
        receiptsWithoutTotal: 0,
        rollingThreeMonthAverage: 3600,
        rollingTwelveMonthAverage: null,
      },
      {
        key: '2026-08',
        from: '2026-08-01',
        to: '2026-08-31',
        totalSpent: 4280,
        receiptCount: 32,
        receiptsWithoutTotal: 0,
        rollingThreeMonthAverage: 3900,
        rollingTwelveMonthAverage: null,
      },
    ],
    ...over,
  };
}

function calendar(over: Partial<CalendarInsights> = {}): CalendarInsights {
  return {
    year: 2026,
    month: 7,
    from: '2026-07-01',
    to: '2026-07-31',
    currencyCode: 'SEK',
    days: Array.from({ length: 31 }, (_, index) => ({
      date: `2026-07-${String(index + 1).padStart(2, '0')}`,
      totalSpent: index % 3 === 0 ? 0 : (index + 1) * 20,
      receiptCount: index % 3 === 0 ? 0 : 1,
      receiptsWithoutTotal: 0,
    })),
    mostCommonWeekday: 'friday',
    mostCommonHour: 17,
    receiptsWithoutTime: 2,
    daysWithoutPurchase: 9,
    ...over,
  };
}

describe('the spending view', () => {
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
    over: { trend?: Partial<SpendingTrend>; calendar?: Partial<CalendarInsights> } = {},
  ): Promise<ComponentFixture<SpendingPage>> {
    const fixture = TestBed.createComponent(SpendingPage);
    fixture.detectChanges();

    http
      .expectOne((request) => request.url === '/api/insights/spending-trend')
      .flush(trend(over.trend));
    http.expectOne('/api/insights/calendar').flush(calendar(over.calendar));

    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<SpendingPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('reads the trend at the default month granularity and the calendar once', async () => {
    const fixture = TestBed.createComponent(SpendingPage);
    fixture.detectChanges();

    const trendRequest = http.expectOne(
      (request) => request.url === '/api/insights/spending-trend',
    );

    expect(trendRequest.request.params.get('granularity')).toBe('month');
    trendRequest.flush(trend());

    http.expectOne('/api/insights/calendar').flush(calendar());
    await fixture.whenStable();
  });

  it('draws the trend chart, the calendar heading and the "När du handlar" figures', async () => {
    const fixture = await render();
    const body = text(fixture);

    expect(fixture.nativeElement.querySelector('app-chart')).not.toBeNull();
    expect(body).toContain('juli — dag för dag');
    expect(body).toContain('Vanligaste dagen');
    expect(body).toContain('fredag');
    expect(body).toContain('17–18');
    expect(body).toContain('9 av 31');
  });

  it('gives the trend chart a visually-hidden table alternative (binding rule 9)', async () => {
    const fixture = await render();

    const table = fixture.nativeElement.querySelector('app-chart figcaption table') as HTMLElement;

    expect(table.getAttribute('aria-label')).toBe('Utgifter per månad');
    expect([...table.querySelectorAll('thead th')].map((th) => th.textContent)).toEqual([
      'Period',
      'Utgifter',
      'Rullande 3-månaderssnitt',
    ]);

    const rows = [...table.querySelectorAll('tbody tr')].map((row) =>
      [...row.querySelectorAll('td')].map((cell) => cell.textContent?.replace(/\s+/g, ' ')),
    );

    expect(rows.length).toBe(2);
    expect(rows[0]?.slice(1)).toEqual(['3 821 kr', '3 600 kr']);
    expect(rows[1]?.slice(1)).toEqual(['4 280 kr', '3 900 kr']);
  });

  it('re-reads the trend with a new granularity when the segmented control is pressed', async () => {
    const fixture = await render();

    const year = [...fixture.nativeElement.querySelectorAll('button')].find(
      (button: HTMLButtonElement) => button.textContent?.trim() === 'År',
    ) as HTMLButtonElement;

    year.click();
    fixture.detectChanges();

    const request = http.expectOne((candidate) => candidate.url === '/api/insights/spending-trend');

    expect(request.request.params.get('granularity')).toBe('year');
    request.flush(trend({ granularity: 'year', points: [] }));
    await fixture.whenStable();
  });

  it('leaves the trend card with a retry when its read fails, and still draws the calendar', async () => {
    const fixture = TestBed.createComponent(SpendingPage);
    fixture.detectChanges();

    http
      .expectOne((request) => request.url === '/api/insights/spending-trend')
      .flush(null, { status: 500, statusText: 'Server Error' });
    http.expectOne('/api/insights/calendar').flush(calendar());

    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Trenden kunde inte hämtas.');
    expect(text(fixture)).toContain('juli — dag för dag');
  });

  it('says it in English too', async () => {
    const fixture = await render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    expect(text(fixture)).toContain('When you shop');
    expect(text(fixture)).toContain('July — day by day');
  });
});
