import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { PrivacyPage } from './privacy-page';

function text(fixture: ComponentFixture<PrivacyPage>): string {
  return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
}

describe('the /legal/privacy page', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    TestBed.inject(TranslationService);
  });

  afterEach(() => localStorage.clear());

  function render(): ComponentFixture<PrivacyPage> {
    const fixture = TestBed.createComponent(PrivacyPage);
    fixture.detectChanges();
    return fixture;
  }

  it('describes where receipts are read and which services are used (spec §20)', () => {
    const body = text(render());

    expect(body).toContain('DocumentAI');
    expect(body).toContain('min egen server');
    expect(body).toContain('Google Gmail');
    expect(body).toContain('OpenStreetMap');
    expect(body).not.toContain('Azure');
    expect(body).not.toContain('tillkommer');
  });

  it('states the 30-day deletion window (decision 6), matching Receipt.RetentionWindowDays', () => {
    expect(text(render())).toContain('30 dagar');
  });

  it('says that this is a demo and gives a contact link without an email address', () => {
    const fixture = render();
    const link = (fixture.nativeElement as HTMLElement).querySelector<HTMLAnchorElement>(
      'a[href^="https://github.com/"]',
    );

    expect(text(fixture)).toContain('Ladda inte upp riktiga eller känsliga kvitton');
    expect(link?.textContent).toContain('Kontakta mig på GitHub');
    expect(link?.rel).toBe('noopener');
    expect(text(fixture)).not.toContain('@');
  });

  it('links across to the terms of use', () => {
    const link = render().nativeElement.querySelector('a[href="/legal/terms"]') as HTMLElement;

    expect(link).not.toBeNull();
  });

  it('renders in English too', () => {
    const fixture = render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('Privacy policy');
    expect(body).toContain('This page says what is stored');
    expect(body).not.toContain('Azure');
    expect(body).toContain('30 days');
  });
});
