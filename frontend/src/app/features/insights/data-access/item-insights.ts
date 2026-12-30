import { InsightsPeriod } from './insights-period';
import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const INSIGHTS_BASE = '/api/insights';

export interface ItemSlice {
  readonly normalisedName: string;

  readonly label: string;

  readonly timesBought: number;

  readonly totalSpent: number;

  readonly firstUnitPrice: number | null;

  readonly latestUnitPrice: number | null;

  readonly priceChangePercent: number | null;
}

export interface ItemBreakdown {
  readonly from: string;

  readonly to: string;

  readonly currencyCode: string | null;

  readonly itemCount: number;
  readonly linesCounted: number;
  readonly linesWithoutTotal: number;

  readonly linesWithoutKey: number;

  readonly receiptsWithItems: number;

  readonly averageItemsPerReceipt: number | null;

  readonly averageItemPrice: number | null;

  readonly items: readonly ItemSlice[];
}

export interface ItemPricePoint {
  readonly date: string;

  readonly unitPrice: number;
}

export interface ItemPriceSeries {
  readonly merchantId: string;

  readonly name: string | null;

  readonly timesBought: number;
  readonly totalSpent: number;

  readonly firstUnitPrice: number | null;

  readonly latestUnitPrice: number | null;

  readonly lowestUnitPrice: number | null;

  readonly priceChangePercent: number | null;

  readonly points: readonly ItemPricePoint[];
}

export interface ItemPriceHistory {
  readonly normalisedName: string;

  readonly label: string | null;

  readonly currencyCode: string | null;

  readonly timesBought: number;

  readonly totalSpent: number;

  readonly purchasesWithoutUnitPrice: number;

  readonly purchasesWithoutMerchant: number;

  readonly firstPurchase: string | null;

  readonly latestPurchase: string | null;

  readonly firstUnitPrice: number | null;

  readonly latestUnitPrice: number | null;

  readonly lowestUnitPrice: number | null;

  readonly highestUnitPrice: number | null;

  readonly priceChangePercent: number | null;

  readonly merchants: readonly ItemPriceSeries[];
}

@Injectable({ providedIn: 'root' })
export class ItemInsights {
  private readonly http = inject(HttpClient);
  private readonly period = inject(InsightsPeriod);

  top(): Observable<ItemBreakdown> {
    return this.http.get<ItemBreakdown>(`${INSIGHTS_BASE}/items/top`, {
      params: this.period.params(),
    });
  }

  priceHistory(normalisedName: string): Observable<ItemPriceHistory> {
    return this.http.get<ItemPriceHistory>(`${INSIGHTS_BASE}/items/price-history`, {
      params: this.period.params(true).set('normalisedName', normalisedName),
    });
  }
}
