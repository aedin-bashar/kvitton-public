import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TranslationService } from '../../core/i18n/translation.service';
import { CategoryPicker } from './category-picker';
import { Category } from './data-access/categories';

const CATEGORIES: readonly Category[] = [
  {
    id: 'aaaaaaaa-0000-0000-0000-000000000001',
    key: 'livsmedel',
    nameSv: 'Livsmedel',
    nameEn: 'Groceries',
    iconName: 'shopping-cart',
    colorHex: '#0d9488',
    isSystem: true,
    isActive: true,
  },
  {
    id: 'aaaaaaaa-0000-0000-0000-000000000002',
    key: 'drivmedel',
    nameSv: 'Drivmedel',
    nameEn: 'Fuel',
    iconName: 'fuel',
    colorHex: '#f59e0b',
    isSystem: true,
    isActive: true,
  },
];

@Component({
  imports: [CategoryPicker],
  template: `
    @if (open()) {
      <app-category-picker
        [currentCategoryId]="current()"
        (picked)="picked.set($event)"
        (closed)="closed.set(closed() + 1)"
      />
    }
  `,
})
class Host {
  readonly open = signal(true);
  readonly current = signal<string | null>(null);
  readonly picked = signal<string | null>(null);
  readonly closed = signal(0);
}

function host(fixture: ComponentFixture<Host>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function rows(fixture: ComponentFixture<Host>): HTMLButtonElement[] {
  return Array.from(
    host(fixture).querySelectorAll<HTMLButtonElement>('[role="dialog"] button'),
  ).filter((button) => button.textContent?.trim() !== 'Stäng');
}

describe('the category picker', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();

    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
    TestBed.inject(TranslationService);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  function categoriesRequest(): TestRequest {
    return http.expectOne('/api/categories');
  }

  async function render(current: string | null = null): Promise<ComponentFixture<Host>> {
    const fixture = TestBed.createComponent(Host);

    fixture.componentInstance.current.set(current);

    await fixture.whenStable();
    categoriesRequest().flush(CATEGORIES);
    await fixture.whenStable();

    return fixture;
  }

  it('fetches the list when it opens and draws a row per category', async () => {
    const fixture = await render();

    const labels = rows(fixture).map((row) => row.textContent?.trim());

    expect(labels).toEqual(['Livsmedel', 'Drivmedel']);
  });

  it('marks the category the receipt already has', async () => {
    const fixture = await render('aaaaaaaa-0000-0000-0000-000000000002');

    const [livsmedel, drivmedel] = rows(fixture);

    expect(livsmedel.getAttribute('aria-current')).toBeNull();
    expect(drivmedel.getAttribute('aria-current')).toBe('true');
    expect(drivmedel.textContent).toContain('Nuvarande kategori');
  });

  it('emits the chosen category id', async () => {
    const fixture = await render();

    rows(fixture)[1].click();

    expect(fixture.componentInstance.picked()).toBe('aaaaaaaa-0000-0000-0000-000000000002');
    expect(fixture.componentInstance.closed()).toBe(0);
  });

  it('just closes when the category picked is the one already filed', async () => {
    const fixture = await render('aaaaaaaa-0000-0000-0000-000000000001');

    rows(fixture)[0].click();

    expect(fixture.componentInstance.picked()).toBeNull();
    expect(fixture.componentInstance.closed()).toBe(1);
  });

  it('closes on the backdrop, on ✕/Stäng, and on Escape', async () => {
    const fixture = await render();

    host(fixture).querySelector<HTMLElement>('.fixed')!.click();
    expect(fixture.componentInstance.closed()).toBe(1);

    const dialog = host(fixture).querySelector<HTMLElement>('[role="dialog"]')!;

    Array.from(host(fixture).querySelectorAll('button'))
      .find((button) => button.textContent?.trim() === 'Stäng')!
      .click();
    expect(fixture.componentInstance.closed()).toBe(2);

    dialog.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    expect(fixture.componentInstance.closed()).toBe(3);
  });

  it('a click inside the sheet does not count as the backdrop', async () => {
    const fixture = await render();

    host(fixture).querySelector<HTMLElement>('[role="dialog"]')!.click();

    expect(fixture.componentInstance.closed()).toBe(0);
  });

  it('offers a retry when the list fails to load, and does not close', async () => {
    const fixture = TestBed.createComponent(Host);

    await fixture.whenStable();
    categoriesRequest().flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();

    expect(host(fixture).textContent).toContain('Något gick fel');

    Array.from(host(fixture).querySelectorAll('button'))
      .find((button) => button.textContent?.trim() === 'Försök igen')!
      .click();
    await fixture.whenStable();

    categoriesRequest().flush(CATEGORIES);
    await fixture.whenStable();

    expect(rows(fixture)).toHaveLength(2);
    expect(fixture.componentInstance.closed()).toBe(0);
  });
});
