import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const CATEGORIES_URL = '/api/admin/categories';
const RULES_URL = '/api/admin/rules';

export interface AdminCategory {
  readonly id: string;
  readonly key: string;
  readonly nameSv: string;
  readonly nameEn: string;
  readonly iconName: string;
  readonly colorHex: string;
  readonly sortOrder: number;
  readonly isActive: boolean;
}

export interface AdminCategoryRuleListQuery {
  readonly categoryId?: string;
  readonly search?: string;
  readonly page?: number;
  readonly pageSize?: number;
}

export interface AdminCategoryRule {
  readonly id: string;
  readonly categoryId: string;
  readonly categoryNameSv: string;
  readonly categoryNameEn: string;
  readonly matchType: string;
  readonly pattern: string;
  readonly priority: number;
  readonly timesApplied: number;
  readonly createdAtUtc: string;
}

export interface AdminCategoryRulePage {
  readonly rules: readonly AdminCategoryRule[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface SaveAdminCategoryRule {
  readonly categoryId: string;
  readonly matchType: string;
  readonly pattern: string;
  readonly priority?: number;
}

@Injectable({ providedIn: 'root' })
export class AdminRulesApi {
  private readonly http = inject(HttpClient);

  categories(): Observable<readonly AdminCategory[]> {
    return this.http.get<readonly AdminCategory[]>(CATEGORIES_URL);
  }

  rules(query: AdminCategoryRuleListQuery = {}): Observable<AdminCategoryRulePage> {
    let params = new HttpParams();

    if (query.categoryId) {
      params = params.set('categoryId', query.categoryId);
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

    return this.http.get<AdminCategoryRulePage>(RULES_URL, { params });
  }

  createRule(rule: SaveAdminCategoryRule): Observable<AdminCategoryRule> {
    return this.http.post<AdminCategoryRule>(RULES_URL, rule);
  }

  updateRule(id: string, rule: SaveAdminCategoryRule): Observable<AdminCategoryRule> {
    return this.http.put<AdminCategoryRule>(`${RULES_URL}/${id}`, rule);
  }

  deleteRule(id: string): Observable<void> {
    return this.http.delete<void>(`${RULES_URL}/${id}`);
  }
}
