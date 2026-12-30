import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const SEARCH_URL = '/api/search';

export interface MerchantHit {
  readonly merchantId: string;

  readonly name: string;

  readonly city: string | null;

  readonly visits: number;

  readonly totalSpent: number;

  readonly currencyCode: string | null;

  readonly lastVisit: string | null;
}

export interface ItemHit {
  readonly receiptId: string;

  readonly description: string;

  readonly merchantName: string | null;

  readonly date: string | null;

  readonly unitPrice: number | null;

  readonly totalPrice: number | null;

  readonly currencyCode: string | null;
}

export interface ReceiptHit {
  readonly receiptId: string;

  readonly merchantName: string | null;

  readonly status: string;

  readonly date: string | null;

  readonly total: number;

  readonly currencyCode: string | null;
}

export interface SearchResults {
  readonly query: string;

  readonly merchants: readonly MerchantHit[];
  readonly moreMerchants: boolean;

  readonly items: readonly ItemHit[];
  readonly moreItems: boolean;

  readonly receipts: readonly ReceiptHit[];
  readonly moreReceipts: boolean;
}

@Injectable({ providedIn: 'root' })
export class SearchApi {
  private readonly http = inject(HttpClient);

  search(query: string): Observable<SearchResults> {
    return this.http.get<SearchResults>(SEARCH_URL, {
      params: new HttpParams().set('q', query),
    });
  }
}
