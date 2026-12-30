import { TestBed } from '@angular/core/testing';
import { ComponentFixture } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { TranslationService } from '../i18n/translation.service';
import { BottomNav } from './bottom-nav';
import { NAV_SECTIONS } from './nav-sections';

describe('the bottom navigation', () => {
  let fixture: ComponentFixture<BottomNav>;

  beforeEach(async () => {
    localStorage.clear();

    TestBed.configureTestingModule({ providers: [provideRouter([])] });

    fixture = TestBed.createComponent(BottomNav);
    await fixture.whenStable();
  });

  function targets(): HTMLAnchorElement[] {
    return [
      ...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLAnchorElement>('a.nav-item'),
    ];
  }

  it('draws the six designed targets in the designed order', () => {
    expect(targets().map((item) => item.getAttribute('href'))).toEqual([
      '/home',
      '/receipts',
      '/capture',
      '/insights',
      '/map',
      '/more',
    ]);
  });

  it('labels the five sections in Swedish, under the designed icons', () => {
    const labels = targets()
      .filter((item) => item.querySelector('.nav-fab') === null)
      .map((item) => item.textContent?.trim());

    expect(labels).toEqual(['Hem', 'Kvitton', 'Insikter', 'Karta', 'Mer']);
  });

  it('follows the language', () => {
    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Receipts');
    expect((fixture.nativeElement as HTMLElement).textContent).not.toContain('Kvitton');
  });

  it('gives the unlabelled photo button an accessible name, and only it', () => {
    const names = targets().map((item) => item.getAttribute('aria-label'));

    expect(names).toEqual([null, null, 'Fota', null, null, null]);
    expect(targets()[2].textContent?.trim()).toBe('');
    expect(targets()[2].querySelector('.nav-fab')).not.toBeNull();
  });

  it('marks every icon as decorative', () => {
    const icons = (fixture.nativeElement as HTMLElement).querySelectorAll('.nav-icon, .nav-fab');

    expect(fixture.nativeElement.querySelectorAll('svg path[d]')).toHaveLength(6);
    expect(icons.length).toBe(NAV_SECTIONS.length);

    for (const icon of icons) {
      expect(icon.getAttribute('aria-hidden')).toBe('true');
    }
  });
});

describe('the bottom navigation, while navigating', () => {
  it('marks the current section, in the accessibility tree as well as in colour', async () => {
    TestBed.configureTestingModule({
      providers: [provideRouter([{ path: 'receipts', component: BottomNav }])],
    });

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/receipts');

    const host = harness.fixture.nativeElement as HTMLElement;
    const current = host.querySelectorAll('a.nav-item.active');

    expect(current.length).toBe(1);
    expect(current[0].getAttribute('href')).toBe('/receipts');
    expect(current[0].getAttribute('aria-current')).toBe('page');
  });
});
