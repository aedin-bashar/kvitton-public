import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const CATEGORY_RULES_BASE = '/api/category-rules';

export interface LearnedRule {
  readonly id: string;
  readonly merchant: string | null;
  readonly merchantKey: string;
  readonly categoryId: string;
  readonly categoryNameSv: string;
  readonly categoryNameEn: string;
  readonly categoryColorHex: string;
  readonly categoryIconName: string;

  readonly timesApplied: number;

  readonly createdAtUtc: string;
}

@Injectable({ providedIn: 'root' })
export class CategoryRules {
  private readonly http = inject(HttpClient);

  list(): Observable<readonly LearnedRule[]> {
    return this.http.get<readonly LearnedRule[]>(CATEGORY_RULES_BASE);
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`${CATEGORY_RULES_BASE}/${id}`);
  }
}
