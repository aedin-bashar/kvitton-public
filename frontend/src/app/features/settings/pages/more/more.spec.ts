import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { AccessTokenStore } from '../../../../core/auth/access-token-store';
import { AuthSessionResponse } from '../../../../core/auth/auth.models';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { UserProfile } from '../../data-access/profile';
import { More } from './more';

const session: AuthSessionResponse = {
  accessToken: 'header.payload.signature',
  expiresAtUtc: '2026-08-28T10:15:00+00:00',
  userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
  email: 'bo.andersson@example.com',
  roles: ['User'],
};

const profile: UserProfile = {
  displayName: null,
  emailVerified: false,
  languageCode: 'sv',
  currencyCode: 'SEK',
  homeCity: null,
};

function host(fixture: ComponentFixture<More>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

describe('the /more hub', () => {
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

  async function render(answer: Partial<UserProfile> = {}): Promise<ComponentFixture<More>> {
    const fixture = TestBed.createComponent(More);
    await fixture.whenStable();

    http.expectOne('/api/me/profile').flush({ ...profile, ...answer });
    await fixture.whenStable();

    return fixture;
  }

  it('carries the language switcher in its segmented shape', async () => {
    const fixture = await render();

    const seg = host(fixture).querySelector('app-language-switcher .seg');
    expect(seg).not.toBeNull();
    expect(seg?.textContent).toContain('Svenska');
    expect(seg?.textContent).toContain('English');
  });

  it('switches language when the other option is pressed', async () => {
    const fixture = await render();

    const english = Array.from(
      host(fixture).querySelectorAll<HTMLButtonElement>('app-language-switcher button'),
    ).find((b) => b.textContent?.trim() === 'English')!;
    english.click();
    await fixture.whenStable();

    expect(host(fixture).textContent).toContain('More');
    expect(TestBed.inject(TranslationService).language()).toBe('en');
  });

  it('shows the signed-in address and its first letter as the avatar when there is no name', async () => {
    const fixture = await render();

    expect(host(fixture).textContent).toContain('bo.andersson@example.com');
    expect(host(fixture).querySelector('.bg-brand-soft')?.textContent?.trim()).toBe('B');
  });

  it('shows the display name, the address under it, and the Verifierad chip once the profile lands', async () => {
    const fixture = await render({ displayName: 'Bo Andersson', emailVerified: true });

    const card = host(fixture).querySelector('a[href="/settings/profile"]')!;
    expect(card.textContent).toContain('Bo Andersson');
    expect(card.textContent).toContain('bo.andersson@example.com');
    expect(card.textContent).toContain('Verifierad');
    expect(host(fixture).querySelector('.bg-brand-soft')?.textContent?.trim()).toBe('B');
  });

  it('does not draw the Verifierad chip for an unverified address', async () => {
    const fixture = await render({ displayName: 'Bo Andersson', emailVerified: false });

    expect(host(fixture).querySelector('a[href="/settings/profile"]')?.textContent).not.toContain(
      'Verifierad',
    );
  });

  it('shows the profile currency in the Språk och format card, with no chevron', async () => {
    const fixture = await render({ currencyCode: 'SEK' });

    const host_ = host(fixture);
    expect(host_.textContent).toContain('Valuta');
    expect(host_.textContent).toContain('SEK');
    expect(host_.textContent).toContain('Datumformat');
  });

  it('stays usable when the profile fetch fails', async () => {
    const fixture = TestBed.createComponent(More);
    await fixture.whenStable();

    http.expectOne('/api/me/profile').flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();

    expect(host(fixture).textContent).toContain('bo.andersson@example.com');
    expect(host(fixture).textContent).not.toContain('Verifierad');
  });

  it('links the categories row to the one settings view that is built', async () => {
    const fixture = await render();

    const hrefs = Array.from(host(fixture).querySelectorAll<HTMLAnchorElement>('a[href]')).map(
      (a) => a.getAttribute('href'),
    );

    expect(hrefs).toContain('/settings/categories');
    expect(hrefs).toContain('/settings/profile');
  });

  it('logs out and returns to the login form', async () => {
    const fixture = await render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);

    const logout = Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).find(
      (b) => b.textContent?.includes('Logga ut'),
    )!;
    expect(logout.classList.contains('md:hidden')).toBe(true);
    logout.click();
    await fixture.whenStable();

    http.expectOne('/api/auth/logout').flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith('/login');
    expect(TestBed.inject(AccessTokenStore).isAuthenticated()).toBe(false);
  });
});
