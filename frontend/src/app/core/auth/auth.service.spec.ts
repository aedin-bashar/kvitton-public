import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Observable } from 'rxjs';
import { AccessTokenStore } from './access-token-store';
import { AuthenticatedUser, AuthSessionResponse } from './auth.models';
import { AuthService } from './auth.service';
import { errorCodeOf } from '../api/problem-details';

const sessionResponse: AuthSessionResponse = {
  accessToken: 'header.payload.signature',
  expiresAtUtc: '2026-07-31T10:15:00+00:00',
  userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
  email: 'user@example.com',
  roles: ['User'],
};

const noContent = { status: 204, statusText: 'No Content' };
const unauthorized = { status: 401, statusText: 'Unauthorized' };

function problem(errorCode: string) {
  return {
    title: 'Session ended',
    status: 401,
    errorCode,
    traceId: '114ab52761c645a5a8e1bb5a0e5d91a9',
  };
}

describe('AuthService', () => {
  let auth: AuthService;
  let store: AccessTokenStore;
  let http: HttpTestingController;

  let users: (AuthenticatedUser | null)[];
  let codes: (string | null)[];
  let events: string[];

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    auth = TestBed.inject(AuthService);
    store = TestBed.inject(AccessTokenStore);
    http = TestBed.inject(HttpTestingController);

    users = [];
    codes = [];
    events = [];
  });

  afterEach(() => http.verify());

  function watch(source: Observable<unknown>): void {
    source.subscribe({
      next: (value) => {
        if (value === null || isUser(value)) {
          users.push(value);
        }
      },
      error: (error: unknown) => codes.push(errorCodeOf(error)),
      complete: () => events.push('complete'),
    });
  }

  function isUser(value: unknown): value is AuthenticatedUser {
    return typeof value === 'object' && value !== null && 'userId' in value;
  }

  describe('register', () => {
    it('posts the credentials and does not sign the account in', () => {
      auth.register({ email: 'new@example.com', password: 'Password01!' }).subscribe((response) => {
        events.push(response.userId);
      });

      const request = http.expectOne('/api/auth/register');
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toEqual({ email: 'new@example.com', password: 'Password01!' });

      request.flush({ userId: sessionResponse.userId, email: 'new@example.com' });

      expect(events).toEqual([sessionResponse.userId]);
      expect(auth.isAuthenticated()).toBe(false);
    });

    it('surfaces the error code for an address that is taken', () => {
      watch(auth.register({ email: 'taken@example.com', password: 'Password01!' }));

      http
        .expectOne('/api/auth/register')
        .flush(problem('auth.email_already_registered'), { status: 409, statusText: 'Conflict' });

      expect(codes).toEqual(['auth.email_already_registered']);
    });
  });

  describe('login', () => {
    it('sends remember-me and adopts the session', () => {
      watch(auth.login({ email: 'user@example.com', password: 'Password01!', rememberMe: true }));

      const request = http.expectOne('/api/auth/login');
      expect(request.request.body).toEqual({
        email: 'user@example.com',
        password: 'Password01!',
        rememberMe: true,
      });

      request.flush(sessionResponse);

      expect(users).toEqual([
        { userId: sessionResponse.userId, email: 'user@example.com', roles: ['User'] },
      ]);
      expect(auth.isAuthenticated()).toBe(true);
      expect(store.accessToken()).toBe(sessionResponse.accessToken);
    });

    it('leaves the store empty and keeps the error code when the password is wrong', () => {
      watch(auth.login({ email: 'user@example.com', password: 'wrong', rememberMe: false }));

      http.expectOne('/api/auth/login').flush(problem('auth.invalid_credentials'), unauthorized);

      expect(codes).toEqual(['auth.invalid_credentials']);
      expect(auth.isAuthenticated()).toBe(false);
    });
  });

  describe('refresh', () => {
    it('shares one request between callers that ask at the same time', () => {
      watch(auth.refresh());
      watch(auth.refresh());
      watch(auth.refresh());

      http.expectOne('/api/auth/refresh').flush(sessionResponse);

      expect(users).toHaveLength(3);
      expect(users.map((user) => user?.userId)).toEqual([
        sessionResponse.userId,
        sessionResponse.userId,
        sessionResponse.userId,
      ]);
    });

    it('posts no body, because the cookie is the only credential', () => {
      watch(auth.refresh());

      const request = http.expectOne('/api/auth/refresh');
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toBeNull();

      request.flush(sessionResponse);
    });

    it('issues a fresh request once the shared one has finished', () => {
      watch(auth.refresh());
      http.expectOne('/api/auth/refresh').flush(sessionResponse);

      watch(auth.refresh());
      http.expectOne('/api/auth/refresh').flush(sessionResponse);

      expect(users).toHaveLength(2);
    });

    it('clears the token and reports a reused refresh token to the caller', () => {
      store.accept(sessionResponse);

      watch(auth.refresh());
      http.expectOne('/api/auth/refresh').flush(problem('auth.refresh_token_reused'), unauthorized);

      expect(codes).toEqual(['auth.refresh_token_reused']);
      expect(auth.isAuthenticated()).toBe(false);
    });

    it('does not replay a failure to the next caller', () => {
      watch(auth.refresh());
      http.expectOne('/api/auth/refresh').flush(problem('auth.token_expired'), unauthorized);

      watch(auth.refresh());
      http.expectOne('/api/auth/refresh').flush(sessionResponse);

      expect(codes).toEqual(['auth.token_expired']);
      expect(users.map((user) => user?.userId)).toEqual([sessionResponse.userId]);
    });
  });

  describe('ensureSession', () => {
    it('asks the server once and reports the restored user', () => {
      watch(auth.ensureSession());
      http.expectOne('/api/auth/refresh').flush(sessionResponse);

      expect(users.map((user) => user?.email)).toEqual(['user@example.com']);

      watch(auth.ensureSession());

      http.expectNone('/api/auth/refresh');
      expect(users).toHaveLength(2);
    });

    it('answers null for an anonymous visitor without treating it as an error', () => {
      watch(auth.ensureSession());

      http.expectOne('/api/auth/refresh').flush(problem('auth.invalid_credentials'), unauthorized);

      expect(users).toEqual([null]);
      expect(codes).toEqual([]);
    });

    it('does not ask again after being told nobody is signed in', () => {
      watch(auth.ensureSession());
      http.expectOne('/api/auth/refresh').flush(problem('auth.invalid_credentials'), unauthorized);

      watch(auth.ensureSession());

      http.expectNone('/api/auth/refresh');
      expect(users).toEqual([null, null]);
    });

    it('answers from memory when a token is already held', () => {
      store.accept(sessionResponse);

      watch(auth.ensureSession());

      http.expectNone('/api/auth/refresh');
      expect(users.map((user) => user?.userId)).toEqual([sessionResponse.userId]);
    });
  });

  describe('logout', () => {
    it('revokes the session and forgets the token', () => {
      store.accept(sessionResponse);

      watch(auth.logout());
      const request = http.expectOne('/api/auth/logout');
      expect(request.request.method).toBe('POST');
      request.flush(null, noContent);

      expect(events).toEqual(['complete']);
      expect(auth.isAuthenticated()).toBe(false);
    });

    it('forgets the token even when the request fails', () => {
      store.accept(sessionResponse);

      watch(auth.logout());
      http.expectOne('/api/auth/logout').error(new ProgressEvent('offline'));

      expect(events).toEqual(['complete']);
      expect(codes).toEqual([]);
      expect(auth.isAuthenticated()).toBe(false);
    });

    it('makes the next ensureSession ask the server again', () => {
      store.accept(sessionResponse);

      watch(auth.logout());
      http.expectOne('/api/auth/logout').flush(null, noContent);

      watch(auth.ensureSession());

      http.expectOne('/api/auth/refresh').flush(problem('auth.invalid_credentials'), unauthorized);
    });
  });

  describe('the token-carrying endpoints', () => {
    it('verifies an email address without returning a session', () => {
      auth
        .verifyEmail({ userId: sessionResponse.userId, token: 'CfDJ8...' })
        .subscribe((response) => events.push(String(response.alreadyVerified)));

      const request = http.expectOne('/api/auth/verify-email');
      expect(request.request.body).toEqual({ userId: sessionResponse.userId, token: 'CfDJ8...' });
      request.flush({ alreadyVerified: true });

      expect(events).toEqual(['true']);
      expect(auth.isAuthenticated()).toBe(false);
    });

    it('asks for another verification link', () => {
      watch(auth.resendVerification({ email: 'user@example.com' }));

      const request = http.expectOne('/api/auth/resend-verification');
      expect(request.request.body).toEqual({ email: 'user@example.com' });
      request.flush(null, noContent);

      expect(events).toEqual(['complete']);
    });

    it('asks for a reset link', () => {
      watch(auth.forgotPassword({ email: 'user@example.com' }));

      const request = http.expectOne('/api/auth/forgot-password');
      expect(request.request.body).toEqual({ email: 'user@example.com' });
      request.flush(null);

      expect(events).toEqual(['complete']);
    });

    it('drops the local session when a password is reset', () => {
      store.accept(sessionResponse);

      watch(
        auth.resetPassword({
          userId: sessionResponse.userId,
          token: 'CfDJ8...',
          newPassword: 'Password02!',
        }),
      );

      const request = http.expectOne('/api/auth/reset-password');
      expect(request.request.body).toEqual({
        userId: sessionResponse.userId,
        token: 'CfDJ8...',
        newPassword: 'Password02!',
      });
      request.flush(null);

      expect(auth.isAuthenticated()).toBe(false);
    });
  });

  it('sends credentials on every auth call', () => {
    watch(auth.register({ email: 'a@example.com', password: 'Password01!' }));
    watch(auth.login({ email: 'a@example.com', password: 'Password01!', rememberMe: false }));
    watch(auth.refresh());
    watch(auth.logout());
    watch(auth.verifyEmail({ userId: sessionResponse.userId, token: 't' }));
    watch(auth.resendVerification({ email: 'a@example.com' }));
    watch(auth.forgotPassword({ email: 'a@example.com' }));
    watch(auth.resetPassword({ userId: sessionResponse.userId, token: 't', newPassword: 'p' }));

    const requests = http.match((request) => request.url.startsWith('/api/auth/'));

    expect(requests).toHaveLength(8);
    expect(requests.map((request) => request.request.withCredentials)).toEqual([
      true,
      true,
      true,
      true,
      true,
      true,
      true,
      true,
    ]);

    for (const request of requests) {
      if (request.request.url.endsWith('/login') || request.request.url.endsWith('/refresh')) {
        request.flush(sessionResponse);
      } else {
        request.flush(null, noContent);
      }
    }
  });
});
