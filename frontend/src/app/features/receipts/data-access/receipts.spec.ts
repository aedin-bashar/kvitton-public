import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { RECEIPT_PAGE_SIZE, ReceiptListPage, Receipts } from './receipts';

const page: ReceiptListPage = {
  items: [
    {
      id: '9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33',
      status: 'Queued',
      waitingReason: null,
      failureReason: null,
      nextAutomaticRetryAtUtc: null,
      uploadedAtUtc: '2026-07-28T09:12:00+00:00',
      merchantName: null,
      totalAmount: null,
      currencyCode: null,
    },
  ],
  page: 1,
  pageSize: RECEIPT_PAGE_SIZE,
  totalCount: 1,
};

describe('Receipts', () => {
  let receipts: Receipts;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    receipts = TestBed.inject(Receipts);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for a page, in an order, at the size the endpoint defaults to', () => {
    const answers: ReceiptListPage[] = [];

    receipts
      .list({ status: null, category: null, order: 'newest', page: 2 })
      .subscribe((answer) => answers.push(answer));

    const request = http.expectOne((candidate) => candidate.url === '/api/receipts');

    expect(request.request.method).toBe('GET');
    expect(request.request.params.get('order')).toBe('newest');
    expect(request.request.params.get('page')).toBe('2');
    expect(request.request.params.get('pageSize')).toBe(String(RECEIPT_PAGE_SIZE));

    request.flush(page);

    expect(answers).toEqual([page]);
  });

  it('omits the status when nothing is filtered, and sends its name when something is', () => {
    receipts.list({ status: null, category: null, order: 'oldest', page: 1 }).subscribe();

    const unfiltered = http.expectOne((candidate) => candidate.url === '/api/receipts');

    expect(unfiltered.request.params.has('status')).toBe(false);
    unfiltered.flush(page);

    receipts
      .list({ status: 'WaitingForQuota', category: null, order: 'oldest', page: 1 })
      .subscribe();

    const filtered = http.expectOne((candidate) => candidate.url === '/api/receipts');

    expect(filtered.request.params.get('status')).toBe('WaitingForQuota');
    filtered.flush(page);
  });

  it('omits the category when nothing is filtered, and sends the raw value when something is', () => {
    receipts.list({ status: null, category: null, order: 'newest', page: 1 }).subscribe();

    const unfiltered = http.expectOne((candidate) => candidate.url === '/api/receipts');

    expect(unfiltered.request.params.has('category')).toBe(false);
    unfiltered.flush(page);

    receipts.list({ status: null, category: 'none', order: 'newest', page: 1 }).subscribe();

    const uncategorised = http.expectOne((candidate) => candidate.url === '/api/receipts');

    expect(uncategorised.request.params.get('category')).toBe('none');
    uncategorised.flush(page);

    receipts
      .list({
        status: null,
        category: 'c0000000-0000-0000-0000-000000000001',
        order: 'newest',
        page: 1,
      })
      .subscribe();

    const byId = http.expectOne((candidate) => candidate.url === '/api/receipts');

    expect(byId.request.params.get('category')).toBe('c0000000-0000-0000-0000-000000000001');
    byId.flush(page);
  });

  it('fetches a thumbnail as bytes', () => {
    const answers: Blob[] = [];

    receipts.thumbnail(page.items[0].id).subscribe((blob) => answers.push(blob));

    const request = http.expectOne(`/api/receipts/${page.items[0].id}/thumbnail`);

    expect(request.request.method).toBe('GET');
    expect(request.request.responseType).toBe('blob');

    request.flush(new Blob([new Uint8Array(64)], { type: 'image/jpeg' }));

    expect(answers[0].size).toBe(64);
  });

  it('puts a category correction with the id in the body and reads whether a rule was learned', () => {
    let learned: boolean | null = null;

    receipts
      .correctCategory(
        '9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33',
        'c0000000-0000-0000-0000-000000000001',
      )
      .subscribe((result) => (learned = result.ruleLearned));

    const request = http.expectOne('/api/receipts/9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33/category');

    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({
      categoryId: 'c0000000-0000-0000-0000-000000000001',
    });

    request.flush({ ruleLearned: true });

    expect(learned).toBe(true);
  });

  it('posts a duplicate resolution and expects no body back', () => {
    let completed = false;

    receipts
      .resolveDuplicate('9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33', {
        matchedReceiptId: 'a1a1a1a1-1111-1111-1111-111111111111',
        resolution: 'KeptBoth',
      })
      .subscribe(() => (completed = true));

    const request = http.expectOne(
      '/api/receipts/9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33/duplicate-resolution',
    );

    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({
      matchedReceiptId: 'a1a1a1a1-1111-1111-1111-111111111111',
      resolution: 'KeptBoth',
    });

    request.flush(null, { status: 204, statusText: 'No Content' });

    expect(completed).toBe(true);
  });
});
