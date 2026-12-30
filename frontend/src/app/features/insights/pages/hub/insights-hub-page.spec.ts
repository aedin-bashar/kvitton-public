import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { InsightsHubPage } from './insights-hub-page';

interface Bodies {
  summary: object;
  forecast: object;
  byCategory: object;
  byMerchant: object;
  topItems: object;
  trips: object;
  vat: object;
}

function bodies(over: Partial<Bodies> = {}): Bodies {
  return {
    summary: {
      from: '2026-08-01',
      to: '2026-08-31',
      currencyCode: 'SEK',
      totalSpent: 4280.3,
      receiptCount: 32,
      averageReceipt: 134,
      largestReceipt: 1299,
      previousFrom: '2026-07-01',
      previousTotalSpent: 3821,
      changePercentage: 12,
    },
    forecast: { projectedTotal: 5100, currencyCode: 'SEK' },
    byCategory: {
      categories: [{ nameSv: 'Livsmedel', nameEn: 'Groceries', sharePercentage: 43 }],
    },
    byMerchant: { merchantCount: 18 },
    topItems: {
      items: [
        { priceChangePercent: 8 },
        { priceChangePercent: 3 },
        { priceChangePercent: 2 },
        { priceChangePercent: -4 },
        { priceChangePercent: null },
      ],
    },
    trips: { homeAvailability: 'available', trips: [{}] },
    vat: { from: '2026-08-01', totalVat: 612, currencyCode: 'SEK' },
    ...over,
  };
}

function text(fixture: ComponentFixture<InsightsHubPage>): string {
  return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
}

