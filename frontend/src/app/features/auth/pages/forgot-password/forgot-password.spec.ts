import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { authRoutes } from '../../auth.routes';
import { Login } from '../login/login';
import { ForgotPassword } from './forgot-password';

describe('the forgot-password view', () => {
  let http: HttpTestingController;
  let harness: RouterTestingHarness;

  beforeEach(async () => {
    sessionStorage.clear();

    TestBed.configureTestingModule({
      providers: [provideRouter(authRoutes), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/forgot-password', ForgotPassword);
  });

  afterEach(() => http.verify());

  function text(): string {
    return harness.routeNativeElement?.textContent ?? '';
  }

  function element<T extends HTMLElement>(selector: string): T | null {
    return harness.routeNativeElement?.querySelector<T>(selector) ?? null;
  }

  function ask(email: string): void {
    const input = element<HTMLInputElement>('#email');

    if (input === null) {
      throw new Error('No email field on the page.');
    }

    input.value = email;
    input.dispatchEvent(new Event('input'));
    element('form')?.dispatchEvent(new Event('submit'));
    harness.detectChanges();
  }

  it('says the same thing for an address that exists and one that does not', async () => {
    ask('known@example.com');
    http.expectOne('/api/auth/forgot-password').flush(null);
    harness.detectChanges();

    const known = text();

    await harness.navigateByUrl('/login', Login);
    await harness.navigateByUrl('/forgot-password', ForgotPassword);
    ask('nobody@example.com');
    http.expectOne('/api/auth/forgot-password').flush(null);
    harness.detectChanges();

    expect(text().replace('nobody@example.com', 'known@example.com')).toBe(known);
  });

  it('mentions the one-hour lifetime the link actually has', () => {
    ask('known@example.com');
    http.expectOne('/api/auth/forgot-password').flush(null);
    harness.detectChanges();

    expect(text()).toContain('en timme');
  });

  it('remembers the address for the page the link leads to', () => {
    ask('known@example.com');
    http.expectOne('/api/auth/forgot-password').flush(null);

    expect(sessionStorage.getItem('kvitton.pending_email')).toBe('known@example.com');
  });

  it('does not ask the server about an empty field', () => {
    element('form')?.dispatchEvent(new Event('submit'));
    harness.detectChanges();

    http.expectNone('/api/auth/forgot-password');
    expect(element('#email-error')?.textContent).toContain('Skriv in din e-postadress');
  });

  it('admits when it was refused for asking too often', () => {
    ask('known@example.com');
    http
      .expectOne('/api/auth/forgot-password')
      .flush(
        { errorCode: 'rate_limit.exceeded', retryAfterSeconds: 60 },
        { status: 429, statusText: 'Too Many Requests' },
      );
    harness.detectChanges();

    expect(element('[role="alert"]')?.textContent).toContain('60');
  });
});
