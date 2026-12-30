import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { PlacePin } from '../../data-access/places-insights';
import * as leaflet from 'leaflet';
import { loadStreetTile, PlacesMap, streetTiles } from './places-map';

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
    firstVisit: null,
    lastVisit: null,
    distanceFromHomeKm: null,
    ...over,
  };
}

describe('the places map', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
  });

  afterEach(() => localStorage.clear());

  function render(pins: readonly PlacePin[]): ComponentFixture<PlacesMap> {
    const fixture = TestBed.createComponent(PlacesMap);
    fixture.componentRef.setInput('pins', pins);
    fixture.detectChanges();

    return fixture;
  }

  it('uses the canonical tile host', () => {
    const layer = streetTiles(leaflet, () => {});
    expect(
      leaflet.Util.template((layer as unknown as { _url: string })._url, { x: 1, y: 2, z: 3 }),
    ).toBe('https://tile.openstreetmap.org/3/1/2.png');
  });
  it('retains existing tiles during a pan and clears the error after a successful retry', () => {
    const failed = vi.fn();
    const layer = streetTiles(leaflet, failed);
    const first = document.createElement('img');
    const missing = document.createElement('img');
    layer
      .fire('loading')
      .fire('tileload', { tile: first })
      .fire('load')
      .fire('loading')
      .fire('tileerror', { tile: missing })
      .fire('load');
    expect(failed).not.toHaveBeenCalledWith(true);
    expect(missing.hidden).toBe(true);
    layer.fire('tileunload', { tile: first });
    expect(failed).toHaveBeenLastCalledWith(true);
    layer
      .fire('tileunload', { tile: missing })
      .fire('loading')
      .fire('tileload', { tile: first })
      .fire('load');
    expect(failed).toHaveBeenLastCalledWith(false);
  });
  it('rejects a forbidden PNG, retries the same URL and sends only the origin', async () => {
    const tile = document.createElement('img');
    tile.decode = vi.fn().mockResolvedValue(undefined);
    const url = 'https://tile.openstreetmap.org/3/1/2.png';
    const signal = new AbortController().signal;
    const fetchTile = vi
      .fn()
      .mockResolvedValueOnce(
        new Response('blocked', { status: 403, headers: { 'Content-Type': 'image/png' } }),
      )
      .mockResolvedValueOnce(new Response('ok'));
    const revoke = vi.fn();
    vi.stubGlobal('fetch', fetchTile);
    vi.stubGlobal('URL', { createObjectURL: () => 'blob:tile', revokeObjectURL: revoke });
    try {
      await expect(loadStreetTile(tile, url, signal)).rejects.toThrow('403');
      expect(tile.decode).not.toHaveBeenCalled();
      await loadStreetTile(tile, url, signal);
      expect(fetchTile).toHaveBeenCalledTimes(2);
      expect(fetchTile).toHaveBeenCalledWith(url, {
        signal,
        credentials: 'omit',
        referrerPolicy: 'strict-origin',
      });
      expect(tile.decode).toHaveBeenCalledOnce();
      expect(revoke).toHaveBeenCalledWith('blob:tile');
    } finally {
      vi.unstubAllGlobals();
    }
  });
  it('renders a labelled map region whose name counts the pins', () => {
    const fixture = render([pin(), pin({ merchantId: 'b2222222-2222-2222-2222-222222222222' })]);
    const host = fixture.nativeElement.querySelector('[data-testid="places-map"]') as HTMLElement;

    expect(host).not.toBeNull();
    expect(host.getAttribute('role')).toBe('img');
    expect(host.getAttribute('aria-label')).toBe('Karta med 2 platser');
  });

  it('translates the map label', () => {
    const fixture = render([pin()]);

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const host = fixture.nativeElement.querySelector('[data-testid="places-map"]') as HTMLElement;
    expect(host.getAttribute('aria-label')).toBe('Map with 1 places');
  });
});
