import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AccessTokenStore } from '../../../../core/auth/access-token-store';
import { AuthSessionResponse } from '../../../../core/auth/auth.models';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { UserProfile } from '../../data-access/profile';
import { ProfileSettings } from './profile-settings';

const session: AuthSessionResponse = {
  accessToken: 'header.payload.signature',
  expiresAtUtc: '2026-08-28T10:15:00+00:00',
  userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
  email: 'bo.andersson@example.com',
  roles: ['User'],
};

const profile: UserProfile = {
  displayName: 'Bo Andersson',
  emailVerified: true,
  languageCode: 'sv',
  currencyCode: 'SEK',
  homeCity: 'Stockholm',
};

function host(fixture: ComponentFixture<ProfileSettings>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function field(fixture: ComponentFixture<ProfileSettings>, label: string): HTMLElement | undefined {
  return Array.from(host(fixture).querySelectorAll<HTMLElement>('.field')).find((el) =>
    el.querySelector('label')?.textContent?.includes(label),
  );
}

describe('the /settings/profile view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();

    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
    TestBed.inject(TranslationService);
    TestBed.inject(AccessTokenStore).accept(session);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  async function render(
    answer: UserProfile | 'fail' = profile,
  ): Promise<ComponentFixture<ProfileSettings>> {
    const fixture = TestBed.createComponent(ProfileSettings);
    await fixture.whenStable();

    const request = http.expectOne('/api/me/profile');
    if (answer === 'fail') {
      request.flush(null, { status: 500, statusText: 'Server Error' });
    } else {
      request.flush(answer);
    }
    await fixture.whenStable();

    return fixture;
  }

  it('reads the profile and shows the name, address and hemort', async () => {
    const fixture = await render();

    expect(field(fixture, 'Namn')?.textContent).toContain('Bo Andersson');
    expect(field(fixture, 'E-post')?.textContent).toContain('bo.andersson@example.com');

    const input = host(fixture).querySelector<HTMLInputElement>('#home-city');
    expect(input?.value).toBe('Stockholm');
  });

  it('explains why the hemort is asked for', async () => {
    const fixture = await render();

    expect(host(fixture).textContent).toContain('för att upptäcka resor');
    expect(host(fixture).textContent).toContain('lämnar aldrig din enhet');
  });

  it('shows the Verifierad chip when the address is verified', async () => {
    const fixture = await render();

    expect(field(fixture, 'E-post')?.querySelector('.chip-saved')?.textContent).toContain(
      'Verifierad',
    );
  });

  it('leaves the chip off when the address is not verified', async () => {
    const fixture = await render({ ...profile, emailVerified: false });

    expect(field(fixture, 'E-post')?.querySelector('.chip-saved')).toBeNull();
  });

  it('draws the avatar from the address when there is no name', async () => {
    const fixture = await render({ ...profile, displayName: null });

    expect(host(fixture).querySelector('.bg-brand-soft')?.textContent?.trim()).toBe('B');
    expect(field(fixture, 'Namn')).toBeUndefined();
  });

  it('keeps Spara inert until the hemort changes, then saves it', async () => {
    const fixture = await render();

    const save = Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).find(
      (b) => b.textContent?.trim() === 'Spara',
    )!;
    expect(save.disabled).toBe(true);

    const input = host(fixture).querySelector<HTMLInputElement>('#home-city')!;
    input.value = 'Göteborg';
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    expect(save.disabled).toBe(false);
    save.click();
    await fixture.whenStable();

    const request = http.expectOne('/api/me/profile');
    expect(request.request.method).toBe('PUT');
    expect(request.request.body.homeCity).toBe('Göteborg');
    request.flush({ ...profile, homeCity: 'Göteborg' });
    await fixture.whenStable();

    expect(host(fixture).textContent).toContain('Hemorten är sparad');
    expect(save.disabled).toBe(true);
  });

  it('clears the hemort to null rather than an empty string', async () => {
    const fixture = await render();

    const input = host(fixture).querySelector<HTMLInputElement>('#home-city')!;
    input.value = '   ';
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    const save = Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).find(
      (b) => b.textContent?.trim() === 'Spara',
    )!;
    save.click();
    await fixture.whenStable();

    const request = http.expectOne('/api/me/profile');
    expect(request.request.body.homeCity).toBeNull();
    request.flush({ ...profile, homeCity: null });
  });

  it('surfaces a failed load and offers a retry', async () => {
    const fixture = await render('fail');

    expect(host(fixture).textContent).toContain('Något gick fel');

    const retry = Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).find(
      (b) => b.textContent?.trim() === 'Försök igen',
    )!;
    retry.click();
    await fixture.whenStable();

    http.expectOne('/api/me/profile').flush(profile);
    await fixture.whenStable();

    expect(host(fixture).querySelector<HTMLInputElement>('#home-city')?.value).toBe('Stockholm');
  });

  it('says it in English too', async () => {
    const fixture = await render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    expect(host(fixture).textContent).toContain('Home city');
    expect(host(fixture).textContent).toContain('used to detect trips');
  });
});
