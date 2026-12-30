import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const PROCESSING_URL = '/api/admin/processing-attempts';

export interface AdminProcessingAttemptQuery {
  readonly outcome?: string;
  readonly receiptId?: string;
  readonly from?: string;
  readonly to?: string;
  readonly order?: 'newest' | 'oldest';
  readonly page?: number;
  readonly pageSize?: number;
}

export interface AdminProcessingAttempt {
  readonly receiptId: string;
  readonly attemptNumber: number;
  readonly outcome: string;
  readonly startedAtUtc: string;
  readonly finishedAtUtc: string | null;
  readonly durationMs: number | null;
  readonly providerOperationId: string | null;
  readonly errorCode: string | null;
  readonly quotaReservationId: string | null;
}

export interface AdminProcessingLogSummary {
  readonly windowAttempts: number;
  readonly succeeded: number;
  readonly quotaExhausted: number;
  readonly technicalFailures: number;
  readonly successRatePercent: number | null;
}

export interface AdminProcessingAttemptPage {
  readonly attempts: readonly AdminProcessingAttempt[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
  readonly summary: AdminProcessingLogSummary;
}

@Injectable({ providedIn: 'root' })
export class AdminProcessingApi {
  private readonly http = inject(HttpClient);

  list(query: AdminProcessingAttemptQuery = {}): Observable<AdminProcessingAttemptPage> {
    let params = new HttpParams();

    if (query.outcome) {
      params = params.set('outcome', query.outcome);
    }
    if (query.receiptId) {
      params = params.set('receiptId', query.receiptId);
    }
    if (query.from) {
      params = params.set('from', query.from);
    }
    if (query.to) {
      params = params.set('to', query.to);
    }
    if (query.order) {
      params = params.set('order', query.order);
    }
    if (query.page !== undefined) {
      params = params.set('page', String(query.page));
    }
    if (query.pageSize !== undefined) {
      params = params.set('pageSize', String(query.pageSize));
    }

    return this.http.get<AdminProcessingAttemptPage>(PROCESSING_URL, { params });
  }
}
