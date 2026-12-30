import { InsightsPeriod } from './insights-period';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';

const INSIGHTS_BASE = '/api/insights';

export type TrendGranularity = 'week' | 'month' | 'year';

export interface SpendingTrendPoint {
  readonly key: string;

  readonly from: string;

  readonly to: string;

  readonly totalSpent: number;

  readonly receiptCount: number;
  readonly receiptsWithoutTotal: number;

  readonly rollingThreeMonthAverage: number | null;

  readonly rollingTwelveMonthAverage: number | null;
}

export interface SpendingTrend {
  readonly granularity: TrendGranularity;
  readonly from: string;
  readonly to: string;

  readonly currencyCode: string | null;

  readonly points: readonly SpendingTrendPoint[];
}

export interface CalendarDay {
  readonly date: string;

  readonly totalSpent: number;

  readonly receiptCount: number;
  readonly receiptsWithoutTotal: number;
}

export interface CalendarInsights {
  readonly year: number;

  readonly month: number;

  readonly from: string;
  readonly to: string;
  readonly currencyCode: string | null;

  readonly days: readonly CalendarDay[];

  readonly mostCommonWeekday: string | null;

  readonly mostCommonHour: number | null;

  readonly receiptsWithoutTime: number;

  readonly daysWithoutPurchase: number;
}

@Injectable({ providedIn: 'root' })
export class SpendingInsights {
  private readonly http = inject(HttpClient);
  private readonly period = inject(InsightsPeriod);

  trend(granularity: TrendGranularity): Observable<SpendingTrend> {
    return this.http.get<SpendingTrend>(`${INSIGHTS_BASE}/spending-trend`, {
      params: this.trendParams(granularity),
    });
  }

  private trendParams(granularity: TrendGranularity): HttpParams {
    let params = new HttpParams().set('granularity', granularity);
    if (this.period.selected() !== null) params = params.set('end', this.period.range().to);
    if (!this.period.isMonth()) params = params.set('start', this.period.range().from);
    return params;
  }

  chartDays(): Observable<readonly CalendarDay[]> {
    if (this.period.isMonth()) return this.calendar().pipe(map((report) => report.days ?? []));
    return this.trend(this.period.selected() === 'threeMonths' ? 'week' : 'month').pipe(
      map((report) => report.points.map((point) => ({ ...point, date: point.from }))),
    );
  }

  calendar(): Observable<CalendarInsights> {
    const params =
      this.period.selected() === null
        ? new HttpParams()
        : new HttpParams().set('year', this.period.year()).set('month', this.period.monthNumber());
    return this.http.get<CalendarInsights>(`${INSIGHTS_BASE}/calendar`, { params });
  }
}
