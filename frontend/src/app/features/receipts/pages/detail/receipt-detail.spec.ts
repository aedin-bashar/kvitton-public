import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { POLL_EAGER_MS } from '../../../../core/polling/poll-while';
import { Receipt } from '../../data-access/receipts';
import { ReceiptDetail } from './receipt-detail';

const ID = '9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33';

let route: BehaviorSubject<ReturnType<typeof convertToParamMap>>;

function receipt(over: Partial<Receipt> = {}): Receipt {
  return {
    id: ID,
    status: 'Queued',
    waitingReason: null,
    failureReason: null,
    waitingSinceUtc: null,
    nextAutomaticRetryAtUtc: null,
    uploadedAtUtc: new Date(2026, 6, 27, 17, 42).toISOString(),
    updatedAtUtc: new Date(2026, 6, 27, 17, 43).toISOString(),
    confirmedAtUtc: null,
    currencyCode: null,
    merchant: null,
    transactionDate: null,
    transactionTime: null,
    subtotal: null,
    totalTax: null,
    tip: null,
    total: null,
    totalsCheck: { status: 'NotCheckable', expectedTotal: null, difference: null },
    items: [],
    duplicates: [],
    category: null,
    merchantId: null,
    ...over,
  };
}

function host(fixture: ComponentFixture<ReceiptDetail>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function text(fixture: ComponentFixture<ReceiptDetail>): string {
  return host(fixture).textContent ?? '';
}

describe('the receipt detail', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();

    URL.createObjectURL = () => 'blob:kvitton/image';
    URL.revokeObjectURL = () => undefined;

    route = new BehaviorSubject(convertToParamMap({ id: ID }));

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { paramMap: route.asObservable() } },
      ],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  function receiptRequest(id = ID): TestRequest {
    return http.expectOne(`/api/receipts/${id}`);
  }

  function imageRequest(id = ID): TestRequest {
    return http.expectOne(`/api/receipts/${id}/image`);
  }

  function jpeg(): Blob {
    return new Blob([new Uint8Array([0xff, 0xd8, 0xff])], { type: 'image/jpeg' });
  }

  it('shows the receipt date and local clock separately from upload time', async () => {
    const field = (value: string) => ({
      value,
      confidence: null,
      originalText: null,
      wasUserCorrected: false,
    });
    const fixture = await render(
      receipt({ transactionDate: field('2026-07-02'), transactionTime: field('11:53:00') }),
    );
    expect(text(fixture).replace(/\s+/g, ' ')).toContain('Köpdatum · 2 juli 2026 11:53');
    expect(text(fixture)).toContain('Fotad');
  });

  it('shows the recorded total even without item rows', async () => {
    const fixture = await render(
      receipt({
        currencyCode: 'SEK',
        total: { value: 549, confidence: null, originalText: null, wasUserCorrected: false },
      }),
    );
    expect(text(fixture)).toMatch(/Totalt\s*549,00\s*kr/);
  });

  it('shows the resolved merchant address when the API returns it', async () => {
    const fixture = await render(
      receipt({ merchantId: 'shop', merchantAddress: 'Testgatan 2, 123 45 Teststad' }),
    );
    expect(host(fixture).querySelector('a[href*=map]')?.getAttribute('href')).toBe(
      '/map/receipt/' + ID + '?merchant=shop',
    );
    expect(host(fixture).textContent).toContain('Testgatan 2, 123 45 Teststad');
  });

  it('offers another analysis for current confirmed receipts and prevents double clicks', async () => {
    const fixture = await render(
      receipt({
        status: 'Confirmed',
        reanalysis: {
          eligible: true,
          reasons: [],
          analysisRevision: 7,
          targetRevision: 7,
          analyzedAtUtc: '2026-12-25T10:00:00Z',
        },
      }),
    );
    expect(text(fixture)).toContain('Senast analyserat');
    const action = Array.from(host(fixture).querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Analysera igen'),
    )!;
    action.click();
    action.click();
    fixture.detectChanges();
    expect(action.disabled).toBe(true);
    const post = http.expectOne(`/api/receipts/${ID}/reanalyze`);
    expect(post.request.method).toBe('POST');
    fixture.destroy();
  });

  async function render(
    answer: Receipt = receipt(),
    image: Blob | null = jpeg(),
  ): Promise<ComponentFixture<ReceiptDetail>> {
    const fixture = TestBed.createComponent(ReceiptDetail);

    await fixture.whenStable();
    receiptRequest().flush(answer);
    await fixture.whenStable();

    if (image === null) {
      imageRequest().flush(null, { status: 404, statusText: 'Not Found' });
    } else {
      imageRequest().flush(image);
    }

    await fixture.whenStable();

    return fixture;
  }

  it('asks for the receipt in the URL, and then for its photograph', async () => {
    const fixture = TestBed.createComponent(ReceiptDetail);

    await fixture.whenStable();
    receiptRequest().flush(receipt());
    await fixture.whenStable();

    const image = imageRequest();

    expect(image.request.responseType).toBe('blob');

    image.flush(jpeg());
    await fixture.whenStable();

    expect(host(fixture).querySelector('img')?.getAttribute('src')).toBe('blob:kvitton/image');
  });

  it('shows the status as a labelled chip, with no retry beside it', async () => {
    const fixture = await render(
      receipt({
        status: 'WaitingForQuota',
        waitingReason: 'MonthlyFreeQuotaExhausted',
        waitingSinceUtc: new Date(2026, 6, 27, 17, 44).toISOString(),
        nextAutomaticRetryAtUtc: new Date(2026, 7, 1, 2, 15).toISOString(),
      }),
    );

    expect(host(fixture).querySelector('.chip-waiting')?.textContent).toContain(
      'Väntar på månadskvot',
    );
    expect(text(fixture)).not.toContain('Försök igen');
  });

  describe('the permanent waiting explanation', () => {
    function waitingAlert(fixture: ComponentFixture<ReceiptDetail>): HTMLElement | null {
      return host(fixture).querySelector<HTMLElement>('.alert-warn[role="status"]');
    }

    it('writes the dated sentence under the header when the receipt waits for the quota', async () => {
      const fixture = await render(
        receipt({
          status: 'WaitingForQuota',
          waitingReason: 'MonthlyFreeQuotaExhausted',
          nextAutomaticRetryAtUtc: new Date(2026, 7, 1, 2, 15).toISOString(),
        }),
      );

      const alert = waitingAlert(fixture);

      expect(alert?.textContent).toContain('Den fria månadskvoten');
      expect(alert?.textContent).toContain('1 augusti');
      expect(alert?.querySelector('button')).toBeNull();
      expect(alert?.querySelector('a')).toBeNull();
    });

    it('falls back to the undated sentence when no retry date is known', async () => {
      const fixture = await render(
        receipt({ status: 'WaitingForQuota', waitingReason: 'UserMonthlyCapReached' }),
      );

      const alert = waitingAlert(fixture);

      expect(alert?.textContent).toContain('Du har använt dina kvitton');
      expect(alert?.textContent).not.toContain('{date}');
    });

    it('is absent on every other status', async () => {
      const fixture = await render(receipt({ status: 'NeedsReview' }));

      expect(waitingAlert(fixture)).toBeNull();
    });

    it('speaks English when the language does', async () => {
      TestBed.inject(TranslationService).use('en');

      const fixture = await render(
        receipt({ status: 'WaitingForQuota', waitingReason: 'MonthlyFreeQuotaExhausted' }),
      );

      expect(waitingAlert(fixture)?.textContent).toContain('monthly');
    });
  });

  describe('the analysis hint (P18-53)', () => {
    async function hint(
      reasons: readonly string[],
      analysisRevision = 13,
      status = 'NeedsReview',
    ): Promise<HTMLElement | null> {
      const fixture = await render(
        receipt({
          status,
          reanalysis: {
            eligible: false,
            reasons,
            analysisRevision,
            targetRevision: 10,
            analyzedAtUtc: null,
          },
        }),
      );

      return host(fixture).querySelector<HTMLElement>('.alert-warn[role="status"]');
    }

    it('asks for a check when the analysis warned, and links to correction', async () => {
      const alert = await hint(['ProviderWarning']);

      expect(alert?.textContent).toContain('Kontrollera kvittot mot bilden');
      expect(alert?.querySelector('a')?.getAttribute('href')).toBe(`/receipts/${ID}/review`);
    });

    it('speaks English when the language does', async () => {
      TestBed.inject(TranslationService).use('en');

      expect((await hint(['ProviderWarning']))?.textContent).toContain('against the photo');
    });

    it('shows a missing total even from an older analysis', async () => {
      expect(await hint(['MissingTotal'], 10)).not.toBeNull();
    });

    it('stays away when nothing is wrong', async () => {
      expect(await hint([])).toBeNull();
    });

    it('ignores the broad provider warnings of older revisions', async () => {
      expect(await hint(['ProviderWarning'], 12)).toBeNull();
    });

    it('waits until the receipt has been read', async () => {
      expect(await hint(['MissingTotal'], 0, 'Failed')).toBeNull();
    });
  });

  it('lists only the instants this receipt has', async () => {
    const fixture = await render();

    expect(text(fixture)).toContain('Fotad');
    expect(text(fixture)).toContain('27 juli 2026 kl. 17:42');
    expect(text(fixture)).toContain('Senast ändrad');
    expect(text(fixture)).not.toContain('Väntar sedan');
    expect(text(fixture)).not.toContain('Granskat');
  });

  it('adds the waiting and confirmation rows when they are true', async () => {
    const fixture = await render(
      receipt({
        status: 'Confirmed',
        waitingSinceUtc: new Date(2026, 6, 27, 18, 0).toISOString(),
        nextAutomaticRetryAtUtc: new Date(2026, 7, 1, 2, 15).toISOString(),
        confirmedAtUtc: new Date(2026, 6, 28, 9, 0).toISOString(),
      }),
    );

    expect(text(fixture)).toContain('Väntar sedan');
    expect(text(fixture)).toContain('Nästa försök');
    expect(text(fixture)).toContain('Granskat');
  });

  it('shows prices and expands the complete item list without editing', async () => {
    const fixture = await render(
      receipt({
        status: 'NeedsReview',
        currencyCode: 'SEK',
        items: ['POTATIS', 'KAFFE', 'MJÖLK', 'BOMULLSPINNAR 300ST'].map((description, i) => ({
          id: String(i),
          description,
          quantity: null,
          unitPrice: null,
          totalPrice: 14.9,
          vatRate: null,
          productCode: null,
          confidence: null,
          sortOrder: i,
          wasUserCorrected: false,
        })),
      }),
    );
    expect(text(fixture)).toMatch(/14,90\s*kr/);
    expect(text(fixture)).not.toContain('Bomullspinnar');
    const toggle = Array.from(host(fixture).querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Visa alla 4 varor'),
    )!;
    toggle.click();
    await fixture.whenStable();
    expect(text(fixture)).toContain('Bomullspinnar 300 st');
  });

  it('claims no merchant, no amounts, no items and no map', async () => {
    const fixture = await render();

    expect(text(fixture)).toContain('Okänd butik');
    expect(text(fixture)).not.toContain('Delsumma');
    expect(text(fixture)).not.toContain('Totalt');
    expect(text(fixture)).not.toContain('Varor');
  });

  it('offers only the action it can carry out', async () => {
    const fixture = await render();

    expect(
      host(fixture).querySelector<HTMLAnchorElement>('a.btn-ghost')?.getAttribute('href'),
    ).toBe(`/receipts/${ID}/review`);
    expect(text(fixture)).toContain('Redigera');
    expect(text(fixture)).not.toContain('Exportera');
  });

  it('opens the photograph full screen, and closes it again', async () => {
    const fixture = await render();

    const open = host(fixture).querySelector<HTMLButtonElement>('[aria-label="Visa i helskärm"]');

    expect(open).not.toBeNull();
    expect(host(fixture).querySelector('[role="dialog"]')).toBeNull();

    open?.click();
    await fixture.whenStable();

    expect(host(fixture).querySelector('[role="dialog"]')).not.toBeNull();

    host(fixture).querySelector<HTMLButtonElement>('[aria-label="Stäng helskärmsläget"]')?.click();
    await fixture.whenStable();

    expect(host(fixture).querySelector('[role="dialog"]')).toBeNull();
  });

  it('draws the empty frame when there is no photograph', async () => {
    const fixture = await render(receipt(), null);

    expect(host(fixture).querySelector('img')).toBeNull();
    expect(host(fixture).querySelector('[aria-label="Visa i helskärm"]')).toBeNull();
    expect(text(fixture)).toContain('Okänd butik');
  });

  it('says the receipt does not exist, once, for all three reasons', async () => {
    const fixture = TestBed.createComponent(ReceiptDetail);

    await fixture.whenStable();
    receiptRequest().flush(
      { errorCode: 'receipt.not_found', traceId: 'a3f' },
      { status: 404, statusText: 'Not Found' },
    );
    await fixture.whenStable();

    expect(text(fixture)).toContain('Kvittot finns inte');
    expect(text(fixture)).not.toContain('a3f');
    expect(host(fixture).querySelector('a.btn-ghost')?.getAttribute('href')).toBe('/receipts');
  });

  it('says the request never arrived, and offers to ask again', async () => {
    const fixture = TestBed.createComponent(ReceiptDetail);

    await fixture.whenStable();
    receiptRequest().error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });
    await fixture.whenStable();

    expect(text(fixture)).toContain('Ingen kontakt med servern.');

    host(fixture).querySelector<HTMLButtonElement>('.btn-ghost')?.click();
    await fixture.whenStable();

    receiptRequest().flush(receipt());
    await fixture.whenStable();
    imageRequest().flush(jpeg());
    await fixture.whenStable();

    expect(text(fixture)).not.toContain('Ingen kontakt med servern.');
  });

  it('shows the trace id when nothing else explains the failure', async () => {
    const fixture = TestBed.createComponent(ReceiptDetail);

    await fixture.whenStable();
    receiptRequest().flush(
      { errorCode: 'internal.error', traceId: '114ab52761c645a5a8e1bb5a0e5d91a9' },
      { status: 500, statusText: 'Internal Server Error' },
    );
    await fixture.whenStable();

    expect(text(fixture)).toContain('Något gick fel.');
    expect(text(fixture)).toContain('114ab52761c645a5a8e1bb5a0e5d91a9');
  });

  it('fetches the other receipt when the URL changes under it', async () => {
    const fixture = await render();

    const other = '2b7c9d10-4e5f-4a1b-8c3d-6e7f8a9b0c1d';

    route.next(convertToParamMap({ id: other }));
    await fixture.whenStable();

    receiptRequest(other).flush(receipt({ id: other, status: 'Confirmed' }));
    await fixture.whenStable();
    imageRequest(other).flush(jpeg());
    await fixture.whenStable();

    expect(host(fixture).querySelector('.chip-saved')?.textContent).toContain('Sparat');
  });

  it('ignores the answer to a receipt it has navigated away from', async () => {
    const fixture = TestBed.createComponent(ReceiptDetail);

    await fixture.whenStable();

    const stale = receiptRequest();
    const other = '2b7c9d10-4e5f-4a1b-8c3d-6e7f8a9b0c1d';

    route.next(convertToParamMap({ id: other }));
    await fixture.whenStable();

    receiptRequest(other).flush(receipt({ id: other, status: 'Confirmed' }));
    stale.flush(receipt({ status: 'Failed', failureReason: 'UnreadableImage' }));

    await fixture.whenStable();
    imageRequest(other).flush(null, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();

    expect(host(fixture).querySelector('.chip-saved')?.textContent).toContain('Sparat');
    expect(text(fixture)).not.toContain('Bearbetning misslyckades');
  });

  describe('refreshing itself while the receipt is still moving', () => {
    beforeEach(() => {
      vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    });

    afterEach(() => vi.useRealTimers());

    async function tick(fixture: ComponentFixture<ReceiptDetail>): Promise<void> {
      vi.advanceTimersByTime(POLL_EAGER_MS);
      await fixture.whenStable();
    }

    it('asks again while it is being read, and the chip changes without a reload', async () => {
      const fixture = await render(receipt({ status: 'Processing' }));

      expect(text(fixture)).toContain('Läser kvittot');

      await tick(fixture);
      receiptRequest().flush(receipt({ status: 'NeedsReview' }));
      await fixture.whenStable();

      expect(host(fixture).querySelector('.chip-saved')?.textContent).toContain('Sparat');
      expect(text(fixture)).not.toContain('Läser kvittot');
    });

    it('follows a slow reanalysis to the end without a reload', async () => {
      const reanalysis = {
        eligible: true,
        reasons: [],
        analysisRevision: 13,
        targetRevision: 13,
        analyzedAtUtc: '2026-12-25T10:00:00Z',
      };
      const fixture = await render(receipt({ status: 'Confirmed', reanalysis }));

      Array.from(host(fixture).querySelectorAll('button'))
        .find((button) => button.textContent?.includes('Analysera igen'))!
        .click();
      http.expectOne(`/api/receipts/${ID}/reanalyze`).flush(null);
      await fixture.whenStable();
      receiptRequest().flush(receipt({ status: 'Queued', reanalysis }));
      await fixture.whenStable();
      imageRequest().flush(jpeg());
      await fixture.whenStable();

      expect(text(fixture)).toContain('Omanalys köad');

      // Four minutes, as when both the model and OCR read the receipt.
      for (let waited = 0; waited < 4 * 60_000; waited += POLL_EAGER_MS) {
        await tick(fixture);
        receiptRequest().flush(receipt({ status: 'Processing', reanalysis }));
        await fixture.whenStable();
      }

      await tick(fixture);
      receiptRequest().flush(receipt({ status: 'Confirmed', reanalysis }));
      await fixture.whenStable();

      expect(host(fixture).querySelector('.chip-saved')?.textContent).toContain('Sparat');
      expect(text(fixture)).not.toContain('Läser kvittot');
      expect(text(fixture)).not.toContain('Omanalys köad');
    });

    it('stops once the receipt has settled', async () => {
      const fixture = await render(receipt({ status: 'Queued' }));

      await tick(fixture);
      receiptRequest().flush(receipt({ status: 'Confirmed' }));
      await fixture.whenStable();

      await tick(fixture);
      await tick(fixture);

      http.expectNone(`/api/receipts/${ID}`);
    });

    it('leaves a receipt waiting for the quota alone', async () => {
      const fixture = await render(
        receipt({ status: 'WaitingForQuota', waitingReason: 'MonthlyFreeQuotaExhausted' }),
      );

      await tick(fixture);
      await tick(fixture);

      http.expectNone(`/api/receipts/${ID}`);
    });

    it('never asks for the photograph again', async () => {
      const fixture = await render(receipt({ status: 'Processing' }));

      await tick(fixture);
      receiptRequest().flush(receipt({ status: 'NeedsReview' }));
      await fixture.whenStable();

      http.expectNone(`/api/receipts/${ID}/image`);
      expect(host(fixture).querySelector('img')?.getAttribute('src')).toBe('blob:kvitton/image');
    });

    it('announces the change politely', async () => {
      const fixture = TestBed.createComponent(ReceiptDetail);

      await fixture.whenStable();

      const region = host(fixture).querySelector('[aria-live="polite"]');

      expect(region).not.toBeNull();
      expect(region?.querySelector('app-receipt-status-chip')).toBeNull();

      receiptRequest().flush(receipt({ status: 'Processing' }));
      await fixture.whenStable();
      imageRequest().flush(null, { status: 404, statusText: 'Not Found' });
      await fixture.whenStable();

      await tick(fixture);
      receiptRequest().flush(receipt({ status: 'NeedsReview' }));
      await fixture.whenStable();

      expect(
        host(fixture).querySelector('[aria-live="polite"]')?.textContent?.replace(/\s+/g, ' '),
      ).toContain('Sparat');
    });

    it('says nothing when a poll fails, and tries again', async () => {
      const fixture = await render(receipt({ status: 'Processing' }));

      await tick(fixture);
      receiptRequest().error(new ProgressEvent('error'), {
        status: 0,
        statusText: 'Unknown Error',
      });
      await fixture.whenStable();

      expect(text(fixture)).not.toContain('Ingen kontakt med servern.');
      expect(text(fixture)).not.toContain('Hämtar kvittot…');
      expect(text(fixture)).toContain('Läser kvittot');

      await tick(fixture);
      receiptRequest().flush(receipt({ status: 'NeedsReview' }));
      await fixture.whenStable();

      expect(text(fixture)).toContain('Sparat');
    });

    it('does not replace the receipt with the missing screen on a polled 404', async () => {
      const fixture = await render(receipt({ status: 'Processing' }));

      await tick(fixture);
      receiptRequest().flush(
        { errorCode: 'receipt.not_found' },
        { status: 404, statusText: 'Not Found' },
      );
      await fixture.whenStable();

      expect(text(fixture)).not.toContain('Kvittot finns inte');
      expect(text(fixture)).toContain('Läser kvittot');

      await tick(fixture);
      receiptRequest().flush(receipt({ status: 'Failed', failureReason: 'ProviderError' }));
      await fixture.whenStable();
    });
  });

  it('speaks English when the language does', async () => {
    TestBed.inject(TranslationService).use('en');

    const fixture = await render();

    expect(text(fixture)).toContain('Unknown shop');
    expect(text(fixture)).toContain('Photographed');
    expect(text(fixture)).toContain('July 27, 2026 at 05:42 PM');
    expect(host(fixture).querySelector('[aria-label="View full screen"]')).not.toBeNull();
  });

  describe('the category (P6-11)', () => {
    const LIVSMEDEL = '184c5d3e-4a46-4d6e-a2bf-a9fc3848cf06';
    const DRIVMEDEL = 'aaaaaaaa-0000-0000-0000-000000000003';

    const category = {
      id: LIVSMEDEL,
      key: 'livsmedel',
      nameSv: 'Livsmedel',
      nameEn: 'Groceries',
      iconName: 'shopping-cart',
      colorHex: '#0d9488',
    };

    const categoryList = [
      category,
      {
        id: DRIVMEDEL,
        key: 'drivmedel',
        nameSv: 'Drivmedel',
        nameEn: 'Fuel',
        iconName: 'fuel',
        colorHex: '#f59e0b',
      },
    ];

    function changeButton(fixture: ComponentFixture<ReceiptDetail>): HTMLButtonElement | null {
      return (
        Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).find(
          (button) => button.textContent?.trim() === 'Ändra',
        ) ?? null
      );
    }

    it('is not shown while the receipt is still on its way through the pipeline', async () => {
      const fixture = await render(receipt({ status: 'Queued', category }));

      expect(text(fixture)).not.toContain('Livsmedel');
      expect(changeButton(fixture)).toBeNull();
    });

    it('shows the category and an Ändra affordance for a receipt in review', async () => {
      const fixture = await render(receipt({ status: 'NeedsReview', category }));

      expect(text(fixture)).toContain('Livsmedel');
      expect(changeButton(fixture)).not.toBeNull();
    });

    it('shows it for a confirmed receipt too, and re-files without re-fetching the image', async () => {
      const fixture = await render(receipt({ status: 'Confirmed', category }));

      changeButton(fixture)!.click();
      await fixture.whenStable();
      http.expectOne('/api/categories').flush(categoryList);
      await fixture.whenStable();

      Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('[role="dialog"] button'))
        .find((button) => button.textContent?.trim() === 'Drivmedel')!
        .click();
      await fixture.whenStable();

      const request = http.expectOne(`/api/receipts/${ID}/category`);
      expect(request.request.method).toBe('PUT');
      expect(request.request.body).toEqual({ categoryId: DRIVMEDEL });

      request.flush({ ruleLearned: false });
      await fixture.whenStable();

      receiptRequest().flush(
        receipt({
          status: 'Confirmed',
          category: { ...category, id: DRIVMEDEL, nameSv: 'Drivmedel', nameEn: 'Fuel' },
        }),
      );
      http.expectNone(`/api/receipts/${ID}/image`);
      await fixture.whenStable();

      expect(text(fixture)).toContain('Drivmedel');
    });

    const drivmedel = { ...category, id: DRIVMEDEL, nameSv: 'Drivmedel', nameEn: 'Fuel' };
    const shop = {
      value: 'ICA Maxi',
      confidence: 0.9,
      originalText: 'ICA MAXI',
      wasUserCorrected: false,
    };

    async function reFile(
      fixture: ComponentFixture<ReceiptDetail>,
      ruleLearned: boolean,
    ): Promise<void> {
      changeButton(fixture)!.click();
      await fixture.whenStable();
      http.expectOne('/api/categories').flush(categoryList);
      await fixture.whenStable();

      Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('[role="dialog"] button'))
        .find((button) => button.textContent?.trim() === 'Drivmedel')!
        .click();
      await fixture.whenStable();

      http.expectOne(`/api/receipts/${ID}/category`).flush({ ruleLearned });
      await fixture.whenStable();
      receiptRequest().flush(receipt({ status: 'Confirmed', merchant: shop, category: drivmedel }));
      await fixture.whenStable();
    }

    function buttonWithText(
      fixture: ComponentFixture<ReceiptDetail>,
      label: string,
    ): HTMLButtonElement | null {
      return (
        Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).find(
          (button) => button.textContent?.trim() === label,
        ) ?? null
      );
    }

    it("announces a learned rule with spec §12's toast and an undo", async () => {
      const fixture = await render(receipt({ status: 'Confirmed', merchant: shop, category }));

      await reFile(fixture, true);

      expect(text(fixture)).toContain('ICA Maxi läggs hädanefter under Drivmedel.');

      buttonWithText(fixture, 'Ångra')!.click();
      await fixture.whenStable();

      const undo = http.expectOne(`/api/receipts/${ID}/category`);
      expect(undo.request.body).toEqual({ categoryId: LIVSMEDEL });
      undo.flush({ ruleLearned: true });
      await fixture.whenStable();
      receiptRequest().flush(receipt({ status: 'Confirmed', merchant: shop, category }));
      await fixture.whenStable();

      expect(text(fixture)).not.toContain('hädanefter');
    });

    it('raises no toast when no rule was learned', async () => {
      const fixture = await render(receipt({ status: 'Confirmed', merchant: shop, category }));

      await reFile(fixture, false);

      expect(text(fixture)).not.toContain('hädanefter');
    });
  });
});
