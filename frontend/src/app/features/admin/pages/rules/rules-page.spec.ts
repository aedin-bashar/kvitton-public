import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { AdminCategory, AdminCategoryRule } from '../../data-access/admin-rules';
import { RulesPage } from './rules-page';

const category: AdminCategory = {
  id: 'cat-1',
  key: 'groceries',
  nameSv: 'Livsmedel',
  nameEn: 'Groceries',
  iconName: 'cart',
  colorHex: '#16a34a',
  sortOrder: 1,
  isActive: true,
};

function rule(over: Partial<AdminCategoryRule> = {}): AdminCategoryRule {
  return {
    id: 'r-1',
    categoryId: 'cat-1',
    categoryNameSv: 'Livsmedel',
    categoryNameEn: 'Groceries',
    matchType: 'MerchantContains',
    pattern: 'ICA',
    priority: 0,
    timesApplied: 412,
    createdAtUtc: '2026-01-01T00:00:00Z',
    ...over,
  };
}

describe('the admin categories and rules view', () => {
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

  async function render(rules: readonly AdminCategoryRule[]): Promise<ComponentFixture<RulesPage>> {
    const fixture = TestBed.createComponent(RulesPage);
    fixture.detectChanges();

    http.expectOne('/api/admin/categories').flush([category]);
    http
      .expectOne((req) => req.url === '/api/admin/rules')
      .flush({
        rules,
        page: 1,
        pageSize: 100,
        totalCount: rules.length,
      });

    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<RulesPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('shows the system categories and the rule table with TimesApplied', async () => {
    const fixture = await render([rule()]);

    const body = text(fixture);
    expect(body).toContain('Livsmedel');
    expect(body).toContain('ICA');
    expect(body).toContain('412');
  });

  it('shows category names in the reader’s language', async () => {
    TestBed.inject(TranslationService).use('en');
    const fixture = await render([rule()]);

    const body = text(fixture);
    expect(body).toContain('Groceries');
    expect(body).not.toContain('Livsmedel');
  });

  it('creating a rule POSTs the form and reloads', async () => {
    const fixture = await render([]);

    const newButton = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.trim() === '+ Ny regel',
    ) as HTMLButtonElement;
    newButton.click();
    fixture.detectChanges();

    const patternInput = fixture.nativeElement.querySelector('#new-pattern') as HTMLInputElement;
    patternInput.value = 'Lidl';
    patternInput.dispatchEvent(new Event('change'));

    const saveButton = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.trim() === 'Spara',
    ) as HTMLButtonElement;
    saveButton.click();

    const req = http.expectOne('/api/admin/rules');
    expect(req.request.method).toBe('POST');
    expect(req.request.body.pattern).toBe('Lidl');
    req.flush(rule({ pattern: 'Lidl' }));

    http.expectOne('/api/admin/categories').flush([category]);
    http
      .expectOne((r) => r.url === '/api/admin/rules' && r.method === 'GET')
      .flush({
        rules: [rule({ pattern: 'Lidl' })],
        page: 1,
        pageSize: 100,
        totalCount: 1,
      });
  });

  it('deleting asks for confirmation before calling DELETE', async () => {
    const fixture = await render([rule()]);

    const deleteButton = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.trim() === 'Ta bort',
    ) as HTMLButtonElement;
    deleteButton.click();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Ta bort regeln?');

    const confirmButton = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.trim() === 'Ja, ta bort',
    ) as HTMLButtonElement;
    confirmButton.click();

    const req = http.expectOne('/api/admin/rules/r-1');
    expect(req.request.method).toBe('DELETE');
    req.flush(null);

    http.expectOne('/api/admin/categories').flush([category]);
    http
      .expectOne((r) => r.url === '/api/admin/rules' && r.method === 'GET')
      .flush({
        rules: [],
        page: 1,
        pageSize: 100,
        totalCount: 0,
      });
  });
});
