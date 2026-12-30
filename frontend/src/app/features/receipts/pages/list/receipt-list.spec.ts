import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { ReceiptListItem, ReceiptListPage } from '../../data-access/receipts';
import { ReceiptList } from './receipt-list';

function row(id: string, status: string, extra: Partial<ReceiptListItem> = {}): ReceiptListItem {
  return {
    id,
    status,
    waitingReason: null,
    failureReason: null,
    nextAutomaticRetryAtUtc: null,
    uploadedAtUtc: '2026-07-28T09:12:00Z',
    merchantName: 'ICA Maxi',
    totalAmount: 123.5,
    currencyCode: 'SEK',
    purchaseDate: '2026-07-27',
    categoryNameSv: 'Livsmedel',
    categoryNameEn: 'Groceries',
    ...extra,
  };
}

function page(items: readonly ReceiptListItem[], total = items.length): ReceiptListPage {
  return { items, page: 1, pageSize: 25, totalCount: total };
}

describe('the receipt list', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    URL.createObjectURL = () => 'blob:kvitton/thumbnail';
    URL.revokeObjectURL = () => undefined;

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'receipts', children: [] }]),
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http
      .match(() => true)
      .filter((request) => !request.cancelled)
      .forEach((request) => request.flush(new Blob()));
  });

  async function render(
    items: readonly ReceiptListItem[],
    failed = 0,
  ): Promise<ComponentFixture<ReceiptList>> {
    const fixture = TestBed.createComponent(ReceiptList);
    fixture.detectChanges();

    http
      .expectOne(
        (request) => request.url === '/api/receipts' && request.params.get('status') === 'Failed',
      )
      .flush(page([], failed));
    http
      .expectOne((request) => request.url === '/api/receipts' && !request.params.has('status'))
      .flush(page(items));

    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function host(fixture: ComponentFixture<ReceiptList>): HTMLElement {
    return fixture.nativeElement as HTMLElement;
  }

  it('shows merchant, category, date and amount without a status for saved receipts', async () => {
    const fixture = await render([row('a', 'NeedsReview'), row('b', 'Confirmed')]);
    const text = host(fixture).textContent ?? '';

    expect(text).toContain('ICA Maxi');
    expect(text).toContain('Livsmedel');
    expect(text).toContain('123,50');
    expect(text).not.toContain('Sparat');
    expect(text).not.toContain('Granskat');
  });

  it('marks a receipt that is still being read and one that failed', async () => {
    const fixture = await render(
      [row('a', 'Processing', { merchantName: null }), row('b', 'Failed')],
      1,
    );
    const text = host(fixture).textContent ?? '';

    expect(text).toContain('Läser');
    expect(text).toContain('Bearbetning misslyckades');
  });

  it('offers no status filters at all when nothing has failed', async () => {
    const fixture = await render([row('a', 'NeedsReview')]);

    expect(host(fixture).querySelector('[aria-pressed]')).toBeNull();
  });

  it('offers "Misslyckade" only when something has failed, and filters through the URL', async () => {
    const fixture = await render([row('a', 'NeedsReview')], 2);
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);

    const failed = [
      ...host(fixture).querySelectorAll<HTMLButtonElement>('button[aria-pressed]'),
    ].find((button) => button.textContent?.includes('Misslyckade (2)'));

    expect(failed).toBeDefined();
    failed!.click();

    expect(navigate).toHaveBeenCalledWith(
      [],
      expect.objectContaining({ queryParams: { status: 'Failed' } }),
    );
  });

  it('shows the friendly empty state', async () => {
    const fixture = await render([]);

    expect(host(fixture).textContent).toContain('Du har inga kvitton än');
  });

  describe('searching in place', () => {
    afterEach(() => vi.useRealTimers());

    function type(fixture: ComponentFixture<ReceiptList>, value: string): void {
      const input = host(fixture).querySelector<HTMLInputElement>('input[type="search"]')!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
      vi.advanceTimersByTime(400);
      fixture.detectChanges();
    }

    function answerList(
      predicate: (params: URLSearchParams) => boolean,
      items: readonly ReceiptListItem[],
    ): void {
      http
        .match(
          (request) => request.url === '/api/receipts' && request.params.get('status') === 'Failed',
        )
        .forEach((request) => request.flush(page([], 0)));
      const wanted = http.expectOne(
        (request) =>
          request.url === '/api/receipts' &&
          !request.params.has('status') &&
          predicate(new URLSearchParams(request.params.toString())),
      );
      wanted.flush(page(items));
    }

    it('keeps the list below two characters, without asking the server', async () => {
      const fixture = await render([row('a', 'NeedsReview')]);
      vi.useFakeTimers();

      type(fixture, 'D');

      http.expectNone(
        (request) => request.url === '/api/receipts' || request.url === '/api/search',
      );
      expect(host(fixture).querySelector('table')).not.toBeNull();
      expect(host(fixture).textContent).toContain('ICA Maxi');
    });

    it('filters the list itself while typing, so a hit is one click from its receipt', async () => {
      const fixture = await render([
        row('w', 'NeedsReview', { merchantName: 'Willys' }),
        row('d', 'NeedsReview', { merchantName: 'Dressmann AB(329)' }),
      ]);
      vi.useFakeTimers();

      type(fixture, 'Dress');
      answerList(
        (params) => params.get('q') === 'Dress' && params.get('page') === '1',
        [row('d', 'NeedsReview', { merchantName: 'Dressmann AB(329)' })],
      );
      fixture.detectChanges();

      http.expectNone((request) => request.url === '/api/search');
      expect(host(fixture).querySelector('table')).not.toBeNull();
      expect(host(fixture).textContent).not.toContain('Willys');
      const link = [...host(fixture).querySelectorAll<HTMLAnchorElement>('table a')].find((a) =>
        a.textContent?.includes('Dressmann AB(329)'),
      );
      expect(link?.getAttribute('href')).toBe('/receipts/d');

      host(fixture)
        .querySelector<HTMLButtonElement>('button[aria-label="Rensa sökfältet"]')!
        .click();
      fixture.detectChanges();
      answerList(
        (params) => !params.has('q'),
        [
          row('w', 'NeedsReview', { merchantName: 'Willys' }),
          row('d', 'NeedsReview', { merchantName: 'Dressmann AB(329)' }),
        ],
      );
      fixture.detectChanges();

      expect(host(fixture).textContent).toContain('Willys');
    });

    it('says so when nothing matches', async () => {
      const fixture = await render([row('a', 'NeedsReview')]);
      vi.useFakeTimers();

      type(fixture, 'zzz');
      answerList((params) => params.get('q') === 'zzz', []);
      await fixture.whenStable();
      fixture.detectChanges();

      expect(host(fixture).textContent).toContain('Inga träffar');
      expect(host(fixture).textContent).toContain('Inget kvitto matchar "zzz".');
    });

    it('clears the search when a shop filter arrives in the URL', async () => {
      const fixture = await render([row('a', 'NeedsReview', { merchantName: 'Willys' })]);
      vi.useFakeTimers();

      type(fixture, 'dress');
      answerList((params) => params.get('q') === 'dress', []);

      vi.useRealTimers();
      await TestBed.inject(Router).navigateByUrl('/receipts?merchant=m-dressmann');
      fixture.detectChanges();
      answerList(
        (params) => params.get('merchant') === 'm-dressmann' && !params.has('q'),
        [row('d', 'NeedsReview', { merchantName: 'Dressmann AB(329)' })],
      );
      await fixture.whenStable();
      fixture.detectChanges();

      const input = host(fixture).querySelector<HTMLInputElement>('input[type="search"]')!;
      expect(input.value).toBe('');
      expect(host(fixture).textContent).toContain('Visar: Dressmann AB(329)');
    });
  });
});
