import { InsightsPeriod } from './insights-period';
import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const INSIGHTS_BASE = '/api/insights';

export type HomeAvailability = 'available' | 'notSet' | 'notYetLocated';

export interface PlacePin {
  readonly merchantId: string;

  readonly name: string | null;

  readonly city: string | null;

  readonly countryCode: string | null;

  readonly latitude: number;
  readonly longitude: number;

  readonly totalSpent: number;

  readonly visits: number;

  readonly firstVisit: string | null;

  readonly lastVisit: string | null;

  readonly distanceFromHomeKm: number | null;
}

export interface VisitedPlace {
  readonly city: string;
  readonly countryCode: string | null;

  readonly merchantCount: number;

  readonly receiptCount: number;

  readonly totalSpent: number;

  readonly firstVisit: string | null;
  readonly lastVisit: string | null;
}

export type DistanceBandName = 'homeArea' | 'nearby' | 'regional' | 'farAfield';

export interface DistanceBand {
  readonly band: DistanceBandName;

  readonly minKm: number;

  readonly maxKm: number | null;

  readonly receiptCount: number;
  readonly merchantCount: number;
  readonly totalSpent: number;
}

export interface PlacesInsights {
  readonly currencyCode: string | null;

  readonly totalSpent: number;

  readonly receiptCount: number;

  readonly receiptsWithoutMerchant: number;

  readonly receiptsWithoutCoordinates: number;

  readonly receiptsWithoutCity: number;

  readonly merchantCount: number;

  readonly mappedMerchantCount: number;

  readonly pins: readonly PlacePin[];

  readonly cities: readonly VisitedPlace[];

  readonly homeAvailability: HomeAvailability;

  readonly unlocatedHomeCity: string | null;

  readonly distanceFromHome: readonly DistanceBand[];
}

export interface Trip {
  readonly city: string;
  readonly countryCode: string | null;

  readonly startDate: string;

  readonly endDate: string;

  readonly receiptCount: number;
  readonly totalSpent: number;

  readonly currencyCode: string | null;

  readonly distanceFromHomeKm: number;
}

export interface TripsInsights {
  readonly homeAvailability: HomeAvailability;

  readonly unlocatedHomeCity: string | null;

  readonly trips: readonly Trip[];
}

@Injectable({ providedIn: 'root' })
export class PlacesInsightsApi {
  private readonly http = inject(HttpClient);
  private readonly period = inject(InsightsPeriod);

  places(allHistory = false): Observable<PlacesInsights> {
    return this.http.get<PlacesInsights>(`${INSIGHTS_BASE}/places`, {
      params: allHistory ? undefined : this.period.params(true),
    });
  }

  trips(allHistory = false): Observable<TripsInsights> {
    return this.http.get<TripsInsights>(`${INSIGHTS_BASE}/trips`, {
      params: allHistory ? undefined : this.period.params(true),
    });
  }
}
