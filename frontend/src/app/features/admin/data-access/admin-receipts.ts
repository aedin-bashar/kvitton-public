import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const RECEIPTS_URL = '/api/admin/receipts';

export interface AdminReceiptListQuery {
  readonly status?: string;
  readonly userId?: string;
  readonly order?: 'newest' | 'oldest';
  readonly page?: number;
  readonly pageSize?: number;
}

export interface AdminReceiptSummary {
  readonly id: string;
  readonly userId: string;
  readonly email: string;
  readonly status: string;
  readonly waitingReason: string | null;
  readonly failureReason: string | null;
  readonly nextAutomaticRetryAtUtc: string | null;
  readonly lastProcessingAttemptAtUtc: string | null;
  readonly processingAttemptCount: number;
  readonly merchantName: string | null;
  readonly totalAmount: number | null;
  readonly currencyCode: string | null;
  readonly transactionDate: string | null;
  readonly uploadedAtUtc: string;
  readonly updatedAtUtc: string;
}

export interface AdminReceiptListPage {
  readonly receipts: readonly AdminReceiptSummary[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

@Injectable({ providedIn: 'root' })
export class AdminReceiptsApi {
  private readonly http = inject(HttpClient);

  list(query: AdminReceiptListQuery = {}): Observable<AdminReceiptListPage> {
    let params = new HttpParams();

    if (query.status) {
      params = params.set('status', query.status);
    }
    if (query.userId) {
      params = params.set('userId', query.userId);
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

    return this.http.get<AdminReceiptListPage>(RECEIPTS_URL, { params });
  }

  requeue(id: string): Observable<void> {
    return this.http.post<void>(`${RECEIPTS_URL}/${id}/requeue`, {});
  }
}
