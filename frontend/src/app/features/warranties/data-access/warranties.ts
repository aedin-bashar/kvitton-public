import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const WARRANTIES_BASE = '/api/warranties';
const RETURNS_BASE = '/api/returns';

export interface Warranty {
  readonly id: string;

  readonly receiptId: string;

  readonly receiptItemId: string | null;

  readonly productName: string;

  readonly warrantyMonths: number;

  readonly purchaseDate: string;

  readonly expiresOn: string;

  readonly note: string | null;

  readonly daysUntilExpiry: number;

  readonly hasExpired: boolean;
}

export interface OpenReturn {
  readonly receiptId: string;

  readonly merchantName: string | null;

  readonly purchaseDate: string;

  readonly totalAmount: number | null;

  readonly currencyCode: string | null;

  readonly returnDeadline: string;

  readonly daysRemaining: number;
}

@Injectable({ providedIn: 'root' })
export class WarrantiesApi {
  private readonly http = inject(HttpClient);

  list(): Observable<readonly Warranty[]> {
    return this.http.get<readonly Warranty[]>(WARRANTIES_BASE);
  }

  openReturns(): Observable<readonly OpenReturn[]> {
    return this.http.get<readonly OpenReturn[]>(`${RETURNS_BASE}/open`);
  }
}