describe('the insights hub', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    sessionStorage.setItem('kvitton.insights.month', 'current');

    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    http.verify();
  });

  async function render(over: Partial<Bodies> = {}): Promise<ComponentFixture<InsightsHubPage>> {
    const body = bodies(over);
    const fixture = TestBed.createComponent(InsightsHubPage);
    fixture.detectChanges();

    flush('/api/insights/summary', body.summary);
    flush('/api/insights/forecast', body.forecast);
    flush('/api/insights/by-category', body.byCategory);
    flush('/api/insights/by-merchant', body.byMerchant);
    flush('/api/insights/items/top', body.topItems);
    flush('/api/insights/trips', body.trips);
    flush('/api/insights/vat', body.vat);

    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function flush(
    url: string,
    body: object | null,
    status?: { status: number; statusText: string },
  ): void {
    const request = http.expectOne((candidate) => candidate.url === url);

    if (status) {
      request.flush(body, status);
    } else {
      request.flush(body);
    }
  }

  it('cancels stale reads on month change and keeps July when returning from a report', async () => {
    const fixture = TestBed.createComponent(InsightsHubPage);
    fixture.detectChanges();
    const old = http.match(() => true);
    expect(old.length).toBe(6);
    const root = fixture.nativeElement as HTMLElement;
    const summary = root.querySelector('summary')!;
    summary.click();
    fixture.detectChanges();
    Array.from(root.querySelectorAll('button'))
      .find((b) => b.textContent.trim() === 'Välj månad')!
      .click();
    fixture.detectChanges();
    const month = root.querySelector('select')!;
    month.value = '7';
    month.dispatchEvent(new Event('change'));
    const year = root.querySelector<HTMLInputElement>('input[type=number]')!;
    year.value = '2026';
    year.dispatchEvent(new Event('input'));
    root.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    fixture.detectChanges();
    expect(old.every((request) => request.cancelled)).toBe(true);
    const july = http.match(() => true);
    expect(july.length).toBe(6);
    for (const request of july) {
      expect(request.request.params.get('from')).toBe('2026-07-01');
      expect(request.request.params.get('to')).toBe('2026-07-31');
      expect(request.request.url.endsWith('/forecast')).toBe(false);
      request.flush(request.request.url.endsWith('/summary') ? bodies().summary : {});
    }
    await fixture.whenStable();
    fixture.detectChanges();
    expect(text(fixture)).toContain('Juli 2026');
    fixture.destroy();
    const returned = TestBed.createComponent(InsightsHubPage);
    returned.detectChanges();
    const returnReads = http.match(() => true);
    expect(returnReads.length).toBe(6);
    returnReads.forEach((request) => {
      expect(request.request.params.get('from')).toBe('2026-07-01');
      request.flush({});
    });
    expect(text(returned)).toContain('Juli 2026');
    returned.destroy();
    sessionStorage.clear();
  });

  it('draws the "denna månad" total, the change chip and the comparison', async () => {
    const fixture = await render();
    const body = text(fixture);

    expect(body).toContain('Denna månad');
    expect(body).toContain('4 280,30 kr');
    expect(body).toContain('↑ 12 %');
    expect(body).toContain('mot juli');
    expect(body).toContain('3 821 kr');
  });

  it('draws a decrease as a saved-coloured chip with a down arrow', async () => {
    const fixture = await render({
      summary: { ...(bodies().summary as object), changePercentage: -9 },
    });

    const chip = (fixture.nativeElement as HTMLElement).querySelector('.chip-saved');

    expect(chip?.textContent).toContain('↓ 9 %');
  });

  it('shows no chip when the previous period came to zero', async () => {
    const fixture = await render({
      summary: { ...(bodies().summary as object), changePercentage: null },
    });

    expect((fixture.nativeElement as HTMLElement).querySelector('.chip-failed')).toBeNull();
    expect((fixture.nativeElement as HTMLElement).querySelector('.chip-saved')).toBeNull();
  });

  it('fills the grid from the summary and the forecast', async () => {
    const fixture = await render();
    const body = text(fixture);

    expect(body).toContain('Kvitton');
    expect(body).toContain('32');
    expect(body).toContain('134 kr');
    expect(body).toContain('1 299');
    expect(body).toContain('Prognos');
    expect(body).toContain('5 100');
  });

  it('carries a headline figure and a link on every report row', async () => {
    const fixture = await render();
    const host = fixture.nativeElement as HTMLElement;
    const body = host.textContent ?? '';

    expect(body).toContain('Trend, jämförelse, kalender');
    expect(body).toContain('Livsmedel störst — 43 %');
    expect(body).toContain('18 butiker denna månad');
    expect(body).toContain('3 varor har blivit dyrare');
    expect(body).toContain('1 resa upptäckt');
    expect(body).toContain('612 kr moms i augusti');

    const hrefs = [...host.querySelectorAll<HTMLAnchorElement>('a.row-link, a[href^="/insights/"]')]
      .filter((a) => a.querySelector('.row-ic') !== null)
      .map((a) => a.getAttribute('href'));

    expect(hrefs).toEqual([
      '/insights/spending',
      '/insights/categories',
      '/insights/merchants',
      '/insights/items',
      '/insights/map',
      '/insights/vat',
    ]);
  });

  it('draws the "dearer" row in the warn colour only when something has grown dearer', async () => {
    const dearer = await render();
    expect((dearer.nativeElement as HTMLElement).querySelector('.text-warn')).not.toBeNull();

    const steady = await render({
      topItems: { items: [{ priceChangePercent: -4 }, { priceChangePercent: null }] },
    });
    expect((steady.nativeElement as HTMLElement).querySelector('.text-warn')).toBeNull();
    expect(text(steady)).toContain('Prishistorik per vara');
  });

  it('asks for a home city on the places row when trip detection cannot run', async () => {
    const fixture = await render({
      trips: { homeAvailability: 'notSet', trips: [] },
    });

    expect(text(fixture)).toContain('Ange en hemort');
  });

  it('degrades a single failed card to a dash and leaves the rest', async () => {
    const body = bodies();
    const fixture = TestBed.createComponent(InsightsHubPage);
    fixture.detectChanges();

    flush('/api/insights/summary', body.summary);
    flush('/api/insights/forecast', null, { status: 500, statusText: 'Server Error' });
    flush('/api/insights/by-category', body.byCategory);
    flush('/api/insights/by-merchant', body.byMerchant);
    flush('/api/insights/items/top', body.topItems);
    flush('/api/insights/trips', body.trips);
    flush('/api/insights/vat', body.vat);

    await fixture.whenStable();
    fixture.detectChanges();

    const content = text(fixture);

    expect(content).not.toContain('5 100');
    expect(content).toMatch(/Prognos\s*—/);
    expect(content).toContain('4 280,30 kr');
    expect(content).toContain('18 butiker denna månad');
  });

  it('follows the language', async () => {
    const fixture = await render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('This month');
    expect(body).toContain('Groceries largest — 43%');
    expect(body).toContain('18 shops this month');
  });
});
