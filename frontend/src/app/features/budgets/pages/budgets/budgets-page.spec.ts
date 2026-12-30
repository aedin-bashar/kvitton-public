import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { By } from '@angular/platform-browser';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { Category } from '../../../receipts/data-access/categories';
import { Budget, BudgetProgress } from '../../data-access/budgets';
import { BudgetForm } from '../../budget-form';
import { BudgetsPage } from './budgets-page';

function progress(over: Partial<BudgetProgress> = {}): BudgetProgress {
  return {
    periodStart: '2026-07-01',
    periodEndExclusive: '2026-08-01',
    limit: 5000,
    spent: 4280,
    remaining: 720,
    fractionUsed: 0.856,
    daysElapsed: 28,
    daysRemaining: 3,
    projected: 5100,
    projectedOverspend: 100,
    isOverBudget: false,
    isProjectedToExceed: true,
    ...over,
  };
}

function budget(over: Partial<Budget> = {}): Budget {
  return {
    id: 'b-total',
    categoryId: null,
    periodType: 'monthly',
    amountLimit: 5000,
    currencyCode: 'SEK',
    startDate: '2026-01-01',
    isActive: true,
    progress: progress(),
    ...over,
  };
}

const categories: readonly Category[] = [
  {
    id: 'c-food',
    key: 'groceries',
    nameSv: 'Livsmedel',
    nameEn: 'Groceries',
    iconName: 'shopping-cart',
    colorHex: '#0d9488',
    isSystem: true,
    isActive: true,
  },
  {
    id: 'c-rest',
    key: 'dining',
    nameSv: 'Restaurang',
    nameEn: 'Dining',
    iconName: 'utensils',
    colorHex: '#6366f1',
    isSystem: true,
    isActive: true,
  },
  {
    id: 'c-fuel',
    key: 'fuel',
    nameSv: 'Drivmedel',
    nameEn: 'Fuel',
    iconName: 'fuel',
    colorHex: '#f59e0b',
    isSystem: true,
    isActive: true,
  },
];

const food = budget({
  id: 'b-food',
  categoryId: 'c-food',
  amountLimit: 2000,
  progress: progress({
    limit: 2000,
    spent: 1842,
    remaining: 158,
    fractionUsed: 0.921,
    isOverBudget: false,
    isProjectedToExceed: true,
  }),
});

const restaurant = budget({
  id: 'b-rest',
  categoryId: 'c-rest',
  amountLimit: 600,
  progress: progress({
    limit: 600,
    spent: 751,
    remaining: -151,
    fractionUsed: 1.25,
    isOverBudget: true,
    isProjectedToExceed: true,
  }),
});

const fuel = budget({
  id: 'b-fuel',
  categoryId: 'c-fuel',
  amountLimit: 1500,
  progress: progress({
    limit: 1500,
    spent: 989,
    remaining: 511,
    fractionUsed: 0.659,
    daysRemaining: 10,
    isOverBudget: false,
    isProjectedToExceed: false,
  }),
});

