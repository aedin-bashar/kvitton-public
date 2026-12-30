import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TermsPage } from './terms-page';

function text(fixture: ComponentFixture<TermsPage>): string {
  return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
}

describe('the /legal/terms page', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    TestBed.inject(TranslationService);
  });

  afterEach(() => localStorage.clear());

  function render(): ComponentFixture<TermsPage> {
    const fixture = TestBed.createComponent(TermsPage);
    fixture.detectChanges();
    return fixture;
  }

  it('describes the demo and the waiting time without a monthly ceiling', () => {
    const body = text(render());

    expect(body).toContain('Användarvillkor');
    expect(body).toContain('demoprojekt');
    expect(body).toContain('Det är inget fel');
    expect(body).not.toContain('tak per månad');
  });

  it('links across to the privacy policy', () => {
    const link = render().nativeElement.querySelector('a[href="/legal/privacy"]') as HTMLElement;

    expect(link).not.toBeNull();
  });

  it('renders in English too', () => {
    const fixture = render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('Terms of use');
    expect(body).toContain('Swedish law applies');
  });
});
