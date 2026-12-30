import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AdminMerchantListPage, AdminMerchantSummary } from '../../data-access/admin-merchants';
import { MerchantsPage } from './merchants-page';

function merchant(over: Partial<AdminMerchantSummary> = {}): AdminMerchantSummary {
  return {
    id: 'm-1',
    canonicalName: 'ICA Maxi Lindhagen',
    normalisedKey: 'ica-maxi-lindhagen',
    address: 'Lindhagensgatan 76',
    postalCode: '11251',
    city: 'Stockholm',
    countryCode: 'SE',
    geocodeStatus: 'Success',
    latitude: 59.33,
    longitude: 18.01,
    geocodedAtUtc: '2026-07-01T00:00:00Z',
    defaultCategoryId: 'cat-1',
    createdAtUtc: '2026-01-01T00:00:00Z',
    receiptCount: 84,
    ...over,
  };
}

describe('the admin merchant directory view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render(
    page: AdminMerchantListPage,
    missingCount = 1,
  ): Promise<ComponentFixture<MerchantsPage>> {
    const fixture = TestBed.createComponent(MerchantsPage);
    fixture.detectChanges();

    http
      .expectOne((req) => req.url === '/api/admin/merchants' && !req.params.has('geocoding'))
      .flush(page);
    http
      .expectOne(
        (req) => req.url === '/api/admin/merchants' && req.params.get('geocoding') === 'failed',
      )
      .flush({ merchants: [], page: 1, pageSize: 1, totalCount: missingCount });
    http.expectOne('/api/admin/categories').flush([
      {
        id: 'cat-1',
        key: 'groceries',
        nameSv: 'Livsmedel',
        nameEn: 'Groceries',
        iconName: 'cart',
        colorHex: '#000',
        sortOrder: 1,
        isActive: true,
      },
    ]);

    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<MerchantsPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('shows the directory with the default category resolved to a name', async () => {
    const fixture = await render({ merchants: [merchant()], page: 1, pageSize: 25, totalCount: 1 });

    const body = text(fixture);
    expect(body).toContain('ICA Maxi Lindhagen');
    expect(body).toContain('Livsmedel');
    expect(body).toContain('59.33');
  });

  it('editing a row PUTs the address correction and reloads', async () => {
    const fixture = await render({ merchants: [merchant()], page: 1, pageSize: 25, totalCount: 1 });

    const editButton = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.trim() === 'Redigera',
    ) as HTMLButtonElement;
    editButton.click();
    fixture.detectChanges();

    const cityInput = fixture.nativeElement.querySelector('#city-m-1') as HTMLInputElement;
    cityInput.value = 'Sundbyberg';
    cityInput.dispatchEvent(new Event('change'));

    const saveButton = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.trim() === 'Spara',
    ) as HTMLButtonElement;
    saveButton.click();

    const req = http.expectOne('/api/admin/merchants/m-1');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body.city).toBe('Sundbyberg');
    req.flush(null);

    http
      .expectOne((r) => r.url === '/api/admin/merchants' && !r.params.has('geocoding'))
      .flush({ merchants: [merchant()], page: 1, pageSize: 25, totalCount: 1 });
    http
      .expectOne((r) => r.url === '/api/admin/merchants' && r.params.get('geocoding') === 'failed')
      .flush({ merchants: [], page: 1, pageSize: 1, totalCount: 1 });
  });

  it('merging folds the chosen survivor and reports the counts', async () => {
    const fixture = await render({
      merchants: [merchant(), merchant({ id: 'm-2', canonicalName: 'ICA MAXI LINDHAGEN STHLM' })],
      page: 1,
      pageSize: 25,
      totalCount: 2,
    });

    const mergeButtons = [...fixture.nativeElement.querySelectorAll('button')].filter(
      (b: HTMLButtonElement) => b.textContent?.trim() === 'Slå ihop',
    );
    (mergeButtons[1] as HTMLButtonElement).click();
    fixture.detectChanges();

    const select = fixture.nativeElement.querySelector('#survivor-m-2') as HTMLSelectElement;
    select.value = 'm-1';
    select.dispatchEvent(new Event('change'));

    const confirmButtons = [...fixture.nativeElement.querySelectorAll('button')].filter(
      (b: HTMLButtonElement) => b.textContent?.trim() === 'Slå ihop',
    );
    (confirmButtons[confirmButtons.length - 1] as HTMLButtonElement).click();

    const req = http.expectOne('/api/admin/merchants/merge');
    expect(req.request.body).toEqual({ survivorId: 'm-1', duplicateId: 'm-2' });
    req.flush({ survivorId: 'm-1', receiptsRepointed: 3, rulesRepointed: 1 });

    http
      .expectOne((r) => r.url === '/api/admin/merchants' && !r.params.has('geocoding'))
      .flush({ merchants: [merchant()], page: 1, pageSize: 25, totalCount: 1 });
    http
      .expectOne((r) => r.url === '/api/admin/merchants' && r.params.get('geocoding') === 'failed')
      .flush({ merchants: [], page: 1, pageSize: 1, totalCount: 1 });

    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('3 kvitton');
  });
});
