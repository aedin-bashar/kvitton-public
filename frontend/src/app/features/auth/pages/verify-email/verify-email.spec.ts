import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { authRoutes } from '../../auth.routes';
import { VerifyEmail } from './verify-email';

const LINK = '/verify-email?userId=3f2504e0-4f89-11d3-9a0c-0305e82c3301&token=CfDJ8abc';

describe('the verify-email view', () => {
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

  async function open(url = '/verify-email'): Promise<void> {
    await harness.navigateByUrl(url, VerifyEmail);
  }

  function text(): string {
    return harness.routeNativeElement?.textContent ?? '';
  }

  function element<T extends HTMLElement>(selector: string): T | null {
    return harness.routeNativeElement?.querySelector<T>(selector) ?? null;
  }

  describe('arriving from registration', () => {
    it('says where the link was sent, without asking the server anything', async () => {
      sessionStorage.setItem('kvitton.pending_email', 'new@example.com');

      await open();

      expect(text()).toContain('Kolla din e-post');
      expect(text()).toContain('new@example.com');
      http.expectNone('/api/auth/verify-email');
    });

    it('says the app is usable in the meantime', async () => {
      await open();

      expect(text()).toContain('innan du kan ladda upp kvitton');
    });

    it('resends to the remembered address', async () => {
      sessionStorage.setItem('kvitton.pending_email', 'new@example.com');

      await open();
      element('form')?.dispatchEvent(new Event('submit'));
      harness.detectChanges();

      const request = http.expectOne('/api/auth/resend-verification');

      expect(request.request.body).toEqual({ email: 'new@example.com' });

      request.flush(null, { status: 204, statusText: 'No Content' });
      harness.detectChanges();

      expect(text()).toContain('En ny länk är skickad');
    });

    it('asks for an address when it does not know one', async () => {
      await open();

      expect(element('#resend-email')).not.toBeNull();
    });
  });

  describe('arriving from the link', () => {
    it('posts the two values out of the query string', async () => {
      await open(LINK);

      const request = http.expectOne('/api/auth/verify-email');

      expect(request.request.body).toEqual({
        userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
        token: 'CfDJ8abc',
      });

      request.flush({ alreadyVerified: false });
      harness.detectChanges();

      expect(text()).toContain('E-postadressen är bekräftad');
    });

    it('treats an already-verified address as a success', async () => {
      await open(LINK);

      http.expectOne('/api/auth/verify-email').flush({ alreadyVerified: true });
      harness.detectChanges();

      expect(text()).toContain('E-postadressen är bekräftad');
      expect(text()).toContain('var redan bekräftad');
    });

    it('leads with a new link when the token is dead, and explains why it might be', async () => {
      sessionStorage.setItem('kvitton.pending_email', 'new@example.com');

      await open(LINK);

      http
        .expectOne('/api/auth/verify-email')
        .flush({ errorCode: 'auth.token_expired' }, { status: 400, statusText: 'Bad Request' });
      harness.detectChanges();

      expect(text()).toContain('har gått ut eller har redan använts');
      expect(text()).toContain('bytt lösenord');

      const resend = element<HTMLButtonElement>('button[type="submit"]');

      expect(resend?.classList.contains('btn-primary')).toBe(true);
      expect(resend?.textContent).toContain('Skicka en ny länk');
    });

    it('does not dress an expired link up as a failure', async () => {
      await open(LINK);

      http
        .expectOne('/api/auth/verify-email')
        .flush({ errorCode: 'auth.token_expired' }, { status: 400, statusText: 'Bad Request' });
      harness.detectChanges();

      expect(element('.alert-warn')).not.toBeNull();
      expect(element('.alert-danger')).toBeNull();
    });

    it('shows a rate limit as itself, not as an expired link', async () => {
      await open(LINK);

      http
        .expectOne('/api/auth/verify-email')
        .flush(
          { errorCode: 'rate_limit.exceeded', retryAfterSeconds: 60 },
          { status: 429, statusText: 'Too Many Requests' },
        );
      harness.detectChanges();

      expect(text()).toContain('60');
      expect(text()).not.toContain('har gått ut eller har redan använts');
    });
  });
});
