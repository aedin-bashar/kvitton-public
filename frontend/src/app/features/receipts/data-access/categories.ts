import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const CATEGORIES_BASE = '/api/categories';

export interface Category {
  readonly id: string;
  readonly key: string;
  readonly nameSv: string;
  readonly nameEn: string;
  readonly iconName: string;
  readonly colorHex: string;
  readonly isSystem: boolean;
  readonly isActive: boolean;
}

export interface CategoryEdit {
  readonly nameSv: string;
  readonly nameEn: string;
  readonly iconName: string;
  readonly colorHex: string;

  readonly isActive?: boolean;
}

@Injectable({ providedIn: 'root' })
export class Categories {
  private readonly http = inject(HttpClient);

  list(): Observable<readonly Category[]> {
    return this.http.get<readonly Category[]>(CATEGORIES_BASE);
  }

  listForManagement(): Observable<readonly Category[]> {
    return this.http.get<readonly Category[]>(CATEGORIES_BASE, {
      params: { includeRetired: 'true' },
    });
  }

  create(edit: CategoryEdit): Observable<Category> {
    return this.http.post<Category>(CATEGORIES_BASE, edit);
  }

  update(id: string, edit: CategoryEdit): Observable<Category> {
    return this.http.put<Category>(`${CATEGORIES_BASE}/${id}`, edit);
  }
}

export function categoryName(
  category: { readonly nameSv: string; readonly nameEn: string },
  language: string,
): string {
  return language === 'sv' ? category.nameSv : category.nameEn;
}
