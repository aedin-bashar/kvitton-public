import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const RECEIPTS_BASE = '/api/receipts';

export const RECEIPT_PAGE_SIZE = 25;

export type ReceiptSortColumn =
  'merchant' | 'amount' | 'currency' | 'address' | 'purchaseDate' | 'status' | 'uploaded';
export type ReceiptListOrder =
  'newest' | 'oldest' | `${Exclude<ReceiptSortColumn, 'uploaded'>}-${'asc' | 'desc'}`;

export interface ReceiptReanalysis {
  readonly eligible: boolean;
  readonly reasons: readonly string[];
  readonly analysisRevision: number;
  readonly targetRevision: number;
  readonly analyzedAtUtc: string | null;
}

export interface ReceiptListItem {
  readonly reanalysis?: ReceiptReanalysis | null;
  readonly id: string;
  readonly status: string;
  readonly waitingReason: string | null;
  readonly failureReason: string | null;
  readonly nextAutomaticRetryAtUtc: string | null;

  readonly uploadedAtUtc: string;
  readonly merchantAddress?: string | null;
  readonly purchaseDate?: string | null;
  readonly purchaseTime?: string | null;
  readonly merchantName: string | null;
  readonly totalAmount: number | null;
  readonly currencyCode: string | null;
  readonly categoryNameSv?: string | null;
  readonly categoryNameEn?: string | null;
}

export interface ReceiptListPage {
  readonly items: readonly ReceiptListItem[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface ReceiptField<T> {
  readonly value: T;
  readonly confidence: number | null;
  readonly originalText: string | null;
  readonly wasUserCorrected: boolean;
}

export interface ReceiptItem {
  readonly id: string;
  readonly description: string;
  readonly quantity: number | null;
  readonly unitPrice: number | null;
  readonly totalPrice: number | null;
  readonly vatRate: number | null;
  readonly productCode: string | null;
  readonly confidence: number | null;
  readonly sortOrder: number;
  readonly wasUserCorrected: boolean;
}

export interface ReceiptDuplicate {
  readonly matchedReceiptId: string;
  readonly matchKind: string;
  readonly score: number;
  readonly detectedAtUtc: string;
  readonly resolution: string;
  readonly resolvedAtUtc: string | null;
}

export interface ReceiptCategory {
  readonly id: string;
  readonly key: string;
  readonly nameSv: string;
  readonly nameEn: string;
  readonly iconName: string;
  readonly colorHex: string;
}

export interface ReceiptTotalsCheck {
  readonly status: string;
  readonly expectedTotal: number | null;
  readonly difference: number | null;
}

export interface Receipt {
  readonly reanalysis?: ReceiptReanalysis | null;
  readonly id: string;
  readonly status: string;
  readonly waitingReason: string | null;
  readonly failureReason: string | null;
  readonly waitingSinceUtc: string | null;
  readonly nextAutomaticRetryAtUtc: string | null;
  readonly uploadedAtUtc: string;
  readonly updatedAtUtc: string;
  readonly confirmedAtUtc: string | null;

  readonly currencyCode: string | null;

  readonly merchant: ReceiptField<string> | null;

  readonly merchantId: string | null;

  readonly merchantAddress?: string | null;

  readonly transactionDate: ReceiptField<string> | null;

  readonly transactionTime: ReceiptField<string> | null;

  readonly subtotal: ReceiptField<number> | null;
  readonly totalTax: ReceiptField<number> | null;
  readonly tip: ReceiptField<number> | null;
  readonly total: ReceiptField<number> | null;

  readonly totalsCheck: ReceiptTotalsCheck;
  readonly items: readonly ReceiptItem[];
  readonly duplicates: readonly ReceiptDuplicate[];

  readonly category: ReceiptCategory | null;
}

export interface ReceiptItemCorrection {
  readonly id: string | null;
  readonly description: string | null;
  readonly quantity: number | null;
  readonly unitPrice: number | null;
  readonly totalPrice: number | null;
  readonly vatRate: number | null;
  readonly productCode: string | null;
}

export interface ReceiptCorrections {
  readonly merchant: string | null;
  readonly transactionDate: string | null;
  readonly transactionTime: string | null;
  readonly currencyCode: string | null;
  readonly subtotal: number | null;
  readonly totalTax: number | null;
  readonly tip: number | null;
  readonly total: number | null;
  readonly items: readonly ReceiptItemCorrection[];
}

export interface DuplicateResolutionRequest {
  readonly matchedReceiptId: string;
  readonly resolution: string;
}

export interface CategoryCorrectionResult {
  readonly ruleLearned: boolean;
}

export interface ReceiptListQuery {
  readonly from?: string | null;
  readonly to?: string | null;
  readonly status: string | null;

  readonly category: string | null;

  readonly merchant?: string | null;

  /** Free text: merchant name, item or amount, two characters or more. */
  readonly search?: string | null;

  readonly order: ReceiptListOrder;

  readonly page: number;

  readonly pageSize?: number;
}

@Injectable({ providedIn: 'root' })
export class Receipts {
  private readonly http = inject(HttpClient);

  list(query: ReceiptListQuery): Observable<ReceiptListPage> {
    let params = new HttpParams()
      .set('order', query.order)
      .set('page', query.page)
      .set('pageSize', query.pageSize ?? RECEIPT_PAGE_SIZE);

    if (query.status !== null) {
      params = params.set('status', query.status);
    }

    if (query.category !== null) {
      params = params.set('category', query.category);
    }

    if (query.from && query.to) params = params.set('from', query.from).set('to', query.to);
    if (query.merchant) {
      params = params.set('merchant', query.merchant);
    }

    if (query.search) {
      params = params.set('q', query.search);
    }

    return this.http.get<ReceiptListPage>(RECEIPTS_BASE, { params });
  }

  get(receiptId: string): Observable<Receipt> {
    return this.http.get<Receipt>(`${RECEIPTS_BASE}/${receiptId}`);
  }

  image(receiptId: string): Observable<Blob> {
    return this.http.get(`${RECEIPTS_BASE}/${receiptId}/image`, { responseType: 'blob' });
  }

  update(receiptId: string, corrections: ReceiptCorrections): Observable<void> {
    return this.http.put<void>(`${RECEIPTS_BASE}/${receiptId}/extracted-data`, corrections);
  }

  reanalyze(receiptId: string): Observable<void> {
    return this.http.post<void>(`${RECEIPTS_BASE}/${receiptId}/reanalyze`, null);
  }

  correctCategory(receiptId: string, categoryId: string): Observable<CategoryCorrectionResult> {
    return this.http.put<CategoryCorrectionResult>(`${RECEIPTS_BASE}/${receiptId}/category`, {
      categoryId,
    });
  }

  resolveDuplicate(receiptId: string, request: DuplicateResolutionRequest): Observable<void> {
    return this.http.post<void>(`${RECEIPTS_BASE}/${receiptId}/duplicate-resolution`, request);
  }

  thumbnail(receiptId: string): Observable<Blob> {
    return this.http.get(`${RECEIPTS_BASE}/${receiptId}/thumbnail`, { responseType: 'blob' });
  }

  remove(receiptId: string): Observable<void> {
    return this.http.delete<void>(`${RECEIPTS_BASE}/${receiptId}`);
  }
}
