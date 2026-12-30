import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, input, output } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { PlacePin, PlacesInsights, TripsInsights } from '../../data-access/places-insights';
import { MapPage } from './map-page';
import { PlacesMap } from './places-map';

@Component({ selector: 'app-places-map', template: '<div data-testid="stub-map"></div>' })
class PlacesMapStub {
  readonly focused = input(false);
  readonly chosen = output<string>();
  readonly pins = input.required<readonly PlacePin[]>();
}

function pin(over: Partial<PlacePin> = {}): PlacePin {
  return {
    merchantId: 'a1111111-1111-1111-1111-111111111111',
    name: 'ICA Maxi Lindhagen',
    city: 'Stockholm',
    countryCode: 'SE',
    latitude: 59.3326,
    longitude: 18.0075,
    totalSpent: 1284,
    visits: 7,
    firstVisit: '2026-03-04',
    lastVisit: '2026-07-09',
    distanceFromHomeKm: 3.2,
    ...over,
  };
}

function places(over: Partial<PlacesInsights> = {}): PlacesInsights {
  return {
    currencyCode: 'SEK',
    totalSpent: 4280,
    receiptCount: 34,
    receiptsWithoutMerchant: 1,
    receiptsWithoutCoordinates: 1,
    receiptsWithoutCity: 0,
    merchantCount: 18,
    mappedMerchantCount: 16,
    pins: [
      pin(),
      pin({ merchantId: 'b2222222-2222-2222-2222-222222222222', name: 'Willys', totalSpent: 421 }),
    ],
    cities: [
      {
        city: 'Stockholm',
        countryCode: 'SE',
        merchantCount: 14,
        receiptCount: 28,
        totalSpent: 3040,
        firstVisit: '2026-01-04',
        lastVisit: '2026-07-27',
      },
      {
        city: 'Göteborg',
        countryCode: 'SE',
        merchantCount: 4,
        receiptCount: 6,
        totalSpent: 1240,
        firstVisit: '2026-05-12',
        lastVisit: '2026-05-14',
      },
    ],
    homeAvailability: 'available',
    unlocatedHomeCity: null,
    distanceFromHome: [
      {
        band: 'homeArea',
        minKm: 0,
        maxKm: 15,
        receiptCount: 24,
        merchantCount: 12,
        totalSpent: 2600,
      },
      { band: 'nearby', minKm: 15, maxKm: 75, receiptCount: 4, merchantCount: 3, totalSpent: 400 },
      { band: 'regional', minKm: 75, maxKm: 300, receiptCount: 0, merchantCount: 0, totalSpent: 0 },
      {
        band: 'farAfield',
        minKm: 300,
        maxKm: null,
        receiptCount: 6,
        merchantCount: 3,
        totalSpent: 1240,
      },
    ],
    ...over,
  };
}

function trips(over: Partial<TripsInsights> = {}): TripsInsights {
  return {
    homeAvailability: 'available',
    unlocatedHomeCity: null,
    trips: [
      {
        city: 'Göteborg',
        countryCode: 'SE',
        startDate: '2026-05-12',
        endDate: '2026-05-14',
        receiptCount: 6,
        totalSpent: 1240,
        currencyCode: 'SEK',
        distanceFromHomeKm: 398,
      },
    ],
    ...over,
  };
}

