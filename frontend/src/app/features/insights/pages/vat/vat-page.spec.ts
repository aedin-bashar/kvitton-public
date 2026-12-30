import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { VatInsights } from '../../data-access/vat-insights';
import { VatPage } from './vat-page';

function report(over: Partial<VatInsights> = {}): VatInsights {
  return {
    from: '2026-07-01',
    to: '2026-07-31',
    businessOnly: false,
    currencyCode: 'SEK',
    totalVat: 612.4,
    tipTotal: 120,
    receiptCount: 22,
    receiptsWithVat: 18,
    receiptsWithBreakdown: 16,
    receiptsWithVatButNoBreakdown: 2,
    unbrokenTaxTotal: 41.5,
    rates: [
      { rate: 25, amount: 402.1, receiptCount: 14, lineCount: 18 },
      { rate: 12, amount: 186.2, receiptCount: 9, lineCount: 11 },
      { rate: 6, amount: 24.1, receiptCount: 2, lineCount: 2 },
    ],
    ...over,
  };
}

describe('the VAT view', () => {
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

  async function render(over: Partial<VatInsights> = {}): Promise<ComponentFixture<VatPage>> {
    const fixture = TestBed.createComponent(VatPage);
    fixture.detectChanges();

    const request = http.expectOne((candidate) => candidate.url === '/api/insights/vat');
    expect(request.request.params.get('businessOnly')).toBe('false');
    request.flush(report(over));

    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<VatPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('shows the period total and the rate split with a derived taxable base', async () => {
    const fixture = await render();
    const body = text(fixture);

    expect(body).toContain('Moms juli 2026');
    expect(body).toContain('612,40 kr');
    expect(body).toContain('25 % — normalskatt');
    expect(body).toContain('402,10');
    expect(body).toContain('Underlag 1 608,40 kr');
    expect(body).toContain('12 % — livsmedel');
    expect(body).toContain('6 % — resor och böcker');
  });

  it('draws the largest rate as a full bar and the others in proportion', async () => {
    const fixture = await render();

    const widths = [...fixture.nativeElement.querySelectorAll('.progress > i')].map((bar) =>
      (bar as HTMLElement).style.width.trim(),
    );

    expect(widths[0]).toBe('100%');
    expect(widths[1]).toBe('46%');
    expect(widths[2]).toBe('6%');
  });

  it('names the receipts whose VAT is not split by rate and kept out of the total', async () => {
    const fixture = await render();

    expect(text(fixture)).toContain(
      '2 kvitton har moms utan uppdelning (41,50 kr). Beloppet ingår inte i summan ovan.',
    );
  });

  it('shows an empty state for a month with no receipts', async () => {
    const fixture = await render({ receiptCount: 0, receiptsWithVat: 0, rates: [] });

    expect(text(fixture)).toContain('Ingen moms under perioden');
  });

  it('offers a retry when the report read fails', async () => {
    const fixture = TestBed.createComponent(VatPage);
    fixture.detectChanges();

    http
      .expectOne((candidate) => candidate.url === '/api/insights/vat')
      .flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Momsrapporten kunde inte hämtas.');

    const retry = [...fixture.nativeElement.querySelectorAll('button')].find(
      (button: HTMLButtonElement) => button.textContent?.trim() === 'Försök igen',
    ) as HTMLButtonElement;

    retry.click();
    http.expectOne((candidate) => candidate.url === '/api/insights/vat').flush(report());
    await fixture.whenStable();
  });

  it('says it in English too', async () => {
    const fixture = await render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('VAT July 2026');
    expect(body).toContain('25% — standard rate');
    expect(body).toContain('Net 1,608.40 kr');
  });
});
