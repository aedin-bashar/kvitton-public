import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { TranslationService } from '../i18n/translation.service';
import { NotFound } from './not-found';

describe('an address the app does not have', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter(routes)] });
  });

  afterEach(() => localStorage.clear());

  it.each(['/finns-inte', '/settings', '/receipts/1/2/3', '/legal/other', '/admin/other'])(
    'explains that %s does not exist and links home',
    async (address) => {
      const harness = await RouterTestingHarness.create();

      expect(await harness.navigateByUrl(address, NotFound)).toBeInstanceOf(NotFound);

      const page = harness.routeNativeElement as HTMLElement;
      expect(page.textContent).toContain('Sidan finns inte');
      expect(page.querySelector('a')?.getAttribute('href')).toBe('/');
    },
  );

  it('renders in English too', async () => {
    TestBed.inject(TranslationService).use('en');
    const harness = await RouterTestingHarness.create('/missing');

    expect((harness.routeNativeElement as HTMLElement).textContent).toContain('Page not found');
  });
});
