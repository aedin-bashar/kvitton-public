import { InsightsPeriod } from './insights-period';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const INSIGHTS_BASE = '/api/insights';

export interface MerchantUsualItem {
  readonly description: string;
  readonly timesBought: number;

  readonly lastPrice: number | null;
}

export interface MerchantSpending {
  readonly merchantId: string;
  readonly name: string;
  readonly address: string | null;
  readonly postalCode: string | null;
  readonly city: string | null;
  readonly countryCode: string | null;

  readonly currencyCode: string | null;

  readonly totalSpent: number;
  readonly visits: number;
  readonly averageBasket: number;

  readonly firstVisit: string | null;

  readonly lastVisit: string | null;

  readonly usualItems: readonly MerchantUsualItem[];
}

export interface MerchantSlice {
  readonly merchantId: string;

  readonly name: string | null;

  readonly totalSpent: number;

  readonly visits: number;

  readonly averageBasket: number;
}

export interface NewMerchant {
  readonly merchantId: string;
  readonly name: string | null;

  readonly firstVisit: string;
}

export interface MerchantBreakdown {
  readonly from: string;
  readonly to: string;
  readonly currencyCode: string | null;

  readonly totalSpent: number;
  readonly receiptCount: number;
  readonly receiptsWithoutTotal: number;
  readonly receiptsWithoutMerchant: number;

  readonly merchantCount: number;

  readonly merchants: readonly MerchantSlice[];

  readonly newMerchants: readonly NewMerchant[];

  readonly newMerchantCount: number;
}

@Injectable({ providedIn: 'root' })
export class MerchantInsights {
  private readonly http = inject(HttpClient);
  private readonly period = inject(InsightsPeriod);

  /** `allHistory` omits the bounds, which the API reads as the merchant's whole history (spec §32). */
  get(merchantId: string, allHistory = false): Observable<MerchantSpending> {
    return this.http.get<MerchantSpending>(`${INSIGHTS_BASE}/merchants/${merchantId}`, {
      params: allHistory ? new HttpParams() : this.period.params(true),
    });
  }

  breakdown(): Observable<MerchantBreakdown> {
    return this.http.get<MerchantBreakdown>(`${INSIGHTS_BASE}/by-merchant`, {
      params: this.period.params(),
    });
  }
}
