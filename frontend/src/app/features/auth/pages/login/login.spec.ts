import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AccessTokenStore } from '../../../../core/auth/access-token-store';
import { authRoutes } from '../../auth.routes';
import { Login } from './login';

const session = {
  accessToken: 'header.payload.signature',
  expiresAtUtc: '2026-08-01T10:15:00+00:00',
  userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
  email: 'user@example.com',
  roles: ['User'],
};

@Component({ template: '' })
class Elsewhere {}

describe('the login view', () => {
  let http: HttpTestingController;
  let router: Router;
  let harness: RouterTestingHarness;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          ...authRoutes,
          { path: 'home', component: Elsewhere },
          { path: 'receipts/:id', component: Elsewhere },
        ]),
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });

    http = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    harness = await RouterTestingHarness.create();
  });

  afterEach(() => http.verify());

  async function open(url = '/login'): Promise<void> {
    await harness.navigateByUrl(url, Login);
  }

  async function settle(): Promise<void> {
    await new Promise((resolve) => setTimeout(resolve, 0));
    harness.detectChanges();
  }

  function element<T extends HTMLElement>(selector: string): T {
    const found = harness.routeNativeElement?.querySelector<T>(selector);

    if (found === null || found === undefined) {
      throw new Error(`No ${selector} on the page.`);
    }

    return found;
  }

  function fill(selector: string, value: string): void {
    const input = element<HTMLInputElement>(selector);

    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  function signIn(email = 'user@example.com', password = 'Kvitto12345'): void {
    fill('#email', email);
    fill('#password', password);
    element('form').dispatchEvent(new Event('submit'));
    harness.detectChanges();
  }

  it('asks for a second factor before starting a session', async () => {
    await open();
    signIn();
    http
      .expectOne('/api/auth/login')
      .flush(
        { errorCode: 'auth.second_factor_required' },
        { status: 403, statusText: 'Forbidden' },
      );
    await settle();
    fill('#login-code', '123456');
    element('form').dispatchEvent(new Event('submit'));
    const retry = http.expectOne('/api/auth/login');
    expect(retry.request.body.code).toBe('123456');
    retry.flush(session);
    await settle();
    expect(router.url).toBe('/home');
  });

  it('sends what was typed, keeping the user logged in by default', async () => {
    await open();

    signIn();

    const request = http.expectOne('/api/auth/login');

    expect(request.request.body).toEqual({
      email: 'user@example.com',
      password: 'Kvitto12345',
      rememberMe: true,
    });

    request.flush(session);
    await settle();
  });

  it('asks for a session cookie when the switch is turned off', async () => {
    await open();

    element('button[role="switch"]').click();
    harness.detectChanges();

    signIn();

    const request = http.expectOne('/api/auth/login');

    expect(request.request.body).toMatchObject({ rememberMe: false });
    request.flush(session);
    await settle();
  });

  it('adopts the session and goes where the guard was sending the user', async () => {
    await open('/login?returnUrl=%2Freceipts%2F42');

    signIn();
    http.expectOne('/api/auth/login').flush(session);
    await settle();

    expect(TestBed.inject(AccessTokenStore).isAuthenticated()).toBe(true);
    expect(router.url).toBe('/receipts/42');
  });

  it('goes home when nothing asked for a particular page', async () => {
    await open();

    signIn();
    http.expectOne('/api/auth/login').flush(session);
    await settle();

    expect(router.url).toBe('/home');
  });

  it.each(['//evil.example', '/\\evil.example', 'https://evil.example', 'evil.example'])(
    'refuses to be sent to %s after signing in',
    async (target) => {
      await open(`/login?returnUrl=${encodeURIComponent(target)}`);

      signIn();
      http.expectOne('/api/auth/login').flush(session);
      await settle();

      expect(router.url).toBe('/home');
    },
  );

  it('says a wrong password is a wrong password, and stays put', async () => {
    await open();

    signIn();
    http
      .expectOne('/api/auth/login')
      .flush(
        { errorCode: 'auth.invalid_credentials', traceId: 'abc-123' },
        { status: 401, statusText: 'Unauthorized' },
      );
    await settle();

    expect(element('[role="alert"]').textContent).toContain('Fel e-postadress eller lösenord');
    expect(router.url).toBe('/login');
  });

  it('shows the trace id only when the failure is unexplained', async () => {
    await open();

    signIn();
    http
      .expectOne('/api/auth/login')
      .flush(
        { errorCode: 'internal.error', traceId: 'abc-123' },
        { status: 500, statusText: 'Internal Server Error' },
      );
    await settle();

    expect(element('[role="alert"]').textContent).toContain('abc-123');
  });

  it('does not call the API with an empty form', async () => {
    await open();

    element('form').dispatchEvent(new Event('submit'));
    harness.detectChanges();

    http.expectNone('/api/auth/login');
    expect(element('#email-error').textContent).toContain('Skriv in din e-postadress');
  });

  it('offers the language switcher in the footer', async () => {
    await open();

    const options = harness.routeNativeElement?.querySelectorAll('.seg-opt');

    expect([...(options ?? [])].map((option) => option.textContent?.trim())).toEqual([
      'Svenska',
      'English',
    ]);
  });
});
