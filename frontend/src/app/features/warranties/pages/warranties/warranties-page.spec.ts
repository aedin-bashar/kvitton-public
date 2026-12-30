import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { OpenReturn, Warranty } from '../../data-access/warranties';
import { WarrantiesPage } from './warranties-page';

function isoInDays(days: number): string {
  const date = new Date();
  date.setDate(date.getDate() + days);
  return date.toISOString().slice(0, 10);
}

function openReturn(over: Partial<OpenReturn> = {}): OpenReturn {
  return {
    receiptId: 'r-1',
    merchantName: 'Elgiganten',
    purchaseDate: '2026-07-22',
    totalAmount: 1299,
    currencyCode: 'SEK',
    returnDeadline: isoInDays(3),
    daysRemaining: 3,
    ...over,
  };
}

function warranty(over: Partial<Warranty> = {}): Warranty {
  return {
    id: 'w-1',
    receiptId: 'r-2',
    receiptItemId: null,
    productName: 'Laptop Lenovo',
    warrantyMonths: 24,
    purchaseDate: '2026-03-01',
    expiresOn: isoInDays(600),
    note: null,
    daysUntilExpiry: 600,
    hasExpired: false,
    ...over,
  };
}

describe('the warranties and open-returns view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();

    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  function settle(warranties: readonly Warranty[], returns: readonly OpenReturn[]): void {
    http.expectOne('/api/warranties').flush(warranties);
    http.expectOne('/api/returns/open').flush(returns);
  }

  async function render(
    warranties: readonly Warranty[],
    returns: readonly OpenReturn[],
  ): Promise<ComponentFixture<WarrantiesPage>> {
    const fixture = TestBed.createComponent(WarrantiesPage);
    fixture.detectChanges();
    settle(warranties, returns);
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<WarrantiesPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  function tab(fixture: ComponentFixture<WarrantiesPage>, label: string): HTMLButtonElement {
    return [...fixture.nativeElement.querySelectorAll('[role="tab"]')].find(
      (candidate) => (candidate as HTMLElement).textContent?.trim() === label,
    ) as HTMLButtonElement;
  }

  it('opens on the return windows, closing ones amber and the rest in a plain list', async () => {
    const fixture = await render(
      [],
      [
        openReturn({ receiptId: 'r-soon', daysRemaining: 3 }),
        openReturn({
          receiptId: 'r-later',
          merchantName: 'Stadium',
          purchaseDate: '2026-07-20',
          totalAmount: 899,
          returnDeadline: isoInDays(24),
          daysRemaining: 24,
        }),
      ],
    );

    const body = text(fixture);
    expect(body).toContain('Går ut snart');
    expect(body).toContain('Elgiganten');
    expect(body).toContain('köpt 22 juli');
    expect(body).toContain('3 dagar');
    expect(body).toContain('Öppet köp kvar');
    expect(body).toContain('Stadium');
    expect(body).toContain('24 dagar');

    const soonChip = fixture.nativeElement.querySelector('.chip-waiting') as HTMLElement;
    expect(soonChip.textContent?.trim()).toBe('3 dagar');

    const viewReceipt = fixture.nativeElement.querySelector(
      'a[href="/receipts/r-soon"]',
    ) as HTMLAnchorElement;
    expect(viewReceipt.textContent).toContain('Visa kvitto');
  });

  it('links each still-open row to its receipt', async () => {
    const fixture = await render([], [openReturn({ receiptId: 'r-later', daysRemaining: 20 })]);

    const row = fixture.nativeElement.querySelector(
      'a[href="/receipts/r-later"]',
    ) as HTMLAnchorElement;
    expect(row).not.toBeNull();
  });

  it('shows the warranty tab with a months-left chip and the expiry month', async () => {
    const fixture = await render(
      [warranty({ productName: 'Laptop Lenovo', expiresOn: isoInDays(600), daysUntilExpiry: 600 })],
      [],
    );

    tab(fixture, 'Garanti').click();
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('Under garanti');
    expect(body).toContain('Laptop Lenovo');
    expect(body).toMatch(/\d+ mån/);

    const chip = fixture.nativeElement.querySelector('[role="tabpanel"] .chip') as HTMLElement;
    expect(chip.classList.contains('chip-saved')).toBe(true);
  });

  it('draws a warranty close to expiry in amber, not green', async () => {
    const fixture = await render([warranty({ expiresOn: isoInDays(70), daysUntilExpiry: 70 })], []);

    tab(fixture, 'Garanti').click();
    fixture.detectChanges();

    const chip = fixture.nativeElement.querySelector('[role="tabpanel"] .chip') as HTMLElement;
    expect(chip.classList.contains('chip-waiting')).toBe(true);
  });

  it('keeps a lapsed warranty on the record in its own section', async () => {
    const fixture = await render(
      [
        warranty({ receiptId: 'r-live' }),
        warranty({
          id: 'w-old',
          receiptId: 'r-old',
          productName: 'Gammal telefon',
          expiresOn: '2025-01-01',
          daysUntilExpiry: -400,
          hasExpired: true,
        }),
      ],
      [],
    );

    tab(fixture, 'Garanti').click();
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('Garantin har gått ut');
    expect(body).toContain('Gammal telefon');
    expect(body).toContain('Utgången');
  });

  it('shows an empty state per tab', async () => {
    const fixture = await render([], []);

    expect(text(fixture)).toContain('Inga öppna köp kvar');

    tab(fixture, 'Garanti').click();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Inga garantier registrerade');
  });

  it('offers a retry when a read fails', async () => {
    const fixture = TestBed.createComponent(WarrantiesPage);
    fixture.detectChanges();

    http.expectOne('/api/warranties').flush([]);
    http.expectOne('/api/returns/open').flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Något gick fel.');

    (
      [...fixture.nativeElement.querySelectorAll('button')].find(
        (b) => (b as HTMLElement).textContent?.trim() === 'Försök igen',
      ) as HTMLButtonElement
    ).click();

    settle([], [openReturn({ daysRemaining: 5 })]);
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Elgiganten');
  });

  it('says it in English too', async () => {
    const fixture = await render([], [openReturn({ daysRemaining: 3 })]);

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('Closing soon');
    expect(body).toContain('bought July 22');
    expect(body).toContain('3 days');
  });
});
