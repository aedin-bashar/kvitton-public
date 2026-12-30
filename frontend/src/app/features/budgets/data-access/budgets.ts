import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const BUDGETS_BASE = '/api/budgets';

export type BudgetPeriodType = 'monthly' | 'weekly';

export interface BudgetProgress {
  readonly periodStart: string;

  readonly periodEndExclusive: string;

  readonly limit: number;

  readonly spent: number;

  readonly remaining: number;

  readonly fractionUsed: number;

  readonly daysElapsed: number;

  readonly daysRemaining: number;

  readonly projected: number;

  readonly projectedOverspend: number;

  readonly isOverBudget: boolean;

  readonly isProjectedToExceed: boolean;
}

export interface Budget {
  readonly id: string;

  readonly categoryId: string | null;

  readonly periodType: BudgetPeriodType;

  readonly amountLimit: number;

  readonly currencyCode: string;

  readonly startDate: string;

  readonly isActive: boolean;

  readonly progress: BudgetProgress;
}

export interface NewBudget {
  readonly categoryId: string | null;
  readonly periodType: BudgetPeriodType;
  readonly amountLimit: number;

  readonly currencyCode: string;

  readonly startDate: string;
}

export interface BudgetEdit {
  readonly categoryId: string | null;
  readonly periodType: BudgetPeriodType;
  readonly amountLimit: number;
}

@Injectable({ providedIn: 'root' })
export class BudgetsApi {
  private readonly http = inject(HttpClient);

  list(): Observable<readonly Budget[]> {
    return this.http.get<readonly Budget[]>(BUDGETS_BASE);
  }

  create(budget: NewBudget): Observable<Budget> {
    return this.http.post<Budget>(BUDGETS_BASE, budget);
  }

  update(id: string, edit: BudgetEdit): Observable<Budget> {
    return this.http.put<Budget>(`${BUDGETS_BASE}/${id}`, edit);
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`${BUDGETS_BASE}/${id}`);
  }
}
