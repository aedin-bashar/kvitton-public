import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { AdminDashboardQuota } from './admin-dashboard';

const QUOTA_URL = '/api/admin/quota';

export interface AdminQuotaUser {
  readonly userId: string;
  readonly email: string;
  readonly roles: readonly string[];
  readonly pagesUsed: number;
  readonly pagesReserved: number;
  readonly capOverride: number | null;
  readonly bonusPages: number;
  readonly effectiveCap: number;
  readonly waitingCount: number;
}

export interface AdminQuotaWaiting {
  readonly receiptId: string;
  readonly userId: string;
  readonly email: string;
  readonly waitingSinceUtc: string;
  readonly waitingReason: string;
  readonly nextAutomaticRetryAtUtc: string | null;
}

export interface AdminQuota {
  readonly global: AdminDashboardQuota;
  readonly users: readonly AdminQuotaUser[];
  readonly waitingQueue: readonly AdminQuotaWaiting[];
}

@Injectable({ providedIn: 'root' })
export class AdminQuotaApi {
  private readonly http = inject(HttpClient);

  get(): Observable<AdminQuota> {
    return this.http.get<AdminQuota>(QUOTA_URL);
  }
}
