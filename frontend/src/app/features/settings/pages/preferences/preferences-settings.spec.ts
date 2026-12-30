import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { PreferencesSettings } from './preferences-settings';

function host(fixture: ComponentFixture<PreferencesSettings>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function button(
  fixture: ComponentFixture<PreferencesSettings>,
  contains: string,
): HTMLButtonElement {
  const found = Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).find((b) =>
    b.textContent?.includes(contains),
  );
  expect(found).toBeDefined();
  return found as HTMLButtonElement;
}

function dialogButton(
  fixture: ComponentFixture<PreferencesSettings>,
  contains: string,
): HTMLButtonElement {
  const dialog = host(fixture).querySelector('[role="alertdialog"]');
  expect(dialog).not.toBeNull();
  const found = Array.from(dialog!.querySelectorAll<HTMLButtonElement>('button')).find((b) =>
    b.textContent?.includes(contains),
  );
  expect(found).toBeDefined();
  return found as HTMLButtonElement;
}

describe('the /settings/preferences view', () => {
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

  async function render(): Promise<ComponentFixture<PreferencesSettings>> {
    const fixture = TestBed.createComponent(PreferencesSettings);
    await fixture.whenStable();
    return fixture;
  }

  it('transcribes the mockup Plats section and nothing it cannot back', async () => {
    const fixture = await render();
    const text = host(fixture).textContent ?? '';

    expect(text).toContain('Inställningar');
    expect(text).toContain('Plats');

    expect(text).toContain('Radera all platsdata');

    expect(text).not.toContain('Notiser');
    expect(text).not.toContain('Uppladdning');
    expect(text).not.toContain('Utseende');
  });

  it('asks before deleting all location data, then reports the count', async () => {
    const fixture = await render();

    button(fixture, 'Radera all platsdata').click();
    await fixture.whenStable();

    expect(host(fixture).textContent).toContain('Det går inte att ångra');

    dialogButton(fixture, 'Radera').click();
    await fixture.whenStable();

    const request = http.expectOne('/api/receipts/location');
    expect(request.request.method).toBe('DELETE');
    request.flush({ cleared: 12 });
    await fixture.whenStable();

    expect(host(fixture).textContent).toContain('Platsdata raderad från 12 kvitton');
    expect(host(fixture).textContent).not.toContain('Det går inte att ångra');
  });

  it('sends nothing when the confirmation is cancelled', async () => {
    const fixture = await render();

    button(fixture, 'Radera all platsdata').click();
    await fixture.whenStable();

    dialogButton(fixture, 'Avbryt').click();
    await fixture.whenStable();

    expect(host(fixture).textContent).not.toContain('Det går inte att ångra');
  });

  it('has its own wording for nothing to delete', async () => {
    const fixture = await render();

    button(fixture, 'Radera all platsdata').click();
    await fixture.whenStable();
    dialogButton(fixture, 'Radera').click();
    await fixture.whenStable();

    http.expectOne('/api/receipts/location').flush({ cleared: 0 });
    await fixture.whenStable();

    expect(host(fixture).textContent).toContain('Det fanns ingen platsdata att radera');
  });

  it('surfaces a failed delete and no count', async () => {
    const fixture = await render();

    button(fixture, 'Radera all platsdata').click();
    await fixture.whenStable();
    dialogButton(fixture, 'Radera').click();
    await fixture.whenStable();

    http
      .expectOne('/api/receipts/location')
      .flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();

    expect(host(fixture).textContent).toContain('Det gick inte att radera platsdatan');
    expect(host(fixture).textContent).not.toContain('Platsdata raderad från');
  });

  it('says it in English too', async () => {
    const fixture = await render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const text = host(fixture).textContent ?? '';
    expect(text).toContain('Location');

    expect(text).toContain('Delete all location data');
  });
});
