import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const USERS_URL = '/api/admin/users';

export type AdminUserSort = 'email' | 'newest' | 'pagesUsed';

export interface AdminUserListQuery {
  readonly search?: string;
  readonly verified?: boolean;
  readonly locked?: boolean;
  readonly role?: 'user' | 'admin';
  readonly sort?: AdminUserSort;
  readonly page?: number;
  readonly pageSize?: number;
}

export interface AdminUserSummary {
  readonly id: string;
  readonly email: string;
  readonly emailVerified: boolean;
  readonly lockedOut: boolean;
  readonly lockoutEndsAtUtc: string | null;
  readonly roles: readonly string[];
  readonly createdAtUtc: string | null;
  readonly pagesUsed: number;
  readonly effectiveCap: number;
  readonly receiptCount: number;
}

export interface AdminUserListPage {
  readonly users: readonly AdminUserSummary[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface AdminUserProfile {
  readonly displayName: string;
  readonly languageCode: string;
  readonly currencyCode: string;
  readonly homeCity: string | null;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
}

export interface AdminUserQuota {
  readonly periodKey: string;
  readonly capOverride: number | null;
  readonly bonusPages: number;
  readonly pagesUsed: number;
  readonly pagesReserved: number;
  readonly effectiveCap: number;
  readonly pagesRemaining: number;
}

export interface AdminUserReceiptStatusTally {
  readonly status: string;
  readonly count: number;
}

export interface AdminUserReceipts {
  readonly total: number;
  readonly byStatus: readonly AdminUserReceiptStatusTally[];
}

export interface AdminUserDetail {
  readonly id: string;
  readonly email: string;
  readonly emailVerified: boolean;
  readonly lockedOut: boolean;
  readonly lockoutEndsAtUtc: string | null;
  readonly failedAccessAttempts: number;
  readonly roles: readonly string[];
  readonly profile: AdminUserProfile | null;
  readonly quota: AdminUserQuota;
  readonly receipts: AdminUserReceipts;
}

@Injectable({ providedIn: 'root' })
export class AdminUsersApi {
  private readonly http = inject(HttpClient);

  list(query: AdminUserListQuery = {}): Observable<AdminUserListPage> {
    let params = new HttpParams();

    if (query.search) {
      params = params.set('search', query.search);
    }
    if (query.verified !== undefined) {
      params = params.set('verified', String(query.verified));
    }
    if (query.locked !== undefined) {
      params = params.set('locked', String(query.locked));
    }
    if (query.role) {
      params = params.set('role', query.role);
    }
    if (query.sort) {
      params = params.set('sort', query.sort);
    }
    if (query.page !== undefined) {
      params = params.set('page', String(query.page));
    }
    if (query.pageSize !== undefined) {
      params = params.set('pageSize', String(query.pageSize));
    }

    return this.http.get<AdminUserListPage>(USERS_URL, { params });
  }

  get(id: string): Observable<AdminUserDetail> {
    return this.http.get<AdminUserDetail>(`${USERS_URL}/${id}`);
  }

  setQuotaCap(id: string, capOverride: number | null): Observable<AdminUserQuota> {
    return this.http.put<AdminUserQuota>(`${USERS_URL}/${id}/quota-cap`, { capOverride });
  }

  grantBonusPages(id: string, pages: number): Observable<AdminUserQuota> {
    return this.http.post<AdminUserQuota>(`${USERS_URL}/${id}/bonus-pages`, { pages });
  }

  lock(id: string): Observable<void> {
    return this.http.post<void>(`${USERS_URL}/${id}/lock`, {});
  }

  unlock(id: string): Observable<void> {
    return this.http.post<void>(`${USERS_URL}/${id}/unlock`, {});
  }

  setRoles(id: string, roles: readonly string[]): Observable<void> {
    return this.http.put<void>(`${USERS_URL}/${id}/roles`, { roles });
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${USERS_URL}/${id}`);
  }
}
