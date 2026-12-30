import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterNextRender,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  DestroyRef,
  viewChild,
} from '@angular/core';
import type * as Leaflet from 'leaflet';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { CHART_COLOUR } from '../../../../shared/charts/chart-tokens';
import { PlacePin } from '../../data-access/places-insights';

const SWEDEN_CENTRE: [number, number] = [62.5, 16.5];
const SWEDEN_ZOOM = 4;

const MIN_RADIUS = 6;
const MAX_RADIUS = 22;

// A 403 can itself be a valid PNG. Check the actual response before decoding it
// so the browser cannot reuse an error image on the next draw.
export async function loadStreetTile(tile: HTMLImageElement, url: string, signal: AbortSignal) {
  const response = await fetch(url, {
    signal,
    credentials: 'omit',
    referrerPolicy: 'strict-origin',
  });
  if (!response.ok) throw new Error(`Map tile HTTP ${response.status}`);

  const image = await response.blob();
  signal.throwIfAborted();
  const source = URL.createObjectURL(image);
  try {
    tile.src = source;
    await tile.decode();
  } finally {
    URL.revokeObjectURL(source);
  }
}

export function streetTiles(leaflet: typeof Leaflet, setUnavailable: (value: boolean) => void) {
  const requests = new WeakMap<HTMLElement, AbortController>();
  class StreetLayer extends leaflet.TileLayer {
    protected override createTile(coords: Leaflet.Coords, done: Leaflet.DoneCallback) {
      const tile = document.createElement('img');
      tile.alt = '';
      const request = new AbortController();
      requests.set(tile, request);
      void loadStreetTile(tile, this.getTileUrl(coords), request.signal).then(
        () => {
          if (!request.signal.aborted) done(undefined, tile);
        },
        (error) => {
          if (!request.signal.aborted) done(error, tile);
        },
      );
      return tile;
    }
  }
  const layer = new StreetLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
    attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>',
    maxZoom: 19,
  });
  // Panning keeps some tiles from the previous load. Count those until Leaflet removes them.
  const loaded = new Set<HTMLElement>();
  const errors = new Set<HTMLElement>();
  layer.on('tileerror', ({ tile }) => {
    tile.hidden = true;
    errors.add(tile);
  });
  layer.on('tileload', ({ tile }) => loaded.add(tile));
  const report = () => setUnavailable(errors.size > 0 && loaded.size === 0);
  layer.on('load', report);
  const discard = ({ tile }: Leaflet.TileEvent) => {
    requests.get(tile)?.abort();
    loaded.delete(tile);
    errors.delete(tile);
    if (!layer.isLoading()) report();
  };
  layer.on('tileunload', discard).on('tileabort', discard);
  return layer;
}

