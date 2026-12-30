import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { AdminDashboardWorker } from './admin-dashboard';

const HEALTH_URL = '/api/admin/health';

export interface AdminHealthTableSize {
  readonly tableName: string;
  readonly bytes: number;
}

export interface AdminHealthDatabase {
  readonly totalBytes: number;
  readonly imageStorageBytes: number;
  readonly largestTables: readonly AdminHealthTableSize[];
}

export interface AdminHealthMigrations {
  readonly isCurrent: boolean;
  readonly latestAppliedMigration: string | null;
  readonly pendingMigrations: readonly string[];
}

export interface AdminHealthAnalysisProvider {
  readonly provider: string;
  readonly azureEndpointConfigured: boolean;
  readonly azureApiKeyConfigured: boolean;
}

export interface AdminHealth {
  readonly generatedAtUtc: string;
  readonly startedAtUtc: string;
  readonly uptimeSeconds: number;
  readonly database: AdminHealthDatabase;
  readonly workers: readonly AdminDashboardWorker[];
  readonly migrations: AdminHealthMigrations;
  readonly analysisProvider: AdminHealthAnalysisProvider;
}

@Injectable({ providedIn: 'root' })
export class AdminHealthApi {
  private readonly http = inject(HttpClient);

  get(): Observable<AdminHealth> {
    return this.http.get<AdminHealth>(HEALTH_URL);
  }
}
