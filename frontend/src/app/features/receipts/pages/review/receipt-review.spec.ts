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
import { Receipt } from '../../data-access/receipts';
import { ReceiptReview } from './receipt-review';

const ID = '9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33';

let route: BehaviorSubject<ReturnType<typeof convertToParamMap>>;

function receipt(over: Partial<Receipt> = {}): Receipt {
  return {
    id: ID,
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
      confidence: 0.62,
      originalText: 'ICA MAXI',
      wasUserCorrected: false,
    },
    transactionDate: {
      value: '2026-07-27',
      confidence: 0.98,
      originalText: '2026-07-27',
      wasUserCorrected: false,
    },
    transactionTime: {
      value: '17:42:00',
      confidence: 0.95,
      originalText: '17:42',
      wasUserCorrected: false,
    },
    subtotal: { value: 594, confidence: 0.97, originalText: '594,00', wasUserCorrected: false },
    totalTax: { value: 148.5, confidence: 0.71, originalText: '148,50', wasUserCorrected: false },
    tip: null,
    total: { value: 742.5, confidence: 0.99, originalText: '742,50', wasUserCorrected: false },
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

function host(fixture: ComponentFixture<ReceiptReview>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function text(fixture: ComponentFixture<ReceiptReview>): string {
  return host(fixture).textContent ?? '';
}

describe('the receipt review screen', () => {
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

  it('shows the resolved merchant address when the API returns it', async () => {
    const fixture = await render(receipt({ merchantAddress: 'Testgatan 2, 123 45 Teststad' }));
    expect(host(fixture).textContent).toContain('Testgatan 2, 123 45 Teststad');
  });

  async function render(answer: Receipt = receipt()): Promise<ComponentFixture<ReceiptReview>> {
    const fixture = TestBed.createComponent(ReceiptReview);

    await fixture.whenStable();
    receiptRequest().flush(answer);
    await fixture.whenStable();
    imageRequest().flush(jpeg());
    await fixture.whenStable();

    return fixture;
  }

  function input(fixture: ComponentFixture<ReceiptReview>, id: string): HTMLInputElement | null {
    return host(fixture).querySelector<HTMLInputElement>(`#${id}`);
  }

  function secondItem() {
    return {
      id: 'b2b2b2b2-2222-2222-2222-222222222222',
      description: 'Kaffe Zoégas 450 g',
      quantity: 1,
      unitPrice: 79,
      totalPrice: 79,
      vatRate: 12,
      productCode: null,
      confidence: 0.92,
      sortOrder: 1,
      wasUserCorrected: false,
    };
  }

  function inputsLabelled(
    fixture: ComponentFixture<ReceiptReview>,
    label: string,
  ): HTMLInputElement[] {
    return Array.from(
      host(fixture).querySelectorAll<HTMLInputElement>(`input[aria-label="${label}"]`),
    );
  }

  function buttonsLabelled(
    fixture: ComponentFixture<ReceiptReview>,
    label: string,
  ): HTMLButtonElement[] {
    return Array.from(
      host(fixture).querySelectorAll<HTMLButtonElement>(`button[aria-label="${label}"]`),
    );
  }

  function addItemButton(fixture: ComponentFixture<ReceiptReview>): HTMLButtonElement {
    const button = Array.from(host(fixture).querySelectorAll('button')).find(
      (candidate) => candidate.textContent?.trim() === '+ Lägg till rad',
    );

    if (button === undefined) {
      throw new Error('"+ Lägg till rad" is not on screen.');
    }

    return button;
  }

  function buttonWithText(
    fixture: ComponentFixture<ReceiptReview>,
    label: string,
  ): HTMLButtonElement | null {
    return (
      Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).find(
        (candidate) => candidate.textContent?.trim() === label,
      ) ?? null
    );
  }

  function readyReceipt(over: Partial<Receipt> = {}): Receipt {
    return receipt({
      merchant: {
        value: 'ICA Maxi Lindhagen',
        confidence: 0.95,
        originalText: null,
        wasUserCorrected: false,
      },
      totalTax: { value: 148.5, confidence: 0.96, originalText: null, wasUserCorrected: false },
      ...over,
    });
  }

  function type(input: HTMLInputElement, value: string): void {
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  it('fetches the receipt in the URL, and then its photograph', async () => {
    const fixture = await render();

    expect(host(fixture).querySelector('img')?.getAttribute('src')).toBe('blob:kvitton/image');
  });

  it('fills the form from what was read off the receipt', async () => {
    const fixture = await render();

    expect(input(fixture, 'merchant')?.value).toBe('ICA Maxi Lindhagen');
    expect(input(fixture, 'transactionDate')?.value).toBe('2026-07-27');
    expect(input(fixture, 'transactionTime')?.value).toBe('17:42:00');
    expect(input(fixture, 'currencyCode')?.value).toBe('SEK');
    expect(input(fixture, 'subtotal')?.value).toBe('594');
    expect(input(fixture, 'totalTax')?.value).toBe('148.5');
    expect(input(fixture, 'tip')?.value).toBe('');
    expect(input(fixture, 'total')?.value).toBe('742.5');
  });

  it('leaves a field the receipt does not have empty', async () => {
    const fixture = await render(receipt({ merchant: null, currencyCode: null }));

    expect(input(fixture, 'merchant')?.value).toBe('');
    expect(input(fixture, 'currencyCode')?.value).toBe('');
  });

  it('shows a line it read as plain text, not an input', async () => {
    const fixture = await render();

    expect(text(fixture)).toContain('Arla Mellanmjölk 1,5 l');
    expect(inputsLabelled(fixture, 'Vara')).toHaveLength(0);
  });

  it('says so when there are no lines', async () => {
    const fixture = await render(receipt({ items: [] }));

    expect(text(fixture)).toContain('Inga varor lästes av från kvittot.');
  });

  it('sends the whole receipt back on save, lines included', async () => {
    const fixture = await render();

    input(fixture, 'merchant')!.value = 'ICA Maxi';
    input(fixture, 'merchant')!.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    host(fixture).querySelector('form')!.dispatchEvent(new Event('submit'));

    const request = http.expectOne(`/api/receipts/${ID}/extracted-data`);

    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({
      merchant: 'ICA Maxi',
      transactionDate: '2026-07-27',
      transactionTime: '17:42:00',
      currencyCode: 'SEK',
      subtotal: 594,
      totalTax: 148.5,
      tip: null,
      total: 742.5,
      items: [
        {
          id: 'a1a1a1a1-1111-1111-1111-111111111111',
          description: 'Arla Mellanmjölk 1,5 l',
          quantity: 1,
          unitPrice: 18.9,
          totalPrice: 18.9,
          vatRate: 12,
          productCode: null,
        },
      ],
    });

    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    receiptRequest().flush(
      receipt({
        merchant: {
          value: 'ICA Maxi',
          confidence: null,
          originalText: null,
          wasUserCorrected: true,
        },
      }),
    );
    await fixture.whenStable();

    expect(text(fixture)).toContain('Ändringarna sparades och Insikter uppdaterades.');
    http.expectNone(`/api/receipts/${ID}/image`);
  });

  it('refuses to save an amount with no currency, before asking the server', async () => {
    const fixture = await render(receipt({ currencyCode: null }));

    host(fixture).querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    http.expectNone(`/api/receipts/${ID}/extracted-data`);
    expect(text(fixture)).toContain('Ange en valuta för beloppen.');
  });

  it('tells the user to reload when a save finds the receipt has moved on', async () => {
    const fixture = await render();

    host(fixture).querySelector('form')!.dispatchEvent(new Event('submit'));

    http
      .expectOne(`/api/receipts/${ID}/extracted-data`)
      .flush({ errorCode: 'receipt.invalid_state' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(text(fixture)).toContain('Kvittot har ändrats sedan det hämtades. Hämta det igen.');
  });

  it('says the receipt does not exist', async () => {
    const fixture = TestBed.createComponent(ReceiptReview);

    await fixture.whenStable();
    receiptRequest().flush(
      { errorCode: 'receipt.not_found' },
      { status: 404, statusText: 'Not Found' },
    );
    await fixture.whenStable();

    expect(text(fixture)).toContain('Kvittot finns inte');
  });

  it('points "‹ Tillbaka" at the receipt this screen is reviewing', async () => {
    const fixture = await render();

    expect(
      host(fixture).querySelector<HTMLAnchorElement>('a.text-brand')?.getAttribute('href'),
    ).toBe(`/receipts/${ID}`);
  });

  it('speaks English when the language does', async () => {
    TestBed.inject(TranslationService).use('en');

    const fixture = await render();

    expect(text(fixture)).toContain('Edit receipt');
    expect(text(fixture)).toContain('Merchant');
  });

  describe('low-confidence highlighting', () => {
    function fieldOf(fixture: ComponentFixture<ReceiptReview>, id: string): HTMLElement | null {
      return input(fixture, id)?.closest('.field') ?? null;
    }

    it('marks a field below 0.90 confidence with .field-warn and its percentage', async () => {
      const fixture = await render();

      expect(fieldOf(fixture, 'merchant')?.classList.contains('field-warn')).toBe(true);
      expect(fieldOf(fixture, 'merchant')?.textContent).toContain('62 %');
      expect(fieldOf(fixture, 'totalTax')?.classList.contains('field-warn')).toBe(true);
      expect(fieldOf(fixture, 'totalTax')?.textContent).toContain('71 %');
    });

    it('leaves a field at or above 0.90 confidence plain, with no percentage shown', async () => {
      const fixture = await render();

      expect(fieldOf(fixture, 'total')?.classList.contains('field-warn')).toBe(false);
      expect(fieldOf(fixture, 'total')?.textContent).not.toContain('%');
    });

    it('treats exactly 0.90 as not low', async () => {
      const fixture = await render(
        receipt({
          subtotal: { value: 594, confidence: 0.9, originalText: null, wasUserCorrected: false },
        }),
      );

      expect(fieldOf(fixture, 'subtotal')?.classList.contains('field-warn')).toBe(false);
    });

    it('never highlights a field with no confidence — entered by a person, or never read', async () => {
      const fixture = await render(
        receipt({
          tip: { value: 10, confidence: null, originalText: null, wasUserCorrected: true },
        }),
      );

      expect(fieldOf(fixture, 'tip')?.classList.contains('field-warn')).toBe(false);
      expect(fieldOf(fixture, 'tip')?.textContent).not.toContain('%');
    });

    it('orders the fields worst confidence first, unknown confidence last', async () => {
      const fixture = await render();
      const ids = Array.from(host(fixture).querySelectorAll('.field input')).map(
        (element) => (element as HTMLInputElement).id,
      );

      expect(ids).toEqual([
        'merchant',
        'totalTax',
        'transactionTime',
        'subtotal',
        'transactionDate',
        'total',
        'tip',
        'currencyCode',
      ]);
    });

    it('counts the low-confidence fields in the banner above the list', async () => {
      const fixture = await render();

      expect(text(fixture)).toContain('2 fält behöver kontrolleras.');
      expect(text(fixture)).toContain('Gulmarkerade fält lästes med låg säkerhet.');
    });

    it('shows no banner when nothing is low-confidence', async () => {
      const fixture = await render(
        receipt({
          merchant: {
            value: 'ICA Maxi Lindhagen',
            confidence: 0.95,
            originalText: null,
            wasUserCorrected: false,
          },
          totalTax: { value: 148.5, confidence: 0.96, originalText: null, wasUserCorrected: false },
        }),
      );

      expect(text(fixture)).not.toContain('fält behöver kontrolleras');
    });
  });

  describe('the duplicate warning', () => {
    function duplicateLink(fixture: ComponentFixture<ReceiptReview>): HTMLAnchorElement | null {
      return (
        Array.from(host(fixture).querySelectorAll<HTMLAnchorElement>('a')).find(
          (candidate) => candidate.textContent?.trim() === 'Jämför',
        ) ?? null
      );
    }

    it('shows nothing when there is no Pending duplicate flag', async () => {
      const fixture = await render();

      expect(text(fixture)).not.toContain('Det här kvittot kan vara en dubblett');
      expect(duplicateLink(fixture)).toBeNull();
    });

    it('warns and links to the comparison view when a flag is Pending', async () => {
      const fixture = await render(
        receipt({
          duplicates: [
            {
              matchedReceiptId: 'c3c3c3c3-3333-3333-3333-333333333333',
              matchKind: 'Fuzzy',
              score: 0.9,
              detectedAtUtc: new Date(2026, 6, 27, 18).toISOString(),
              resolution: 'Pending',
              resolvedAtUtc: null,
            },
          ],
        }),
      );

      expect(text(fixture)).toContain('Det här kvittot kan vara en dubblett av ett du redan har.');
      expect(duplicateLink(fixture)?.getAttribute('href')).toBe(`/receipts/${ID}/duplicate`);
    });

    it('says nothing about a flag already answered', async () => {
      const fixture = await render(
        receipt({
          duplicates: [
            {
              matchedReceiptId: 'c3c3c3c3-3333-3333-3333-333333333333',
              matchKind: 'Fuzzy',
              score: 0.9,
              detectedAtUtc: new Date(2026, 6, 27, 18).toISOString(),
              resolution: 'KeptBoth',
              resolvedAtUtc: new Date(2026, 6, 27, 19).toISOString(),
            },
          ],
        }),
      );

      expect(text(fixture)).not.toContain('Det här kvittot kan vara en dubblett');
    });
  });

  describe('line-item editing', () => {
    async function expand(fixture: ComponentFixture<ReceiptReview>) {
      host(fixture).querySelector<HTMLButtonElement>('button[aria-expanded="false"]')!.click();
      await fixture.whenStable();
    }
    it('edits a line’s quantity and price, leaving unit price and VAT rate as read', async () => {
      const fixture = await render();

      await expand(fixture);
      type(inputsLabelled(fixture, 'Antal')[0], '2');
      type(inputsLabelled(fixture, 'Pris')[0], '37.8');
      await fixture.whenStable();

      host(fixture).querySelector('form')!.dispatchEvent(new Event('submit'));

      const request = http.expectOne(`/api/receipts/${ID}/extracted-data`);

      expect(request.request.body.items).toEqual([
        {
          id: 'a1a1a1a1-1111-1111-1111-111111111111',
          description: 'Arla Mellanmjölk 1,5 l',
          quantity: 2,
          unitPrice: 18.9,
          totalPrice: 37.8,
          vatRate: 12,
          productCode: null,
        },
      ]);

      request.flush(null, { status: 204, statusText: 'No Content' });
      await fixture.whenStable();
      receiptRequest().flush(receipt());
      await fixture.whenStable();
    });

    it('clears a quantity or price back to null when the box is emptied', async () => {
      const fixture = await render();

      await expand(fixture);
      type(inputsLabelled(fixture, 'Antal')[0], '');
      await fixture.whenStable();

      host(fixture).querySelector('form')!.dispatchEvent(new Event('submit'));

      const request = http.expectOne(`/api/receipts/${ID}/extracted-data`);

      expect(request.request.body.items[0].quantity).toBeNull();

      request.flush(null, { status: 204, statusText: 'No Content' });
      await fixture.whenStable();
      receiptRequest().flush(receipt());
      await fixture.whenStable();
    });

    it('adds a line with an editable description, and sends it with a null id', async () => {
      const fixture = await render();

      addItemButton(fixture).click();
      await fixture.whenStable();

      const descriptions = inputsLabelled(fixture, 'Vara');
      expect(descriptions).toHaveLength(1);

      type(descriptions[0], 'Banan');
      type(inputsLabelled(fixture, 'Antal')[0], '6');
      type(inputsLabelled(fixture, 'Pris')[0], '24.5');
      await fixture.whenStable();

      host(fixture).querySelector('form')!.dispatchEvent(new Event('submit'));

      const request = http.expectOne(`/api/receipts/${ID}/extracted-data`);

      expect(request.request.body.items).toEqual([
        {
          id: 'a1a1a1a1-1111-1111-1111-111111111111',
          description: 'Arla Mellanmjölk 1,5 l',
          quantity: 1,
          unitPrice: 18.9,
          totalPrice: 18.9,
          vatRate: 12,
          productCode: null,
        },
        {
          id: null,
          description: 'Banan',
          quantity: 6,
          unitPrice: null,
          totalPrice: 24.5,
          vatRate: null,
          productCode: null,
        },
      ]);

      request.flush(null, { status: 204, statusText: 'No Content' });
      await fixture.whenStable();
      receiptRequest().flush(receipt());
      await fixture.whenStable();
    });

    it('removes a line, and a save omits it entirely', async () => {
      const fixture = await render();

      await expand(fixture);
      buttonsLabelled(fixture, 'Ta bort rad')[0].click();
      await fixture.whenStable();

      expect(text(fixture)).not.toContain('Arla Mellanmjölk 1,5 l');
      expect(text(fixture)).toContain('Inga varor lästes av från kvittot.');

      host(fixture).querySelector('form')!.dispatchEvent(new Event('submit'));

      const request = http.expectOne(`/api/receipts/${ID}/extracted-data`);

      expect(request.request.body.items).toEqual([]);

      request.flush(null, { status: 204, statusText: 'No Content' });
      await fixture.whenStable();
      receiptRequest().flush(receipt({ items: [] }));
      await fixture.whenStable();
    });

    it('shows localized prices, opens a single row and saves a corrected name in place', async () => {
      const fixture = await render(receipt({ items: [receipt().items[0], secondItem()] }));
      expect(text(fixture)).toMatch(/18,90\s*kr/);
      expect(inputsLabelled(fixture, 'Pris')).toHaveLength(0);
      await expand(fixture);
      expect(inputsLabelled(fixture, 'Vara')).toHaveLength(1);
      type(inputsLabelled(fixture, 'Vara')[0], 'Mjölk');
      host(fixture).querySelector('form')!.dispatchEvent(new Event('submit'));
      const request = http.expectOne(`/api/receipts/${ID}/extracted-data`);
      expect(
        request.request.body.items.map((row: { description: string }) => row.description),
      ).toEqual(['Mjölk', secondItem().description]);
      request.flush(null, { status: 204, statusText: 'No Content' });
      await fixture.whenStable();
      receiptRequest().flush(receipt());
      await fixture.whenStable();
    });
  });

  describe('the totals check chip', () => {
    function totalField(fixture: ComponentFixture<ReceiptReview>): HTMLElement | null {
      return input(fixture, 'total')?.closest('.field') ?? null;
    }

    it('marks Totalt .field-ok with "Stämmer ✓" when the totals check is Consistent', async () => {
      const fixture = await render();

      expect(totalField(fixture)?.classList.contains('field-ok')).toBe(true);
      expect(totalField(fixture)?.textContent).toContain('Stämmer ✓');
    });

    it('shows "Stämmer inte" and no .field-ok when the totals check is Inconsistent', async () => {
      const fixture = await render(
        receipt({ totalsCheck: { status: 'Inconsistent', expectedTotal: 700, difference: 42.5 } }),
      );

      expect(totalField(fixture)?.classList.contains('field-ok')).toBe(false);
      expect(totalField(fixture)?.textContent).toContain('Stämmer inte');
    });

    it('shows no badge when the totals check is NotCheckable', async () => {
      const fixture = await render(
        receipt({ totalsCheck: { status: 'NotCheckable', expectedTotal: null, difference: null } }),
      );

      expect(totalField(fixture)?.classList.contains('field-ok')).toBe(false);
      expect(totalField(fixture)?.textContent).not.toContain('Stämmer');
    });

    it('prefers the confidence chip over the totals badge on a low-confidence Totalt', async () => {
      const fixture = await render(
        receipt({
          total: { value: 742.5, confidence: 0.5, originalText: null, wasUserCorrected: false },
        }),
      );

      expect(totalField(fixture)?.classList.contains('field-warn')).toBe(true);
      expect(totalField(fixture)?.textContent).toContain('50 %');
      expect(totalField(fixture)?.textContent).not.toContain('Stämmer');
    });
  });

  describe('the category (P6-11)', () => {
    const LIVSMEDEL = '184c5d3e-4a46-4d6e-a2bf-a9fc3848cf06';
    const DRIVMEDEL = 'aaaaaaaa-0000-0000-0000-000000000003';

    const filed: Partial<Receipt> = {
      category: {
        id: LIVSMEDEL,
        key: 'livsmedel',
        nameSv: 'Livsmedel',
        nameEn: 'Groceries',
        iconName: 'shopping-cart',
        colorHex: '#0d9488',
      },
    };

    const categoryList = [
      filed.category,
      {
        id: DRIVMEDEL,
        key: 'drivmedel',
        nameSv: 'Drivmedel',
        nameEn: 'Fuel',
        iconName: 'fuel',
        colorHex: '#f59e0b',
      },
    ];

    function categoryField(fixture: ComponentFixture<ReceiptReview>): HTMLElement {
      const label = Array.from(host(fixture).querySelectorAll('label')).find(
        (element) => element.textContent?.trim() === 'Kategori',
      );

      return label!.closest('.field') as HTMLElement;
    }

    it('shows the category the receipt is filed under', async () => {
      const fixture = await render(receipt(filed));

      expect(categoryField(fixture).textContent).toContain('Livsmedel');
    });

    it('says so when the receipt has no category yet', async () => {
      const fixture = await render();

      expect(categoryField(fixture).textContent).toContain('Ingen kategori än');
    });

    async function pickDrivmedel(fixture: ComponentFixture<ReceiptReview>): Promise<TestRequest> {
      buttonWithText(fixture, 'Ändra')!.click();
      await fixture.whenStable();

      http.expectOne('/api/categories').flush(categoryList);
      await fixture.whenStable();

      Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('[role="dialog"] button'))
        .find((button) => button.textContent?.trim() === 'Drivmedel')!
        .click();
      await fixture.whenStable();

      return http.expectOne(`/api/receipts/${ID}/category`);
    }

    const drivmedel = { ...filed.category!, id: DRIVMEDEL, nameSv: 'Drivmedel', nameEn: 'Fuel' };

    it('opens the picker, sends the pick as a PUT, and re-reads the receipt', async () => {
      const fixture = await render(receipt(filed));

      const request = await pickDrivmedel(fixture);
      expect(request.request.method).toBe('PUT');
      expect(request.request.body).toEqual({ categoryId: DRIVMEDEL });

      request.flush({ ruleLearned: false });
      await fixture.whenStable();

      receiptRequest().flush(receipt({ ...filed, category: drivmedel }));
      http.expectNone(`/api/receipts/${ID}/image`);
      await fixture.whenStable();

      expect(categoryField(fixture).textContent).toContain('Drivmedel');
    });

    it("shows spec §12's toast when the change taught a rule, with an undo", async () => {
      const fixture = await render(receipt(filed));

      (await pickDrivmedel(fixture)).flush({ ruleLearned: true });
      await fixture.whenStable();
      receiptRequest().flush(receipt({ ...filed, category: drivmedel }));
      await fixture.whenStable();

      expect(text(fixture)).toContain('ICA Maxi Lindhagen läggs hädanefter under Drivmedel.');
      expect(buttonWithText(fixture, 'Ångra')).not.toBeNull();
    });

    it('raises no toast when the response says no rule was learned', async () => {
      const fixture = await render(receipt(filed));

      (await pickDrivmedel(fixture)).flush({ ruleLearned: false });
      await fixture.whenStable();
      receiptRequest().flush(receipt({ ...filed, category: drivmedel }));
      await fixture.whenStable();

      expect(text(fixture)).not.toContain('hädanefter');
    });

    it('undo re-files the receipt under the category it had before', async () => {
      const fixture = await render(receipt(filed));

      (await pickDrivmedel(fixture)).flush({ ruleLearned: true });
      await fixture.whenStable();
      receiptRequest().flush(receipt({ ...filed, category: drivmedel }));
      await fixture.whenStable();

      buttonWithText(fixture, 'Ångra')!.click();
      await fixture.whenStable();

      const undo = http.expectOne(`/api/receipts/${ID}/category`);
      expect(undo.request.body).toEqual({ categoryId: LIVSMEDEL });

      undo.flush({ ruleLearned: true });
      await fixture.whenStable();
      receiptRequest().flush(receipt(filed));
      await fixture.whenStable();

      expect(text(fixture)).not.toContain('hädanefter');
    });

    it('offers no undo when the receipt had no category before the change', async () => {
      const fixture = await render(receipt());

      (await pickDrivmedel(fixture)).flush({ ruleLearned: true });
      await fixture.whenStable();
      receiptRequest().flush(receipt({ category: drivmedel }));
      await fixture.whenStable();

      expect(text(fixture)).toContain('hädanefter');
      expect(buttonWithText(fixture, 'Ångra')).toBeNull();
    });

    it('the toast can be dismissed', async () => {
      const fixture = await render(receipt(filed));

      (await pickDrivmedel(fixture)).flush({ ruleLearned: true });
      await fixture.whenStable();
      receiptRequest().flush(receipt({ ...filed, category: drivmedel }));
      await fixture.whenStable();

      host(fixture).querySelector<HTMLButtonElement>('button[aria-label="Stäng"]')!.click();
      await fixture.whenStable();

      expect(text(fixture)).not.toContain('hädanefter');
    });

    it('tells the user to reload when the category has been retired', async () => {
      const fixture = await render(receipt(filed));

      buttonWithText(fixture, 'Ändra')!.click();
      await fixture.whenStable();
      http.expectOne('/api/categories').flush(categoryList);
      await fixture.whenStable();

      Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('[role="dialog"] button'))
        .find((button) => button.textContent?.trim() === 'Drivmedel')!
        .click();
      await fixture.whenStable();

      http
        .expectOne(`/api/receipts/${ID}/category`)
        .flush({ errorCode: 'category.not_found' }, { status: 404, statusText: 'Not Found' });
      await fixture.whenStable();

      expect(text(fixture)).toContain('Kategorin finns inte längre');
    });
  });
});