@Component({
  selector: 'app-places-map',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div
      [hidden]="failed()"
      #host
      class="places-map-canvas"
      role="img"
      [attr.aria-label]="label()"
      data-testid="places-map"
    ></div>
    @if (failed() || tilesUnavailable()) {
      <div class="mx-4 mt-2">
        <p role="status" class="alert alert-warn">
          {{
            translations.t(failed() ? 'insightsMap.unavailable' : 'insightsMap.tilesUnavailable')
          }}
        </p>
        <button type="button" class="btn-ghost mt-2" (click)="retry()">
          {{ translations.t('insights.retry') }}
        </button>
      </div>
    }
  `,
  styles: `
    :host {
      display: block;
    }

    :host(.expanded) {
      display: flex;
      flex-direction: column;
      height: 100%;
      padding-bottom: env(safe-area-inset-bottom);
    }

    :host(.expanded) .places-map-canvas {
      flex: 1;
      min-height: 0;
    }

    .places-map-canvas {
      height: 300px;
      width: 100%;
      background: #dbe3ea;
      z-index: 0;
    }

    /* The default cluster bubble is blue; the app is teal. Only the colour changes. */
    :host ::ng-deep .marker-cluster {
      background: rgb(13 148 136 / 0.25);
    }

    :host ::ng-deep .marker-cluster div {
      background: rgb(13 148 136 / 0.75);
      color: #fff;
      font-weight: 700;
    }
  `,
})
export class PlacesMap {
  readonly pins = input.required<readonly PlacePin[]>();

  readonly chosen = output<string>();
  readonly focused = input(false);
  protected readonly failed = signal(false);
  protected readonly tilesUnavailable = signal(false);
  private readonly destroy = inject(DestroyRef);
  protected readonly translations = inject(TranslationService);
  private readonly host = viewChild.required<ElementRef<HTMLElement>>('host');

  protected readonly label = computed(() => {
    void this.translations.language();

    return this.translations.t('insightsMap.mapLabel', { count: this.pins().length });
  });

  private leaflet: typeof Leaflet | null = null;
  private map: Leaflet.Map | null = null;
  private cluster: Leaflet.LayerGroup | null = null;
  private tiles: Leaflet.TileLayer | null = null;

  constructor() {
    this.destroy.onDestroy(() => this.map?.remove());
    afterNextRender(() => void this.build());

    effect(() => {
      const pins = this.pins();

      if (this.map) {
        this.plot(pins);
      }
    });
  }

  protected retry(): void {
    if (this.failed()) {
      // Reload the app shell if a lazy chunk was unavailable after a deployment.
      window.location.reload();
    } else {
      this.tilesUnavailable.set(false);
      this.tiles?.redraw();
    }
  }

  private async build(): Promise<void> {
    try {
      // The production bundle exposes the mutable Leaflet instance as the CommonJS default.
      const module = await import('leaflet');
      const leaflet: typeof Leaflet =
        'default' in module ? (module.default as typeof Leaflet) : module;
      const cluster = await import('leaflet.markercluster')
        .then(() =>
          leaflet.markerClusterGroup({ showCoverageOnHover: false, maxClusterRadius: 45 }),
        )
        .catch(() => leaflet.layerGroup());
      if (this.destroy.destroyed) return;

      this.leaflet = leaflet;

      const map = leaflet
        .map(this.host().nativeElement, { scrollWheelZoom: false, maxZoom: 19 })
        .setView(SWEDEN_CENTRE, SWEDEN_ZOOM);

      this.map = map;

      // Leaflet listens for window resize, but the fullscreen toggle resizes only its container.
      const resize = new ResizeObserver(() => map.invalidateSize({ animate: false }));
      resize.observe(map.getContainer());
      this.destroy.onDestroy(() => resize.disconnect());

      this.cluster = cluster;
      map.addLayer(this.cluster);
      this.plot(this.pins());
      this.tiles = streetTiles(leaflet, (value) => this.tilesUnavailable.set(value)).addTo(map);
    } catch {
      this.failed.set(true);
      this.map?.remove();
      this.leaflet = null;
      this.map = null;
      this.cluster = null;
    }
  }

  private plot(pins: readonly PlacePin[]): void {
    const leaflet = this.leaflet;
    const map = this.map;
    const cluster = this.cluster;

    if (!leaflet || !map || !cluster) {
      return;
    }

    cluster.clearLayers();

    const maxSpent = pins.reduce((top, pin) => Math.max(top, pin.totalSpent), 0);

    for (const pin of pins) {
      const share = maxSpent > 0 ? Math.sqrt(Math.max(0, pin.totalSpent) / maxSpent) : 0;
      const radius = MIN_RADIUS + share * (MAX_RADIUS - MIN_RADIUS);

      const marker = leaflet.circleMarker([pin.latitude, pin.longitude], {
        radius,
        color: CHART_COLOUR.brandDark,
        weight: 1,
        fillColor: CHART_COLOUR.brand,
        fillOpacity: 0.85,
      });

      marker.on('click', () => this.chosen.emit(pin.merchantId));
      marker.bindPopup(this.popup(pin));
      cluster.addLayer(marker);
    }

    if (this.focused() && pins.length === 1) {
      const pin = pins[0];
      map.setView([pin.latitude, pin.longitude], 16, { animate: false });
      map.openPopup(this.popup(pin), [pin.latitude, pin.longitude]);
    } else if (pins.length > 0) {
      map.closePopup();
      map.fitBounds(
        pins.map((pin) => [pin.latitude, pin.longitude] as [number, number]),
        { padding: [32, 32], maxZoom: 13 },
      );
    }
  }

  private popup(pin: PlacePin): string {
    const t = this.translations.t;
    const name = pin.name ?? t('insightsMap.unknownShop');

    const visits =
      pin.visits === 1
        ? t('insightsMap.oneVisit')
        : t('insightsMap.visits', { count: this.number(pin.visits) });

    return `<strong>${escapeHtml(name)}</strong><br>${escapeHtml(visits)}`;
  }

  private number(value: number): string {
    return new Intl.NumberFormat(this.translations.language()).format(value);
  }
}

function escapeHtml(value: string): string {
  return value.replace(
    /[&<>"']/g,
    (char) =>
      ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[char] ?? char,
  );
}
