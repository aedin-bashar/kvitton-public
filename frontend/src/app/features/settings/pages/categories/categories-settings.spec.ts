import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { Category } from '../../../receipts/data-access/categories';
import { LearnedRule } from '../../data-access/category-rules';
import { CategoriesSettings } from './categories-settings';

const system: Category = {
  id: 's-1',
  key: 'livsmedel',
  nameSv: 'Livsmedel',
  nameEn: 'Groceries',
  iconName: 'cart',
  colorHex: '#0d9488',
  isSystem: true,
  isActive: true,
};

const personal: Category = {
  id: 'c-1',
  key: 'custom-1',
  nameSv: 'Fika på jobbet',
  nameEn: 'Coffee at work',
  iconName: 'tag',
  colorHex: '#64748b',
  isSystem: false,
  isActive: true,
};

const rule: LearnedRule = {
  id: 'r-1',
  merchant: 'ICA Maxi',
  merchantKey: 'ica maxi',
  categoryId: 's-1',
  categoryNameSv: 'Livsmedel',
  categoryNameEn: 'Groceries',
  categoryColorHex: '#0d9488',
  categoryIconName: 'cart',
  timesApplied: 12,
  createdAtUtc: '2026-08-27T09:00:00+00:00',
};

function host(fixture: ComponentFixture<CategoriesSettings>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function tab(fixture: ComponentFixture<CategoriesSettings>, label: string): HTMLButtonElement {
  return Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('[role="tab"]')).find(
    (b) => b.textContent?.trim() === label,
  )!;
}

describe('the categories settings view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();

    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
    TestBed.inject(TranslationService);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  async function render(
    categories: readonly Category[] = [system, personal],
    rules: readonly LearnedRule[] = [rule],
  ): Promise<ComponentFixture<CategoriesSettings>> {
    const fixture = TestBed.createComponent(CategoriesSettings);
    await fixture.whenStable();

    http
      .expectOne((r) => r.url === '/api/categories' && r.params.get('includeRetired') === 'true')
      .flush(categories);
    await fixture.whenStable();

    http.expectOne('/api/category-rules').flush(rules);
    await fixture.whenStable();

    return fixture;
  }

  it('lists every category and tags the personal ones', async () => {
    const fixture = await render();

    const text = host(fixture).textContent ?? '';
    expect(text).toContain('Livsmedel');
    expect(text).toContain('Fika på jobbet');
    expect(text).toContain('Egen kategori');
  });

  it('a system row cannot be opened for editing', async () => {
    const fixture = await render();

    const rows = Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).filter(
      (b) => b.textContent?.includes('Livsmedel'),
    );

    expect(rows[0].disabled).toBe(true);
  });

  it('shows the learned rules on the Regler tab with their use count', async () => {
    const fixture = await render();

    tab(fixture, 'Regler').click();
    await fixture.whenStable();

    const text = host(fixture).textContent ?? '';
    expect(text).toContain('ICA Maxi → Livsmedel');
    expect(text).toContain('Använd 12 gånger');
    expect(text).toContain('Reglerna skapas automatiskt');
  });

  it('deletes a rule and drops it from the list', async () => {
    const fixture = await render();

    tab(fixture, 'Regler').click();
    await fixture.whenStable();

    const remove = Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).find(
      (b) => b.textContent?.trim() === 'Ta bort',
    )!;

    remove.click();

    http
      .expectOne('/api/category-rules/r-1')
      .flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(host(fixture).textContent).not.toContain('ICA Maxi → Livsmedel');
    expect(host(fixture).textContent).toContain('Du har inga inlärda regler än.');
  });

  it('opens the add form and re-reads the list after a save', async () => {
    const fixture = await render();

    Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button'))
      .find((b) => b.textContent?.trim() === '+ Ny')!
      .click();
    await fixture.whenStable();

    expect(host(fixture).querySelector('app-category-form')).not.toBeNull();

    const nameSv = host(fixture).querySelector<HTMLInputElement>('#category-name-sv')!;
    const nameEn = host(fixture).querySelector<HTMLInputElement>('#category-name-en')!;
    nameSv.value = 'Nöje';
    nameSv.dispatchEvent(new Event('input'));
    nameEn.value = 'Fun';
    nameEn.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('app-category-form button'))
      .find((b) => b.textContent?.trim() === 'Spara')!
      .click();

    http.expectOne('/api/categories').flush({ ...personal, id: 'c-2', nameSv: 'Nöje' });
    await fixture.whenStable();

    expect(host(fixture).querySelector('app-category-form')).toBeNull();

    http
      .expectOne((r) => r.url === '/api/categories')
      .flush([system, personal, { ...personal, id: 'c-2', nameSv: 'Nöje', nameEn: 'Fun' }]);
    await fixture.whenStable();

    expect(host(fixture).textContent).toContain('Nöje');
  });
});
