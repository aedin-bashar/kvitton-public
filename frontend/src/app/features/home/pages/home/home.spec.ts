import { By } from '@angular/platform-browser';
import { InsightsPeriod } from '../../../insights/data-access/insights-period';
import { InsightsMonthPicker } from '../../../insights/ui/insights-month-picker';
import { AutoUpload } from '../../../capture/auto-upload';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Home } from './home';

describe('the home dashboard', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    sessionStorage.setItem('kvitton.insights.month', 'current');
    URL.createObjectURL = () => 'blob:kvitton/thumbnail';
    URL.revokeObjectURL = () => undefined;

    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.match(() => true).forEach((request) => !request.cancelled && request.flush(new Blob()));
  });

  async function render(failed: number): Promise<ComponentFixture<Home>> {
    const fixture = TestBed.createComponent(Home);
    fixture.detectChanges();

    http.expectOne('/api/insights/calendar').flush({
      days: [
        { date: '2026-11-01', receiptCount: 1, totalSpent: 19 },
        { date: '2026-11-02', receiptCount: 1, totalSpent: 25 },
      ],
    });
    http.expectOne('/api/insights/by-category').flush({
      categories: [
        { categoryId: 'food', nameSv: 'Matvaror', nameEn: 'Groceries', sharePercentage: 75 },
        { categoryId: null, nameSv: null, nameEn: null, sharePercentage: 25 },
      ],
    });
    http.expectNone('/api/budgets');
    http.expectOne('/api/insights/summary').flush({
      from: '2026-11-01',
      totalSpent: 4280.3,
      receiptCount: 12,
      currencyCode: 'SEK',
      changePercentage: 12.4,
    });
    http
      .expectOne((request) => request.url === '/api/receipts' && !request.params.has('status'))
      .flush({
        items: [
          {
            id: 'a',
            status: 'NeedsReview',
            waitingReason: null,
            failureReason: null,
            nextAutomaticRetryAtUtc: null,
            uploadedAtUtc: '2026-11-05T10:00:00Z',
            merchantName: 'Coop',
            totalAmount: 89,
            currencyCode: 'SEK',
          },
        ],
        page: 1,
        pageSize: 6,
        totalCount: 1,
      });
    http
      .expectOne((request) => request.params.get('status') === 'Failed')
      .flush({ items: [], page: 1, pageSize: 1, totalCount: failed });
    http.expectOne('/api/returns/open').flush([
      {
        receiptId: 'a',
        merchantName: 'Clas Ohlson',
        purchaseDate: '2026-10-20',
        totalAmount: 499,
        currencyCode: 'SEK',
        returnDeadline: '2026-11-19',
        daysRemaining: 5,
      },
    ]);

    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  it('shows the month, recent receipts and closing return windows', async () => {
    const text = ((await render(0)).nativeElement as HTMLElement).textContent ?? '';

    expect(text).toContain('Denna månad');
    expect(text).toMatch(/4\s280,30/);
    expect(text).toContain('+12 % mot förra månaden');
    expect(text).toContain('12 kvitton');
    expect(text).toContain('Coop');
    expect(text).toContain('Clas Ohlson');
    expect(text).toContain('5 dagar kvar');
    expect(text).not.toContain('kunde inte läsas');
  });

  it('accepts multiple photos from home without opening the camera', async () => {
    const fixture = await render(0);
    const input = fixture.nativeElement.querySelector('input[type=file]');
    expect(input.accept).toBe('image/*');
    expect(input.multiple).toBe(true);
    expect(input.hasAttribute('capture')).toBe(false);
    const files = [new File(['a'], 'a.jpg'), new File(['b'], 'b.jpg')];
    const add = vi
      .spyOn(TestBed.inject(AutoUpload), 'addFiles')
      .mockReturnValue({ accepted: 2, rejected: 0 });
    Object.defineProperty(input, 'files', { value: files });
    input.dispatchEvent(new Event('change'));
    expect(add).toHaveBeenCalledExactlyOnceWith(files);
  });

  it('uses the calendar and category shares from the API', async () => {
    const fixture = await render(0);
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('svg[role="img"] path[stroke-linejoin]')?.getAttribute('d')).toContain(
      'L600 10',
    );
    expect(
      Array.from(el.querySelectorAll('a')).find(
        (a) => a.getAttribute('href') === '/receipts?category=food&from=2026-11-01&to=2026-11-30',
      )?.textContent,
    ).toContain('Matvaror');
    expect(el.textContent).toContain('75%');
  });
  it('replaces all-time rows with December purchases and carries the period to Show all', async () => {
    const period = TestBed.inject(InsightsPeriod);
    period.choose('all');
    const fixture = TestBed.createComponent(Home);
    fixture.detectChanges();
    const previous = http.expectOne((r) => r.url === '/api/receipts' && !r.params.has('status'));
    expect(previous.request.params.has('from')).toBe(false);
    period.current.set('2026-12');
    period.select('2026-12');
    fixture.debugElement
      .query(By.directive(InsightsMonthPicker))
      .componentInstance.periodChange.emit();
    expect(previous.cancelled).toBe(true);
    const december = http.expectOne((r) => r.url === '/api/receipts' && r.params.has('from'));
    expect(december.request.params.get('from')).toBe('2026-12-01');
    expect(december.request.params.get('to')).toBe('2026-12-31');
    december.flush({
      items: ['Willys', 'Orient Food'].map((merchantName, i) => ({
        id: String(i),
        merchantName,
        status: 'NeedsReview',
        uploadedAtUtc: '2026-12-23T12:00:00Z',
        currencyCode: 'SEK',
        totalAmount: i ? 77 : 69.99,
      })),
      totalCount: 2,
      page: 1,
      pageSize: 6,
    });
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelectorAll('app-receipt-row')).toHaveLength(2);
    expect(
      Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('a'), (a) =>
        a.getAttribute('href'),
      ),
    ).toContain('/receipts?from=2026-12-01&to=2026-12-31');
    fixture.destroy();
    http.verify({ ignoreCancelled: true });
  });

  it('warns when receipts could not be read', async () => {
    const text = ((await render(2)).nativeElement as HTMLElement).textContent ?? '';

    expect(text).toContain('2 kvitto(n) kunde inte läsas');
  });
});
