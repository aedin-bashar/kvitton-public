import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import type { MockInstance } from 'vitest';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { Receipt } from '../../data-access/receipts';
import { ReceiptDuplicate } from './receipt-duplicate';

const COPY_ID = '9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33';
const ORIGINAL_ID = 'c3c3c3c3-3333-3333-3333-333333333333';

let route: BehaviorSubject<ReturnType<typeof convertToParamMap>>;

function receipt(id: string, over: Partial<Receipt> = {}): Receipt {
  return {
    id,
    status: 'NeedsReview',
    waitingReason: null,
    failureReason: null,
    waitingSinceUtc: null,
    nextAutomaticRetryAtUtc: null,
    uploadedAtUtc: new Date(2026, 6, 27, 17, 42).toISOString(),
    updatedAtUtc: new Date(2026, 6, 27, 17, 43).toISOString(),
    confirmedAtUtc: null,
    currencyCode: 'SEK',
    merchant: {
      value: 'ICA Maxi Lindhagen',
      confidence: 0.98,
      originalText: null,
      wasUserCorrected: false,
    },
    transactionDate: {
      value: '2026-07-27',
      confidence: 0.98,
      originalText: null,
      wasUserCorrected: false,
    },
    transactionTime: {
      value: '17:42:00',
      confidence: 0.95,
      originalText: null,
      wasUserCorrected: false,
    },
    subtotal: { value: 594, confidence: 0.97, originalText: null, wasUserCorrected: false },
    totalTax: { value: 148.5, confidence: 0.97, originalText: null, wasUserCorrected: false },
    tip: null,
    total: { value: 742.5, confidence: 0.99, originalText: null, wasUserCorrected: false },
    totalsCheck: { status: 'Consistent', expectedTotal: 742.5, difference: 0 },
    items: [
      {
        id: 'a1a1a1a1-1111-1111-1111-111111111111',
        description: 'Arla Mellanmjölk 1,5 l',
        quantity: 1,
        unitPrice: 18.9,
        totalPrice: 18.9,
        vatRate: 12,
        productCode: null,
        confidence: 0.9,
        sortOrder: 0,
        wasUserCorrected: false,
      },
    ],
    duplicates: [],
    category: null,
    merchantId: null,
    ...over,
  };
}

function copyReceipt(over: Partial<Receipt> = {}): Receipt {
  return receipt(COPY_ID, {
    duplicates: [
      {
        matchedReceiptId: ORIGINAL_ID,
        matchKind: 'Fuzzy',
        score: 0.9,
        detectedAtUtc: new Date(2026, 6, 27, 18).toISOString(),
        resolution: 'Pending',
        resolvedAtUtc: null,
      },
    ],
    ...over,
  });
}

function host(fixture: ComponentFixture<ReceiptDuplicate>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function text(fixture: ComponentFixture<ReceiptDuplicate>): string {
  return host(fixture).textContent ?? '';
}

describe('the duplicate comparison screen', () => {
  let http: HttpTestingController;
  let navigate: MockInstance<Router['navigate']>;

  beforeEach(() => {
    localStorage.clear();

    URL.createObjectURL = () => 'blob:kvitton/image';
    URL.revokeObjectURL = () => undefined;

    route = new BehaviorSubject(convertToParamMap({ id: COPY_ID }));

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { paramMap: route.asObservable() } },
      ],
    });

    http = TestBed.inject(HttpTestingController);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  function jpeg(): Blob {
    return new Blob([new Uint8Array([0xff, 0xd8, 0xff])], { type: 'image/jpeg' });
  }

  async function render(
    copy: Receipt = copyReceipt(),
    original: Receipt = receipt(ORIGINAL_ID, { status: 'Confirmed' }),
  ): Promise<ComponentFixture<ReceiptDuplicate>> {
    const fixture = TestBed.createComponent(ReceiptDuplicate);

    await fixture.whenStable();
    http.expectOne(`/api/receipts/${COPY_ID}`).flush(copy);
    await fixture.whenStable();

    if (copy.duplicates.some((duplicate) => duplicate.resolution === 'Pending')) {
      http.expectOne(`/api/receipts/${COPY_ID}/thumbnail`).flush(jpeg());
      await fixture.whenStable();
      http.expectOne(`/api/receipts/${ORIGINAL_ID}`).flush(original);
      await fixture.whenStable();
      http.expectOne(`/api/receipts/${ORIGINAL_ID}/thumbnail`).flush(jpeg());
      await fixture.whenStable();
    }

    return fixture;
  }

  it('fetches the copy, then the matched receipt and both thumbnails', async () => {
    const fixture = await render();

    const images = Array.from(host(fixture).querySelectorAll('img'));
    expect(images).toHaveLength(2);
  });

  it('draws both cards — the matched receipt on the left, the route’s own receipt on the right', async () => {
    const fixture = await render();

    expect(text(fixture)).toContain('742,50');
    expect(text(fixture)).toContain('27 juli');
    expect(text(fixture)).toContain('17:42 · 1 varor');
    expect(text(fixture)).toContain('Sparat');
    expect(text(fixture)).toContain('Sparat');
  });

  it('names the shared merchant in the warning', async () => {
    const fixture = await render();

    expect(text(fixture)).toContain('Två kvitton från ICA Maxi Lindhagen');
  });

  it('marks identical fields, and shows both values for the one that differs', async () => {
    const fixture = await render(
      copyReceipt(),
      receipt(ORIGINAL_ID, {
        transactionDate: {
          value: '2026-07-26',
          confidence: 0.98,
          originalText: null,
          wasUserCorrected: false,
        },
      }),
    );

    expect(text(fixture)).toContain('26 juli / 27 juli');

    const rows = Array.from(host(fixture).querySelectorAll('.text-xs.text-muted')).map((row) =>
      row.nextElementSibling?.textContent?.trim(),
    );
    expect(rows).toContain('Identisk');
  });

  it('sends "KeptBoth" and returns to the review screen when "Behåll båda" is pressed', async () => {
    const fixture = await render();

    Array.from(host(fixture).querySelectorAll('button'))
      .find((button) => button.textContent?.trim() === 'Behåll båda')!
      .click();

    const request = http.expectOne(`/api/receipts/${COPY_ID}/duplicate-resolution`);
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({
      matchedReceiptId: ORIGINAL_ID,
      resolution: 'KeptBoth',
    });

    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith(['/receipts', COPY_ID, 'review']);
  });

  it('does not draw "Radera det nya" — DELETE /api/receipts/{id} does not exist yet', async () => {
    const fixture = await render();

    expect(text(fixture)).not.toContain('Radera det nya');
  });

  it('says there is nothing to compare when the copy carries no Pending flag', async () => {
    const fixture = await render(copyReceipt({ duplicates: [] }));

    expect(text(fixture)).toContain('Ingen dubblett att granska');
  });

  it('says the receipt does not exist', async () => {
    const fixture = TestBed.createComponent(ReceiptDuplicate);

    await fixture.whenStable();
    http
      .expectOne(`/api/receipts/${COPY_ID}`)
      .flush({ errorCode: 'receipt.not_found' }, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();

    expect(text(fixture)).toContain('Kvittot finns inte');
  });

  it('speaks English when the language does', async () => {
    TestBed.inject(TranslationService).use('en');

    const fixture = await render();

    expect(text(fixture)).toContain('Possible duplicate');
    expect(text(fixture)).toContain('Keep both');
  });
});
