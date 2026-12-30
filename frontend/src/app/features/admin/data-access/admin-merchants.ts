import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const MERCHANTS_URL = '/api/admin/merchants';

export interface AdminMerchantListQuery {
  readonly geocoding?: 'failed';
  readonly search?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export interface AdminMerchantSummary {
  readonly id: string;
  readonly canonicalName: string;
  readonly normalisedKey: string;
  readonly address: string | null;
  readonly postalCode: string | null;
  readonly city: string | null;
  readonly countryCode: string | null;
  readonly geocodeStatus: string;
  readonly latitude: number | null;
  readonly longitude: number | null;
  readonly geocodedAtUtc: string | null;
  readonly defaultCategoryId: string | null;
  readonly createdAtUtc: string;
  readonly receiptCount: number;
}

export interface AdminMerchantListPage {
  readonly merchants: readonly AdminMerchantSummary[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface CorrectMerchantAddress {
  readonly street?: string | null;
  readonly postalCode?: string | null;
  readonly city?: string | null;
  readonly countryCode?: string | null;
}

export interface MerchantMergeOutcome {
  readonly survivorId: string;
  readonly receiptsRepointed: number;
  readonly rulesRepointed: number;
}

@Injectable({ providedIn: 'root' })
export class AdminMerchantsApi {
  private readonly http = inject(HttpClient);

  list(query: AdminMerchantListQuery = {}): Observable<AdminMerchantListPage> {
    let params = new HttpParams();

    if (query.geocoding) {
      params = params.set('geocoding', query.geocoding);
    }
    if (query.search) {
      params = params.set('search', query.search);
    }
    if (query.page !== undefined) {
      params = params.set('page', String(query.page));
    }
    if (query.pageSize !== undefined) {
      params = params.set('pageSize', String(query.pageSize));
    }

    return this.http.get<AdminMerchantListPage>(MERCHANTS_URL, { params });
  }

  correctAddress(id: string, correction: CorrectMerchantAddress): Observable<void> {
    return this.http.put<void>(`${MERCHANTS_URL}/${id}`, correction);
  }

  merge(survivorId: string, duplicateId: string): Observable<MerchantMergeOutcome> {
    return this.http.post<MerchantMergeOutcome>(`${MERCHANTS_URL}/merge`, {
      survivorId,
      duplicateId,
    });
  }
}
