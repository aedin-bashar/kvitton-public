import { InsightsPeriod } from './insights-period';
import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const INSIGHTS_BASE = '/api/insights';

export interface CategorySlice {
  readonly categoryId: string | null;

  readonly key: string | null;
  readonly nameSv: string | null;
  readonly nameEn: string | null;
  readonly iconName: string | null;

  readonly colorHex: string | null;

  readonly totalSpent: number;

  readonly receiptCount: number;

  readonly sharePercentage: number | null;

  readonly previousTotalSpent: number;
  readonly previousReceiptCount: number;

  readonly changeAmount: number;

  readonly changePercentage: number | null;
}

export interface CategoryBreakdown {
  readonly from: string;
  readonly to: string;

  readonly previousFrom: string;
  readonly previousTo: string;

  readonly currencyCode: string | null;

  readonly totalSpent: number;

  readonly receiptCount: number;

  readonly receiptsWithoutTotal: number;

  readonly categories: readonly CategorySlice[];
}

@Injectable({ providedIn: 'root' })
export class CategoryInsights {
  private readonly http = inject(HttpClient);
  private readonly period = inject(InsightsPeriod);

  breakdown(): Observable<CategoryBreakdown> {
    return this.http.get<CategoryBreakdown>(`${INSIGHTS_BASE}/by-category`, {
      params: this.period.params(),
    });
  }
}
