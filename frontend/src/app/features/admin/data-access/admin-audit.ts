import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const AUDIT_URL = '/api/admin/audit';

export interface AdminAuditListQuery {
  readonly search?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export interface AdminAuditEntry {
  readonly id: string;
  readonly occurredAtUtc: string;
  readonly actorEmail: string;
  readonly action: string;
  readonly targetType: string;
  readonly targetId: string;
  readonly detail: string;
  readonly ipAddress: string | null;
}

export interface AdminAuditListPage {
  readonly entries: readonly AdminAuditEntry[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

@Injectable({ providedIn: 'root' })
export class AdminAuditApi {
  private readonly http = inject(HttpClient);

  list(query: AdminAuditListQuery = {}): Observable<AdminAuditListPage> {
    let params = new HttpParams();

    if (query.search) {
      params = params.set('search', query.search);
    }
    if (query.page !== undefined) {
      params = params.set('page', String(query.page));
    }
    if (query.pageSize !== undefined) {
      params = params.set('pageSize', String(query.pageSize));
    }

    return this.http.get<AdminAuditListPage>(AUDIT_URL, { params });
  }
}
