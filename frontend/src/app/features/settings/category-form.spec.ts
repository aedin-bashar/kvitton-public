import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TranslationService } from '../../core/i18n/translation.service';
import { Category } from '../receipts/data-access/categories';
import { CategoryForm } from './category-form';

const personal: Category = {
  id: 'c-1',
  key: 'custom-abc',
  nameSv: 'Fika',
  nameEn: 'Coffee',
  iconName: 'mug',
  colorHex: '#64748b',
  isSystem: false,
  isActive: true,
};

@Component({
  imports: [CategoryForm],
  template: `
    @if (open()) {
      <app-category-form
        [category]="category()"
        (saved)="saved.set($event.id)"
        (closed)="closed.set(closed() + 1)"
      />
    }
  `,
})
class Host {
  readonly open = signal(true);
  readonly category = signal<Category | null>(null);
  readonly saved = signal<string | null>(null);
  readonly closed = signal(0);
}

function host(fixture: ComponentFixture<Host>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function input(fixture: ComponentFixture<Host>, id: string): HTMLInputElement {
  return host(fixture).querySelector<HTMLInputElement>(`#${id}`)!;
}

function type(field: HTMLInputElement, value: string): void {
  field.value = value;
  field.dispatchEvent(new Event('input'));
}

function button(fixture: ComponentFixture<Host>, label: string): HTMLButtonElement {
  return Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).find(
    (b) => b.textContent?.trim() === label,
  )!;
}

describe('the category form', () => {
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

  async function render(category: Category | null = null): Promise<ComponentFixture<Host>> {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.category.set(category);
    await fixture.whenStable();
    return fixture;
  }

  it('adds a category with a POST once both names are filled', async () => {
    const fixture = await render();

    expect(button(fixture, 'Spara').disabled).toBe(true);

    type(input(fixture, 'category-name-sv'), 'Fika på jobbet');
    type(input(fixture, 'category-name-en'), 'Coffee at work');
    await fixture.whenStable();

    button(fixture, 'Spara').click();

    const request = http.expectOne('/api/categories');
    expect(request.request.method).toBe('POST');
    expect(request.request.body.nameSv).toBe('Fika på jobbet');
    expect(request.request.body.iconName).toBe('tag');

    request.flush({ ...personal, id: 'new', nameSv: 'Fika på jobbet' });
    await fixture.whenStable();

    expect(fixture.componentInstance.saved()).toBe('new');
  });

  it('edits an existing category with a PUT and shows the active switch', async () => {
    const fixture = await render(personal);

    expect(input(fixture, 'category-name-sv').value).toBe('Fika');
    expect(host(fixture).querySelector('[role="switch"]')).not.toBeNull();

    type(input(fixture, 'category-name-sv'), 'Fika på jobbet');
    await fixture.whenStable();

    button(fixture, 'Spara').click();

    const request = http.expectOne('/api/categories/c-1');
    expect(request.request.method).toBe('PUT');
    expect(request.request.body.iconName).toBe('mug');

    request.flush({ ...personal, nameSv: 'Fika på jobbet' });
    await fixture.whenStable();

    expect(fixture.componentInstance.saved()).toBe('c-1');
  });

  it('shows an error and stays open when the save fails', async () => {
    const fixture = await render();

    type(input(fixture, 'category-name-sv'), 'X');
    type(input(fixture, 'category-name-en'), 'X');
    await fixture.whenStable();

    button(fixture, 'Spara').click();
    http.expectOne('/api/categories').flush(null, { status: 400, statusText: 'Bad Request' });
    await fixture.whenStable();

    expect(host(fixture).querySelector('[role="alert"]')?.textContent).toContain(
      'Kategorin kunde inte sparas',
    );
    expect(fixture.componentInstance.saved()).toBeNull();
  });
});
