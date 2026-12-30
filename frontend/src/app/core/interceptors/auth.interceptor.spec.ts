import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import type { MockInstance } from 'vitest';
import { AccessTokenStore } from '../auth/access-token-store';
import { AuthSessionResponse } from '../auth/auth.models';
import { AuthService } from '../auth/auth.service';
import { errorCodeOf } from '../api/problem-details';
import { authInterceptor } from './auth.interceptor';

const staleToken = 'header.stale.signature';
const freshToken = 'header.fresh.signature';

const sessionResponse: AuthSessionResponse = {
  accessToken: freshToken,
  expiresAtUtc: '2026-07-31T10:15:00+00:00',
  userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
  email: 'user@example.com',
  roles: ['User'],
};

const unauthorized = { status: 401, statusText: 'Unauthorized' };
const forbidden = { status: 403, statusText: 'Forbidden' };

function problem(errorCode: string, status = 401) {
  return {
    title: 'Session ended',
    status,
    errorCode,
    traceId: '114ab52761c645a5a8e1bb5a0e5d91a9',
  };
}

describe('authInterceptor', () => {
  let client: HttpClient;
  let store: AccessTokenStore;
  let auth: AuthService;
  let http: HttpTestingController;

  let navigate: MockInstance<Router['navigate']>;

  let seen: unknown[];

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
      ],
    });

    client = TestBed.inject(HttpClient);
    store = TestBed.inject(AccessTokenStore);
    auth = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);

    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    seen = [];
  });

  afterEach(() => http.verify());

  function watch(url: string): void {
    client.get(url).subscribe({
      next: (body) => seen.push(body),
      error: (error: unknown) => seen.push(errorCodeOf(error) ?? 'no-error-code'),
    });
  }

  function signIn(): void {
    store.accept({ ...sessionResponse, accessToken: staleToken });
  }

  describe('attaching the token', () => {
    it('sends the bearer token on an API request', () => {
      signIn();
      watch('/api/receipts');

      const request = http.expectOne('/api/receipts');
      expect(request.request.headers.get('Authorization')).toBe(`Bearer ${staleToken}`);

      request.flush({ items: [] });
      expect(seen).toEqual([{ items: [] }]);
    });

    it('sends no Authorization header when nobody is signed in', () => {
      watch('/api/receipts');

      const request = http.expectOne('/api/receipts');
      expect(request.request.headers.has('Authorization')).toBe(false);

      request.flush({ items: [] });
    });

    it('leaves a request to another origin alone', () => {
      signIn();
      watch('https://tile.openstreetmap.org/10/1/2.png');

      const request = http.expectOne('https://tile.openstreetmap.org/10/1/2.png');
      expect(request.request.headers.has('Authorization')).toBe(false);

      request.flush('tile');
    });
  });

  describe('refreshing on a 401', () => {
    it('refreshes and replays the original request with the new token', () => {
      signIn();
      watch('/api/receipts');

      http.expectOne('/api/receipts').flush(problem('auth.token_expired'), unauthorized);
      http.expectOne('/api/auth/refresh').flush(sessionResponse);

      const replay = http.expectOne('/api/receipts');
      expect(replay.request.headers.get('Authorization')).toBe(`Bearer ${freshToken}`);

      replay.flush({ items: ['a receipt'] });

      expect(seen).toEqual([{ items: ['a receipt'] }]);
      expect(navigate).not.toHaveBeenCalled();
    });

    it('replays the method, body and headers of the original request', () => {
      signIn();
      client
        .put('/api/receipts/42/category', { categoryId: 'c1' }, { headers: { 'X-Test': 'kept' } })
        .subscribe((body) => seen.push(body));

      http.expectOne('/api/receipts/42/category').flush(null, unauthorized);
      http.expectOne('/api/auth/refresh').flush(sessionResponse);

      const replay = http.expectOne('/api/receipts/42/category').request;
      expect(replay.method).toBe('PUT');
      expect(replay.body).toEqual({ categoryId: 'c1' });
      expect(replay.headers.get('X-Test')).toBe('kept');
    });

    it('refreshes on a 401 that carries no Problem Details body', () => {
      signIn();
      watch('/api/auth/sessions');

      http.expectOne('/api/auth/sessions').flush(null, unauthorized);
      http.expectOne('/api/auth/refresh').flush(sessionResponse);
      http.expectOne('/api/auth/sessions').flush([]);

      expect(seen).toEqual([[]]);
    });

    it('makes one refresh for a burst of 401s and replays every request', () => {
      signIn();
      watch('/api/receipts');
      watch('/api/quota');

      http.expectOne('/api/receipts').flush(null, unauthorized);
      http.expectOne('/api/quota').flush(null, unauthorized);

      http.expectOne('/api/auth/refresh').flush(sessionResponse);

      http.expectOne('/api/receipts').flush({ items: [] });
      http.expectOne('/api/quota').flush({ pagesUsed: 3 });

      expect(seen).toEqual([{ items: [] }, { pagesUsed: 3 }]);
      expect(store.accessToken()).toBe(freshToken);
    });

    it('does not refresh twice when the replay is refused as well', () => {
      signIn();
      watch('/api/receipts');

      http.expectOne('/api/receipts').flush(null, unauthorized);
      http.expectOne('/api/auth/refresh').flush(sessionResponse);
      http.expectOne('/api/receipts').flush(problem('auth.email_not_verified', 401), unauthorized);

      http.expectNone('/api/auth/refresh');
      expect(seen).toEqual(['auth.email_not_verified']);
    });
  });

  describe('the requests it must not refresh', () => {
    it('never refreshes in response to a failed refresh', () => {
      auth.refresh().subscribe({ error: (error: unknown) => seen.push(errorCodeOf(error)) });

      http.expectOne('/api/auth/refresh').flush(problem('auth.token_expired'), unauthorized);

      http.expectNone('/api/auth/refresh');
      expect(seen).toEqual(['auth.token_expired']);
    });

    it('lets a rejected login through untouched', () => {
      auth
        .login({ email: 'user@example.com', password: 'wrong', rememberMe: false })
        .subscribe({ error: (error: unknown) => seen.push(errorCodeOf(error)) });

      http.expectOne('/api/auth/login').flush(problem('auth.invalid_credentials'), unauthorized);

      http.expectNone('/api/auth/refresh');
      expect(seen).toEqual(['auth.invalid_credentials']);
    });

    it('leaves a 403 alone — that is a decision, not an expiry', () => {
      signIn();
      watch('/api/admin/dashboard');

      http.expectOne('/api/admin/dashboard').flush(problem('admin.forbidden', 403), forbidden);

      http.expectNone('/api/auth/refresh');
      expect(seen).toEqual(['admin.forbidden']);
      expect(auth.isAuthenticated()).toBe(true);
    });

    it('leaves a 500 alone', () => {
      signIn();
      watch('/api/receipts');

      http
        .expectOne('/api/receipts')
        .flush(problem('internal.error', 500), { status: 500, statusText: 'Server Error' });

      http.expectNone('/api/auth/refresh');
      expect(seen).toEqual(['internal.error']);
    });
  });

  describe('when the session is really over', () => {
    it('forgets the token and asks for the login form on a reused refresh token', () => {
      signIn();
      watch('/api/receipts');

      http.expectOne('/api/receipts').flush(null, unauthorized);
      http.expectOne('/api/auth/refresh').flush(problem('auth.refresh_token_reused'), unauthorized);

      http.expectNone('/api/receipts');
      expect(auth.isAuthenticated()).toBe(false);
      expect(seen).toEqual(['auth.refresh_token_reused']);
      expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { returnUrl: '/' } });
    });

    it('ends the session the same way when the refresh has merely expired', () => {
      signIn();
      watch('/api/receipts');

      http.expectOne('/api/receipts').flush(null, unauthorized);
      http.expectOne('/api/auth/refresh').flush(problem('auth.token_expired'), unauthorized);

      expect(auth.isAuthenticated()).toBe(false);
      expect(seen).toEqual(['auth.token_expired']);
      expect(navigate).toHaveBeenCalledTimes(1);
    });

    it('makes the next call ask the server again rather than reusing the dead answer', () => {
      signIn();
      watch('/api/receipts');

      http.expectOne('/api/receipts').flush(null, unauthorized);
      http.expectOne('/api/auth/refresh').flush(problem('auth.token_expired'), unauthorized);

      auth.ensureSession().subscribe((user) => seen.push(user));

      http.expectOne('/api/auth/refresh').flush(problem('auth.invalid_credentials'), unauthorized);
      expect(seen).toEqual(['auth.token_expired', null]);
    });
  });
});
