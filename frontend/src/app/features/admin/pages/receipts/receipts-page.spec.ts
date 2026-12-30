import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AdminReceiptListPage, AdminReceiptSummary } from '../../data-access/admin-receipts';
import { ReceiptsPage } from './receipts-page';

function receipt(over: Partial<AdminReceiptSummary> = {}): AdminReceiptSummary {
  return {
    id: 'c8d39999-0000-0000-0000-000000000022',
    userId: 'u-1',
    email: 'maja.holm@example.se',
    status: 'Failed',
    waitingReason: null,
    failureReason: 'UnreadableImage',
    nextAutomaticRetryAtUtc: null,
    lastProcessingAttemptAtUtc: '2026-07-24T10:00:00Z',
    processingAttemptCount: 3,
    merchantName: null,
    totalAmount: null,
    currencyCode: null,
    transactionDate: null,
    uploadedAtUtc: '2026-07-24T09:00:00Z',
    updatedAtUtc: '2026-07-24T10:00:00Z',
    ...over,
  };
}

describe('the admin receipt operations view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function flush(page: AdminReceiptListPage): void {
    http.expectOne((req) => req.url === '/api/admin/receipts').flush(page);
  }

  async function render(page: AdminReceiptListPage): Promise<ComponentFixture<ReceiptsPage>> {
    const fixture = TestBed.createComponent(ReceiptsPage);
    fixture.detectChanges();
    flush(page);
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<ReceiptsPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('a Failed receipt shows a working requeue button', async () => {
    const fixture = await render({ receipts: [receipt()], page: 1, pageSize: 20, totalCount: 1 });

    const button = fixture.nativeElement.querySelector('button.text-brand') as HTMLButtonElement;
    expect(button.textContent?.trim()).toBe('Köa om');

    button.click();

    const req = http.expectOne(
      (r) => r.url === '/api/admin/receipts/c8d39999-0000-0000-0000-000000000022/requeue',
    );
    expect(req.request.method).toBe('POST');
    req.flush(null);

    flush({ receipts: [receipt()], page: 1, pageSize: 20, totalCount: 1 });
  });

  it('a Processing receipt gets no requeue button — the spec, not the mockup sample, wins', async () => {
    const fixture = await render({
      receipts: [receipt({ status: 'Processing', failureReason: null })],
      page: 1,
      pageSize: 20,
      totalCount: 1,
    });

    expect(fixture.nativeElement.querySelector('button.text-brand')).toBeNull();
  });

  it('a WaitingForQuota receipt is labelled automatic rather than given a button', async () => {
    const fixture = await render({
      receipts: [
        receipt({
          status: 'WaitingForQuota',
          failureReason: null,
          waitingReason: 'MonthlyFreeQuotaExhausted',
        }),
      ],
      page: 1,
      pageSize: 20,
      totalCount: 1,
    });

    expect(text(fixture)).toContain('Automatisk');
  });

  it('clicking a status filter re-asks with that status', async () => {
    const fixture = await render({ receipts: [], page: 1, pageSize: 20, totalCount: 0 });

    const failedChip = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.trim() === 'Misslyckade',
    ) as HTMLButtonElement;
    failedChip.click();

    http
      .expectOne(
        (req) => req.url === '/api/admin/receipts' && req.params.get('status') === 'Failed',
      )
      .flush({ receipts: [], page: 1, pageSize: 20, totalCount: 0 });
  });
});
