import { InsightsPeriod } from './insights-period';
import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const INSIGHTS_BASE = '/api/insights';

export interface VatRateSlice {
  readonly rate: number | null;

  readonly amount: number;

  readonly receiptCount: number;

  readonly lineCount: number;
}

export interface VatInsights {
  readonly from: string;

  readonly to: string;

  readonly businessOnly: boolean;

  readonly currencyCode: string | null;

  readonly totalVat: number;

  readonly tipTotal: number;

  readonly receiptCount: number;

  readonly receiptsWithVat: number;

  readonly receiptsWithBreakdown: number;

  readonly receiptsWithVatButNoBreakdown: number;

  readonly unbrokenTaxTotal: number;

  readonly rates: readonly VatRateSlice[];
}

@Injectable({ providedIn: 'root' })
export class VatInsightsApi {
  private readonly http = inject(HttpClient);
  private readonly period = inject(InsightsPeriod);

  report(businessOnly: boolean): Observable<VatInsights> {
    return this.http.get<VatInsights>(`${INSIGHTS_BASE}/vat`, {
      params: this.period.params().set('businessOnly', businessOnly),
    });
  }
}
