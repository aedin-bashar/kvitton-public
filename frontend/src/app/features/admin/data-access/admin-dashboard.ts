import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const DASHBOARD_URL = '/api/admin/dashboard';

export interface AdminDashboardUsers {
  readonly total: number;
  readonly verified: number;
  readonly unverified: number;
  readonly lockedOut: number;
  readonly admins: number;
}

export interface AdminReceiptStatusTally {
  readonly status: string;
  readonly count: number;
}

export interface AdminDashboardReceipts {
  readonly total: number;
  readonly byStatus: readonly AdminReceiptStatusTally[];
}

export interface AdminDashboardQuota {
  readonly periodKey: string;
  readonly limitPages: number;
  readonly completedPages: number;
  readonly reservedPages: number;
  readonly remainingPages: number;
  readonly providerReportedExhausted: boolean;
  readonly usersWithUsage: number;
  readonly usersAtCap: number;
}

export interface AdminDashboardProcessing {
  readonly windowDays: number;
  readonly attempts: number;
  readonly succeeded: number;
  readonly failed: number;
  readonly failureRatePercent: number | null;
}

export interface AdminDashboardDataQuality {
  readonly confirmedReceipts: number;
  readonly inconsistentTotals: number;
  readonly correctedReceipts: number;
}

export interface AdminDashboardWorker {
  readonly name: string;
  readonly lastRunAtUtc: string | null;
  readonly lastRunSucceeded: boolean | null;
  readonly secondsSinceLastRun: number | null;
}

export interface AdminDashboardDay {
  readonly date: string;
  readonly processed: number;
  readonly failed: number;
}

export interface AdminDashboard {
  readonly generatedAtUtc: string;
  readonly startedAtUtc: string;
  readonly uptimeSeconds: number;
  readonly users: AdminDashboardUsers;
  readonly receipts: AdminDashboardReceipts;
  readonly quota: AdminDashboardQuota;
  readonly processing: AdminDashboardProcessing;
  readonly dataQuality: AdminDashboardDataQuality;
  readonly workers: readonly AdminDashboardWorker[];
  readonly dailyProcessing: readonly AdminDashboardDay[];
}

@Injectable({ providedIn: 'root' })
export class AdminDashboardApi {
  private readonly http = inject(HttpClient);

  get(): Observable<AdminDashboard> {
    return this.http.get<AdminDashboard>(DASHBOARD_URL);
  }
}
