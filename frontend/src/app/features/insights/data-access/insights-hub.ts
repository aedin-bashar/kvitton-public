import { InsightsPeriod } from './insights-period';
import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const INSIGHTS_BASE = '/api/insights';

export interface HubSummary {
  readonly from: string;

  readonly to: string;

  readonly currencyCode: string | null;

  readonly totalSpent: number;

  readonly receiptCount: number;

  readonly averageReceipt: number | null;

  readonly largestReceipt: number | null;

  readonly previousFrom: string;

  readonly previousTotalSpent: number;

  readonly changePercentage: number | null;
}

export interface HubForecast {
  readonly projectedTotal: number;

  readonly currencyCode: string | null;
}

export interface HubCategorySlice {
  readonly categoryId?: string | null;

  readonly totalSpent?: number;

  readonly colorHex?: string | null;

  readonly nameSv: string | null;

  readonly nameEn: string | null;

  readonly sharePercentage: number | null;
}

export interface HubCategoryBreakdown {
  readonly currencyCode?: string | null;

  readonly categories: readonly HubCategorySlice[];
}

export interface HubMerchantSlice {
  readonly merchantId: string;

  readonly name: string | null;

  readonly totalSpent: number;

  readonly visits: number;
}

export interface HubMerchantBreakdown {
  readonly merchantCount: number;

  readonly currencyCode?: string | null;

  readonly merchants?: readonly HubMerchantSlice[];
}

export interface HubItemSlice {
  readonly priceChangePercent: number | null;
}

export interface HubItemBreakdown {
  readonly items: readonly HubItemSlice[];
}

export interface HubTrips {
  readonly homeAvailability: string;

  readonly trips: readonly unknown[];
}

export interface HubVat {
  readonly from: string;

  readonly totalVat: number;

  readonly currencyCode: string | null;
}

@Injectable({ providedIn: 'root' })
export class InsightsHub {
  private readonly http = inject(HttpClient);
  private readonly period = inject(InsightsPeriod);

  summary(): Observable<HubSummary> {
    return this.http.get<HubSummary>(`${INSIGHTS_BASE}/summary`, { params: this.period.params() });
  }

  forecast(): Observable<HubForecast> {
    return this.http.get<HubForecast>(`${INSIGHTS_BASE}/forecast`);
  }

  categoryBreakdown(): Observable<HubCategoryBreakdown> {
    return this.http.get<HubCategoryBreakdown>(`${INSIGHTS_BASE}/by-category`, {
      params: this.period.params(),
    });
  }

  merchantBreakdown(): Observable<HubMerchantBreakdown> {
    return this.http.get<HubMerchantBreakdown>(`${INSIGHTS_BASE}/by-merchant`, {
      params: this.period.params(),
    });
  }

  topItems(): Observable<HubItemBreakdown> {
    return this.http.get<HubItemBreakdown>(`${INSIGHTS_BASE}/items/top`, {
      params: this.period.params(),
    });
  }

  trips(): Observable<HubTrips> {
    return this.http.get<HubTrips>(`${INSIGHTS_BASE}/trips`, { params: this.period.params(true) });
  }

  vat(): Observable<HubVat> {
    return this.http.get<HubVat>(`${INSIGHTS_BASE}/vat`, { params: this.period.params() });
  }
}
