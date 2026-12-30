import { CdkTrapFocus } from '@angular/cdk/a11y';
import { InsightsMonthPicker } from '../../ui/insights-month-picker';
import { InsightsPeriod } from '../../data-access/insights-period';
import { Subscription } from 'rxjs';
import {
  ChangeDetectionStrategy,
  Component,
  DOCUMENT,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import {
  DistanceBand,
  PlacePin,
  PlacesInsights,
  PlacesInsightsApi,
  TripsInsights,
} from '../../data-access/places-insights';
import { PlacesMap } from './places-map';

type Slot<T> = T | 'error' | null;

interface CityRow {
  readonly city: string;
  readonly detail: string;
  readonly amount: string;
}

interface DistanceRow {
  readonly label: string;
  readonly detail: string;
  readonly amount: string;

  readonly fill: number;
}

interface TripRow {
  readonly city: string;
  readonly detail: string;
  readonly amount: string;
}

@Component({
  selector: 'app-map-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, InsightsMonthPicker, PlacesMap, CdkTrapFocus],
  templateUrl: './map-page.html',
})
export class MapPage {
  private readonly api = inject(PlacesInsightsApi);
  private readonly destroyRef = inject(DestroyRef);
  private readonly translations = inject(TranslationService);

  protected readonly t = this.translations.t;

  protected readonly places = signal<Slot<PlacesInsights>>(null);
  protected readonly trips = signal<Slot<TripsInsights>>(null);

  private readonly placesKnown = computed(() => {
    const value = this.places();

    return value === null || value === 'error' ? null : value;
  });

  private readonly tripsKnown = computed(() => {
    const value = this.trips();

    return value === null || value === 'error' ? null : value;
  });

  protected readonly placesFailed = computed(() => this.places() === 'error');
  protected readonly placesLoading = computed(() => this.places() === null);
  protected readonly tripsFailed = computed(() => this.trips() === 'error');
  protected readonly tripsLoading = computed(() => this.trips() === null);

  protected readonly empty = computed(
    () => this.placesKnown() !== null && this.placesKnown()!.receiptCount === 0,
  );

  protected readonly pins = computed<readonly PlacePin[]>(() => this.placesKnown()?.pins ?? []);

  private readonly route = inject(ActivatedRoute);
  private readonly period = inject(InsightsPeriod);
  protected readonly receiptId = this.route.snapshot.paramMap.get('receiptId');
  private readonly requested = this.receiptId
    ? this.route.snapshot.queryParamMap.get('merchant')
    : null;
  protected readonly query = signal('');
  protected readonly selection = signal(this.requested);
  protected readonly expanded = signal(false);
  protected readonly missing = computed(
    () =>
      this.receiptId &&
      this.placesKnown() &&
      !this.pins().some((pin) => pin.merchantId === this.requested),
  );
  protected readonly matches = computed(() => {
    const term = this.query().trim().toLowerCase();
    return term
      ? this.pins().filter((pin) =>
          [pin.name, pin.city, pin.countryCode].join(' ').toLowerCase().includes(term),
        )
      : this.pins();
  });
  protected readonly selected = computed(() =>
    this.matches().find((pin) => pin.merchantId === this.selection()),
  );
  protected readonly visible = computed(() => {
    const pin = this.selected();
    return pin ? [pin] : this.matches();
  });
  protected readonly dates = computed(() =>
    this.receiptId || this.period.isAll() ? {} : this.period.range(),
  );
  protected search(value: string) {
    this.selection.set(null);
    this.query.set(value);
  }
  protected amount(pin: PlacePin) {
    return (
      new Intl.NumberFormat(this.translations.language(), { maximumFractionDigits: 2 }).format(
        pin.totalSpent,
      ) +
      ' ' +
      (this.placesKnown()?.currencyCode ?? '')
    );
  }
  private placesRequest?: Subscription;
  private tripsRequest?: Subscription;

  protected readonly mapBadge = computed(() => {
    void this.translations.language();
    const value = this.placesKnown();

    if (!value) return null;
    const count =
      this.query() || this.selected() ? this.visible().length : value.mappedMerchantCount;
    return count === 1
      ? this.t('insightsMap.onePlace')
      : this.t('insightsMap.placeCount', { count: this.number(count) });
  });

  protected readonly unmappedNote = computed(() => {
    void this.translations.language();
    const value = this.placesKnown();

    if (value === null) {
      return null;
    }

    const off = value.receiptsWithoutMerchant + value.receiptsWithoutCoordinates;

    return off === 0 ? null : this.t('insightsMap.unmapped', { count: this.number(off) });
  });

  protected readonly cities = computed<readonly CityRow[]>(() => {
    void this.translations.language();
    const value = this.placesKnown();

    if (value === null) {
      return [];
    }

    return value.cities.map<CityRow>((city) => ({
      city: [city.city, city.countryCode].filter(Boolean).join(', '),
      detail: this.t('insightsMap.cityDetail', {
        merchants: this.number(city.merchantCount),
        receipts: this.number(city.receiptCount),
      }),
      amount: this.number(Math.round(city.totalSpent)),
    }));
  });

  protected readonly distance = computed<readonly DistanceRow[]>(() => {
    void this.translations.language();
    const value = this.placesKnown();

    if (value === null || value.homeAvailability !== 'available') {
      return [];
    }

    const max = value.distanceFromHome.reduce((top, band) => Math.max(top, band.receiptCount), 0);

    return value.distanceFromHome.map<DistanceRow>((band) => ({
      label: this.t(BAND_LABEL[band.band]),
      detail: this.bandRange(band),
      amount: this.number(Math.round(band.totalSpent)),
      fill: max === 0 ? 0 : Math.round((band.receiptCount / max) * 100),
    }));
  });

  protected readonly homeNote = computed(() => {
    void this.translations.language();
    const availability =
      this.placesKnown()?.homeAvailability ?? this.tripsKnown()?.homeAvailability ?? null;

    if (availability === null || availability === 'available') {
      return null;
    }

    const city =
      this.placesKnown()?.unlocatedHomeCity ?? this.tripsKnown()?.unlocatedHomeCity ?? '';

    return availability === 'notYetLocated'
      ? this.t('insightsMap.homeNotLocated', { city })
      : this.t('insightsMap.homeNotSet');
  });

  protected readonly tripRows = computed<readonly TripRow[]>(() => {
    void this.translations.language();
    const value = this.tripsKnown();

    if (value === null) {
      return [];
    }

    return value.trips.map<TripRow>((trip) => ({
      city: trip.city,
      detail: this.t('insightsMap.tripDetail', {
        dates: this.dateRange(trip.startDate, trip.endDate),
        receipts: this.number(trip.receiptCount),
      }),
      amount: this.number(Math.round(trip.totalSpent)),
    }));
  });

  protected readonly showTrips = computed(
    () => this.tripsKnown() !== null || this.tripsFailed() || this.homeNote() !== null,
  );

  constructor() {
    const body = inject(DOCUMENT).body;
    effect((onCleanup) => {
      if (!this.expanded()) return;
      const previous = body.style.overflow;
      body.style.overflow = 'hidden';
      onCleanup(() => (body.style.overflow = previous));
    });
    this.load();
  }

  protected restoreMap(button: HTMLButtonElement): void {
    if (!this.expanded()) return;
    this.expanded.set(false);
    button.focus({ preventScroll: true });
  }

  protected reload(): void {
    this.load();
  }

  protected reloadTrips(): void {
    this.loadTrips();
  }

  private load(): void {
    this.placesRequest?.unsubscribe();
    this.search('');
    this.selection.set(this.requested);
    this.places.set(null);

    this.placesRequest = this.api
      .places(!!this.receiptId || this.period.isAll())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (value) => this.places.set(value),
        error: () => this.places.set('error'),
      });

    this.loadTrips();
  }

  private loadTrips(): void {
    this.trips.set(null);

    this.tripsRequest?.unsubscribe();
    this.tripsRequest = this.api
      .trips(!!this.receiptId || this.period.isAll())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (value) => this.trips.set(value),
        error: () => this.trips.set('error'),
      });
  }

  private bandRange(band: DistanceBand): string {
    void this.translations.language();
    const from = this.number(band.minKm);

    return band.maxKm === null
      ? this.t('insightsMap.bandOver', { from })
      : this.t('insightsMap.bandRange', { from, to: this.number(band.maxKm) });
  }

  private dateRange(start: string, end: string): string {
    const startDate = new Date(`${start}T00:00:00`);
    const endDate = new Date(`${end}T00:00:00`);
    const language = this.translations.language();

    const day = (date: Date): string =>
      new Intl.DateTimeFormat(language, { day: 'numeric' }).format(date);
    const dayMonth = (date: Date): string =>
      new Intl.DateTimeFormat(language, { day: 'numeric', month: 'short' }).format(date);

    const sameMonth =
      startDate.getFullYear() === endDate.getFullYear() &&
      startDate.getMonth() === endDate.getMonth();

    return start === end
      ? dayMonth(startDate)
      : sameMonth
        ? `${day(startDate)}–${dayMonth(endDate)}`
        : `${dayMonth(startDate)}–${dayMonth(endDate)}`;
  }

  private number(value: number): string {
    return new Intl.NumberFormat(this.translations.language(), {
      maximumFractionDigits: 0,
    }).format(value);
  }
}

const BAND_LABEL = {
  homeArea: 'insightsMap.bandHome',
  nearby: 'insightsMap.bandNearby',
  regional: 'insightsMap.bandRegional',
  farAfield: 'insightsMap.bandFar',
} as const;