describe('the budgets view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();

    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  function settle(
    budgets: readonly Budget[],
    cats: readonly Category[] = categories,
    currencyCode = 'SEK',
  ): void {
    http.expectOne('/api/budgets').flush(budgets);
    http.expectOne((request) => request.url === '/api/categories').flush(cats);
    http.expectOne('/api/me/profile').flush({
      displayName: null,
      emailVerified: false,
      languageCode: 'sv',
      currencyCode,
      homeCity: null,
    });
  }

  async function render(
    budgets: readonly Budget[],
    cats: readonly Category[] = categories,
  ): Promise<ComponentFixture<BudgetsPage>> {
    const fixture = TestBed.createComponent(BudgetsPage);
    fixture.detectChanges();
    settle(budgets, cats);
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<BudgetsPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  function button(fixture: ComponentFixture<BudgetsPage>, label: string): HTMLButtonElement {
    return [...fixture.nativeElement.querySelectorAll('button')].find(
      (candidate) => (candidate as HTMLElement).textContent?.trim() === label,
    ) as HTMLButtonElement;
  }

  function openAdd(fixture: ComponentFixture<BudgetsPage>): void {
    (
      fixture.nativeElement.querySelector('button[aria-label="Ny budget"]') as HTMLButtonElement
    ).click();
    fixture.detectChanges();
  }

  function typeAmount(fixture: ComponentFixture<BudgetsPage>, value: string): void {
    const amount = fixture.nativeElement.querySelector('#budget-amount') as HTMLInputElement;
    amount.value = value;
    amount.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  it('shows the household total and each category budget', async () => {
    const fixture = await render([budget(), food, fuel]);
    const body = text(fixture);

    expect(body).toContain('juli totalt');
    expect(body).toContain('4 280');
    expect(body).toContain('av 5 000 kr');
    expect(body).toContain('720 kr kvar · 3 dagar återstår');
    expect(body).toContain('Livsmedel');
    expect(body).toContain('1 842 / 2 000');
    expect(body).toContain('Drivmedel');
    expect(body).toContain('511 kr kvar · går att hålla');
  });

  it('marks an overspent budget in red with the amount over budget', async () => {
    const fixture = await render([budget(), restaurant]);

    expect(text(fixture)).toContain('151 kr över budget');

    const overBar = fixture.nativeElement.querySelector('.progress > i.is-over') as HTMLElement;
    expect(overBar).not.toBeNull();
    expect(overBar.style.width).toBe('100%');
  });

  it('warns when the month is projected to land over budget', async () => {
    const fixture = await render([budget(), fuel]);

    expect(text(fixture)).toContain(
      'I nuvarande takt landar juli på 5 100 kr — 100 kr över budget.',
    );
  });

  it('shows an empty state with an action when there are no budgets', async () => {
    const fixture = await render([]);

    expect(text(fixture)).toContain('Inga budgetar än');
    expect(button(fixture, 'Skapa en budget')).toBeTruthy();
  });

  it('offers a retry when the read fails', async () => {
    const fixture = TestBed.createComponent(BudgetsPage);
    fixture.detectChanges();

    http.expectOne((request) => request.url === '/api/categories').flush(categories);
    http.expectOne('/api/me/profile').flush({
      displayName: null,
      emailVerified: false,
      languageCode: 'sv',
      currencyCode: 'SEK',
      homeCity: null,
    });
    http.expectOne('/api/budgets').flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Något gick fel.');

    button(fixture, 'Försök igen').click();
    settle([budget()]);
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('juli totalt');
  });

  it('creates a budget from the header action and re-reads the list', async () => {
    const fixture = await render([budget()]);

    openAdd(fixture);
    typeAmount(fixture, '2500');

    button(fixture, 'Spara').click();

    const post = http.expectOne('/api/budgets');
    expect(post.request.method).toBe('POST');
    expect(post.request.body.periodType).toBe('monthly');
    expect(post.request.body.categoryId).toBeNull();
    expect(post.request.body.amountLimit).toBe(2500);
    expect(post.request.body.currencyCode).toBe('SEK');
    expect(post.request.body.startDate).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    post.flush(budget({ id: 'b-new', categoryId: null, amountLimit: 2500 }));

    settle([budget()]);
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.debugElement.query(By.directive(BudgetForm))).toBeNull();
  });

  it('edits a budget and sends the new limit with a PUT', async () => {
    const fixture = await render([budget(), food]);

    fixture.nativeElement.querySelectorAll('button')[2].click();
    fixture.detectChanges();
    await fixture.whenStable();

    expect(text(fixture)).toContain('Redigera budget');

    typeAmount(fixture, '2200');

    button(fixture, 'Spara').click();

    const put = http.expectOne('/api/budgets/b-food');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({
      categoryId: 'c-food',
      periodType: 'monthly',
      amountLimit: 2200,
    });
    put.flush(food);

    settle([budget(), food]);
    await fixture.whenStable();
  });

  it('deletes a budget only after a second tap', async () => {
    const fixture = await render([budget(), food]);

    fixture.nativeElement.querySelectorAll('button')[2].click();
    fixture.detectChanges();
    await fixture.whenStable();

    button(fixture, 'Ta bort budget').click();
    fixture.detectChanges();
    http.expectNone('/api/budgets/b-food');

    button(fixture, 'Tryck igen för att ta bort').click();

    const del = http.expectOne('/api/budgets/b-food');
    expect(del.request.method).toBe('DELETE');
    del.flush(null, { status: 204, statusText: 'No Content' });

    settle([budget()]);
    await fixture.whenStable();
  });

  it('says it in English too', async () => {
    const fixture = await render([budget(), restaurant]);

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('July total');
    expect(body).toContain('of 5,000 kr');
    expect(body).toContain('151 kr over budget');
  });
});
