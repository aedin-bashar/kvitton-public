import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { CategoryRules, LearnedRule } from './category-rules';

const rule: LearnedRule = {
  id: 'r-1',
  merchant: 'ICA Maxi Sickla',
  merchantKey: 'ica maxi sickla',
  categoryId: 'c-1',
  categoryNameSv: 'Livsmedel',
  categoryNameEn: 'Groceries',
  categoryColorHex: '#0d9488',
  categoryIconName: 'shopping-cart',
  timesApplied: 47,
  createdAtUtc: '2026-08-27T09:00:00+00:00',
};

describe('CategoryRules', () => {
  let rules: CategoryRules;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    rules = TestBed.inject(CategoryRules);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for the list with a plain GET', () => {
    const answers: (readonly LearnedRule[])[] = [];

    rules.list().subscribe((answer) => answers.push(answer));

    const request = http.expectOne('/api/category-rules');
    expect(request.request.method).toBe('GET');

    request.flush([rule]);

    expect(answers).toEqual([[rule]]);
  });

  it('deletes a rule by id with a DELETE', () => {
    let done = false;

    rules.remove('r-1').subscribe(() => (done = true));

    const request = http.expectOne('/api/category-rules/r-1');
    expect(request.request.method).toBe('DELETE');

    request.flush(null, { status: 204, statusText: 'No Content' });

    expect(done).toBe(true);
  });
});
