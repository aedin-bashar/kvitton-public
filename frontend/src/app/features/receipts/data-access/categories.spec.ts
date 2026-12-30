import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Categories, Category, categoryName } from './categories';

const livsmedel: Category = {
  id: '184c5d3e-4a46-4d6e-a2bf-a9fc3848cf06',
  key: 'livsmedel',
  nameSv: 'Livsmedel',
  nameEn: 'Groceries',
  iconName: 'shopping-cart',
  colorHex: '#0d9488',
  isSystem: true,
  isActive: true,
};

describe('Categories', () => {
  let categories: Categories;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    categories = TestBed.inject(Categories);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for the list with a plain GET', () => {
    const answers: (readonly Category[])[] = [];

    categories.list().subscribe((answer) => answers.push(answer));

    const request = http.expectOne('/api/categories');

    expect(request.request.method).toBe('GET');

    request.flush([livsmedel]);

    expect(answers).toEqual([[livsmedel]]);
  });

  it('asks for the manage list with includeRetired=true', () => {
    categories.listForManagement().subscribe();

    const request = http.expectOne((r) => r.url === '/api/categories');

    expect(request.request.method).toBe('GET');
    expect(request.request.params.get('includeRetired')).toBe('true');

    request.flush([]);
  });

  it('creates a personal category with a POST of the edit', () => {
    const edit = {
      nameSv: 'Fika',
      nameEn: 'Coffee',
      iconName: 'tag',
      colorHex: '#64748b',
      isActive: true,
    };

    categories.create(edit).subscribe();

    const request = http.expectOne('/api/categories');

    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual(edit);

    request.flush({ ...livsmedel, id: 'new', isSystem: false });
  });

  it('updates a personal category with a PUT to its id', () => {
    categories
      .update('c-1', {
        nameSv: 'A',
        nameEn: 'B',
        iconName: 'tag',
        colorHex: '#000000',
        isActive: false,
      })
      .subscribe();

    const request = http.expectOne('/api/categories/c-1');

    expect(request.request.method).toBe('PUT');
    expect(request.request.body.isActive).toBe(false);

    request.flush({ ...livsmedel, id: 'c-1', isSystem: false, isActive: false });
  });
});

describe('categoryName', () => {
  it('is the Swedish name for Swedish and the English name for anything else', () => {
    expect(categoryName(livsmedel, 'sv')).toBe('Livsmedel');
    expect(categoryName(livsmedel, 'en')).toBe('Groceries');
  });
});