describe('the places view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    sessionStorage.setItem('kvitton.insights.month', 'current');

    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    TestBed.overrideComponent(MapPage, {
      remove: { imports: [PlacesMap] },
      add: { imports: [PlacesMapStub] },
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  async function render(
    placesAnswer: PlacesInsights = places(),
    tripsAnswer: TripsInsights = trips(),
  ): Promise<ComponentFixture<MapPage>> {
    const fixture = TestBed.createComponent(MapPage);
    fixture.detectChanges();

    http.expectOne((request) => request.url === '/api/insights/places').flush(placesAnswer);
    http.expectOne((request) => request.url === '/api/insights/trips').flush(tripsAnswer);

    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<MapPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('expands and restores the same map with the button or Escape', async () => {
    const fixture = await render();
    const host = fixture.nativeElement as HTMLElement;
    const button = host.querySelector<HTMLButtonElement>('button[aria-label="Visa i helskärm"]')!;
    const map = host.querySelector('app-places-map')!;
    const overflow = document.body.style.overflow;
    button.click();
    fixture.detectChanges();
    expect(host.querySelector('[role="dialog"] app-places-map.expanded')).toBe(map);
    expect(button.getAttribute('aria-label')).toBe('Stäng helskärmsläget');
    expect(document.body.style.overflow).toBe('hidden');
    button.click();
    fixture.detectChanges();
    expect(host.querySelector('[role="dialog"]')).toBeNull();
    expect(map.classList.contains('expanded')).toBe(false);
    expect(document.body.style.overflow).toBe(overflow);

    button.click();
    fixture.detectChanges();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    fixture.detectChanges();
    expect(document.activeElement).toBe(button);
    expect(host.querySelector('app-places-map')).toBe(map);
    expect(button.getAttribute('aria-label')).toBe('Visa i helskärm');
    expect(document.body.style.overflow).toBe(overflow);
  });

  it('focuses an older receipt independently of the saved period and links back', async () => {
    const snapshot = TestBed.inject(ActivatedRoute).snapshot;
    Object.assign(snapshot.params, { receiptId: 'old' });
    Object.assign(snapshot.queryParams, { merchant: pin().merchantId });
    const fixture = TestBed.createComponent(MapPage);
    fixture.detectChanges();
    http.expectOne('/api/insights/places').flush(places());
    http.expectOne('/api/insights/trips').flush(trips());
    await fixture.whenStable();
    const map = fixture.debugElement.query(By.directive(PlacesMapStub))
      .componentInstance as PlacesMapStub;
    const button = fixture.nativeElement.querySelector('button[aria-label="Visa i helskärm"]');
    button.click();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('app-places-map.expanded')).toBeTruthy();
    button.click();
    fixture.detectChanges();
    expect(fixture.debugElement.query(By.directive(PlacesMapStub)).componentInstance).toBe(map);
    expect(map.focused()).toBe(true);
    expect(map.pins()).toEqual([pin()]);
    expect(fixture.nativeElement.querySelector('a[href="/receipts/old"]')).toBeTruthy();
    expect(
      fixture.nativeElement.querySelector('a[href="/receipts?merchant=' + pin().merchantId + '"]'),
    ).toBeTruthy();
    expect(sessionStorage.getItem('kvitton.insights.month')).toBe('current');
  });
  it('does not highlight a different shop for an unmapped receipt', async () => {
    const snapshot = TestBed.inject(ActivatedRoute).snapshot;
    Object.assign(snapshot.params, { receiptId: 'old' });
    const fixture = await render();
    expect(text(fixture)).toContain('Butikens plats saknas');
    expect(fixture.debugElement.query(By.directive(PlacesMapStub))).toBeNull();
  });
  it('filters by city, shows a selected pin and keeps the receipt date filter', async () => {
    const fixture = await render(
      places({ pins: [pin(), pin({ merchantId: 'two', city: 'Malmö' })] }),
    );
    const input = fixture.nativeElement.querySelector('input[type=search]');
    input.value = 'malmö';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    const map = fixture.debugElement.query(By.directive(PlacesMapStub))
      .componentInstance as PlacesMapStub;
    expect(map.pins().length).toBe(1);
    map.chosen.emit('two');
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('a[href*="merchant=two"]').href).toMatch(
      /from=.*&to=/,
    );
  });
  it('draws the map badge, the cities list and the trips panel', async () => {
    const fixture = await render();
    const body = text(fixture);

    expect(fixture.nativeElement.querySelector('[data-testid="stub-map"]')).not.toBeNull();
    expect(body).toContain('16 platser');
    expect(body).toContain('Städer');
    expect(body).toContain('Stockholm');
    expect(body).toContain('14 butiker · 28 kvitton');
    expect(body).toContain('3 040');
    expect(body).toContain('Upptäckta resor');
    expect(body).toContain('Göteborg');
    expect(body).toContain('12–14 maj · 6 kvitton');
  });

  it('passes the pins to the map child in the order the server ranked them', async () => {
    const fixture = await render();
    const map = fixture.debugElement.query(By.directive(PlacesMapStub));

    expect((map.componentInstance as PlacesMapStub).pins().map((entry) => entry.name)).toEqual([
      'ICA Maxi Lindhagen',
      'Willys',
    ]);
  });

  it('shows the distance-from-home distribution with the fullest band as a full bar', async () => {
    const fixture = await render();
    const body = text(fixture);

    expect(body).toContain('Så lokalt handlar du');
    expect(body).toContain('Hemorten');
    expect(body).toContain('Över 300 km');

    const widths = [...fixture.nativeElement.querySelectorAll('.progress > i')].map((bar) =>
      (bar as HTMLElement).style.width.trim(),
    );
    expect(widths[0]).toBe('100%');
    expect(widths[3]).toBe('25%');
  });

  it('says how many receipts are on no pin', async () => {
    const fixture = await render();

    expect(text(fixture)).toContain('2 kvitton saknar plats och syns inte på kartan.');
  });

  it('replaces the distribution and trips with a "set a home city" note when there is none', async () => {
    const fixture = await render(
      places({ homeAvailability: 'notSet', distanceFromHome: [] }),
      trips({ homeAvailability: 'notSet', trips: [] }),
    );
    const body = text(fixture);

    expect(body).toContain('Ange en hemort under Profil');
    expect(body).not.toContain('Så lokalt handlar du');
    expect(body).toContain('Städer');
  });

  it('names the unlocated home city when the geocoder has not placed it', async () => {
    const fixture = await render(
      places({
        homeAvailability: 'notYetLocated',
        unlocatedHomeCity: 'Kiruna',
        distanceFromHome: [],
      }),
      trips({ homeAvailability: 'notYetLocated', unlocatedHomeCity: 'Kiruna', trips: [] }),
    );

    expect(text(fixture)).toContain('Vi kunde inte placera Kiruna på kartan än.');
  });

  it('keeps the cities when the trips read fails, and retries just that panel', async () => {
    const fixture = TestBed.createComponent(MapPage);
    fixture.detectChanges();

    http.expectOne((request) => request.url === '/api/insights/places').flush(places());
    http
      .expectOne((request) => request.url === '/api/insights/trips')
      .flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('Städer');
    expect(body).toContain('Resorna kunde inte hämtas.');

    const retry = [...fixture.nativeElement.querySelectorAll('button')].find(
      (button: HTMLButtonElement) => button.textContent?.trim() === 'Försök igen',
    ) as HTMLButtonElement;

    retry.click();
    http.expectOne((request) => request.url === '/api/insights/trips').flush(trips());
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Upptäckta resor');
  });

  it('replaces the whole view with a retry when the places read fails', async () => {
    const fixture = TestBed.createComponent(MapPage);
    fixture.detectChanges();

    http
      .expectOne((request) => request.url === '/api/insights/places')
      .flush(null, { status: 500, statusText: 'Server Error' });
    http.expectOne((request) => request.url === '/api/insights/trips').flush(trips());
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Platserna kunde inte hämtas.');

    const retry = [...fixture.nativeElement.querySelectorAll('button')].find(
      (button: HTMLButtonElement) => button.textContent?.trim() === 'Försök igen',
    ) as HTMLButtonElement;

    retry.click();
    http.expectOne((request) => request.url === '/api/insights/places').flush(places());
    http.expectOne((request) => request.url === '/api/insights/trips').flush(trips());
    await fixture.whenStable();
  });

  it('shows an empty state when there are no confirmed receipts', async () => {
    const fixture = await render(
      places({
        receiptCount: 0,
        pins: [],
        cities: [],
        mappedMerchantCount: 0,
        distanceFromHome: [],
      }),
      trips({ trips: [] }),
    );

    expect(text(fixture)).toContain('Inga platser än');
  });

  it('says it in English too', async () => {
    const fixture = await render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('16 places');
    expect(body).toContain('Cities');
    expect(body).toContain('14 shops · 28 receipts');
    expect(body).toContain('Detected trips');
    expect(body).toContain('How local your spending is');
  });
});
