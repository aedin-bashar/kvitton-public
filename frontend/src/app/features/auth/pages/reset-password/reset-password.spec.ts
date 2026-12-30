import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AccessTokenStore } from '../../../../core/auth/access-token-store';
import { authRoutes } from '../../auth.routes';
import { ResetPassword } from './reset-password';

const LINK = '/reset-password?userId=3f2504e0-4f89-11d3-9a0c-0305e82c3301&token=CfDJ8abc';

describe('the reset-password view', () => {
  let http: HttpTestingController;
  let harness: RouterTestingHarness;

  beforeEach(async () => {
    sessionStorage.clear();

    TestBed.configureTestingModule({
      providers: [provideRouter(authRoutes), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
    harness = await RouterTestingHarness.create();
  });

  afterEach(() => http.verify());

  async function open(url = LINK): Promise<void> {
    await harness.navigateByUrl(url, ResetPassword);
  }

  function text(): string {
    return harness.routeNativeElement?.textContent ?? '';
  }

  function element<T extends HTMLElement>(selector: string): T | null {
    return harness.routeNativeElement?.querySelector<T>(selector) ?? null;
  }

  function fill(selector: string, value: string): void {
    const input = element<HTMLInputElement>(selector);

    if (input === null) {
      throw new Error(`No ${selector} on the page.`);
    }

    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  function save(password = 'Kvitto12345', repeat = password): void {
    fill('#password', password);
    fill('#repeat', repeat);
    element('form')?.dispatchEvent(new Event('submit'));
    harness.detectChanges();
  }

  it('spends the token from the link', async () => {
    await open();

    save();

    const request = http.expectOne('/api/auth/reset-password');

    expect(request.request.body).toEqual({
      userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
      token: 'CfDJ8abc',
      newPassword: 'Kvitto12345',
    });

    request.flush(null);
    harness.detectChanges();

    expect(text()).toContain('Lösenordet är ändrat');
  });

  it('warns that every other device is signed out', async () => {
    await open();

    expect(text()).toContain('Alla andra enheter loggas ut');
  });

  it('forgets any local session when the password changes', async () => {
    const store = TestBed.inject(AccessTokenStore);

    store.accept({
      accessToken: 'header.payload.signature',
      expiresAtUtc: '2026-08-01T10:15:00+00:00',
      userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
      email: 'user@example.com',
      roles: ['User'],
    });

    await open();
    save();
    http.expectOne('/api/auth/reset-password').flush(null);
    harness.detectChanges();

    expect(store.isAuthenticated()).toBe(false);
  });

  it('does not send a password the two boxes disagree about', async () => {
    await open();

    save('Kvitto12345', 'Kvitto12346');

    http.expectNone('/api/auth/reset-password');
    expect(element('#repeat-error')?.textContent).toContain('inte lika');
  });

  it('does not send a password the server would refuse', async () => {
    await open();

    save('kort');

    http.expectNone('/api/auth/reset-password');
    expect(text()).toContain('uppfyller inte kraven');
  });

  it('shows the designed expired state for a dead link', async () => {
    await open();

    save();
    http
      .expectOne('/api/auth/reset-password')
      .flush({ errorCode: 'auth.token_expired' }, { status: 400, statusText: 'Bad Request' });
    harness.detectChanges();

    expect(text()).toContain('Länken har gått ut');
    expect(element('a[href="/forgot-password"]')).not.toBeNull();
  });

  it('shows the same state when there is no link at all', async () => {
    await open('/reset-password');

    expect(text()).toContain('Länken har gått ut');
    expect(element('#password')).toBeNull();
  });

  it('names the account when this browser is the one that asked', async () => {
    sessionStorage.setItem('kvitton.pending_email', 'user@example.com');

    await open();

    expect(text()).toContain('För user@example.com');
  });

  it('simply leaves the line out when the link was opened elsewhere', async () => {
    await open();

    expect(text()).toContain('Välj nytt lösenord');
    expect(text()).not.toContain('För ');
  });

  it('keeps the form open when the server refuses the password', async () => {
    await open();

    save();
    http
      .expectOne('/api/auth/reset-password')
      .flush({ errorCode: 'validation.failed' }, { status: 400, statusText: 'Bad Request' });
    harness.detectChanges();

    expect(element('#password')).not.toBeNull();
    expect(text()).toContain('uppfyller inte kraven');
  });
});
