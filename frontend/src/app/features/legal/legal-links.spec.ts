import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../core/i18n/translation.service';
import { LegalLinks } from './legal-links';

describe('the auth-footer legal links', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    TestBed.inject(TranslationService);
  });

  afterEach(() => localStorage.clear());

  function render(): ComponentFixture<LegalLinks> {
    const fixture = TestBed.createComponent(LegalLinks);
    fixture.detectChanges();
    return fixture;
  }

  it('links both legal documents', () => {
    const host = render().nativeElement as HTMLElement;

    expect(host.querySelector('a[href="/legal/privacy"]')?.textContent).toContain(
      'Integritetspolicy',
    );
    expect(host.querySelector('a[href="/legal/terms"]')?.textContent).toContain('Användarvillkor');
  });

  it('follows the language switch', () => {
    const fixture = render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelector('a[href="/legal/privacy"]')?.textContent).toContain('Privacy policy');
    expect(host.querySelector('a[href="/legal/terms"]')?.textContent).toContain('Terms of use');
  });
});
