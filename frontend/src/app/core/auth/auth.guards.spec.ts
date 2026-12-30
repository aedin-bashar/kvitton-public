import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { runInInjectionContext, Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  provideRouter,
  Router,
  RouterStateSnapshot,
  UrlTree,
} from '@angular/router';
import { isObservable, Observable } from 'rxjs';
import { AccessTokenStore } from './access-token-store';
import { adminGuard, anonymousGuard, authGuard } from './auth.guards';
import { AuthSessionResponse } from './auth.models';

const sessionResponse: AuthSessionResponse = {
  accessToken: 'header.payload.signature',
  expiresAtUtc: '2026-07-31T10:15:00+00:00',
  userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
  email: 'user@example.com',
  roles: ['User'],
};

const unauthorized = { status: 401, statusText: 'Unauthorized' };

describe('the auth guards', () => {
  let injector: Injector;
  let store: AccessTokenStore;
  let router: Router;
  let http: HttpTestingController;

  let decisions: (boolean | string)[];

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });

    injector = TestBed.inject(Injector);
    store = TestBed.inject(AccessTokenStore);
    router = TestBed.inject(Router);
    http = TestBed.inject(HttpTestingController);
    decisions = [];
  });

  afterEach(() => http.verify());

  function run(guard: typeof authGuard, url: string): void {
    const state = { url } as RouterStateSnapshot;
    const route = {} as ActivatedRouteSnapshot;

    const result = runInInjectionContext(injector, () => guard(route, state));

    if (!isObservable(result)) {
      throw new Error('The guards answer asynchronously; this one did not.');
    }

    (result as Observable<boolean | UrlTree>).subscribe((decision) => {
      decisions.push(decision === true ? true : router.serializeUrl(decision as UrlTree));
    });
  }

  describe('authGuard', () => {
    it('lets a signed-in user through without asking the server', () => {
      store.accept(sessionResponse);

      run(authGuard, '/receipts');

      http.expectNone('/api/auth/refresh');
      expect(decisions).toEqual([true]);
    });

    it('restores a session from the refresh cookie on a cold load', () => {
      run(authGuard, '/receipts');

      http.expectOne('/api/auth/refresh').flush(sessionResponse);

      expect(decisions).toEqual([true]);
      expect(store.isAuthenticated()).toBe(true);
    });

    it('redirects to the login form with the route it was going to', () => {
      run(authGuard, '/receipts/42');

      http.expectOne('/api/auth/refresh').flush(null, unauthorized);

      expect(decisions).toEqual(['/login?returnUrl=%2Freceipts%2F42']);
    });

    it('makes one refresh when several routes are guarded at once', () => {
      run(authGuard, '/receipts');
      run(authGuard, '/receipts/42');
      run(adminGuard, '/admin');

      http.expectOne('/api/auth/refresh').flush(sessionResponse);

      expect(decisions).toHaveLength(3);
    });
  });

  describe('adminGuard', () => {
    it('lets an admin through', () => {
      store.accept({ ...sessionResponse, roles: ['User', 'Admin'] });

      run(adminGuard, '/admin');

      expect(decisions).toEqual([true]);
    });

    it('sends a signed-in user without the role home', () => {
      store.accept(sessionResponse);

      run(adminGuard, '/admin/users');

      expect(decisions).toEqual(['/home']);
    });

    it('sends an anonymous caller to the login form, not home', () => {
      run(adminGuard, '/admin/users');

      http.expectOne('/api/auth/refresh').flush(null, unauthorized);

      expect(decisions).toEqual(['/login?returnUrl=%2Fadmin%2Fusers']);
    });

    it('is not fooled by a role that merely contains the word', () => {
      store.accept({ ...sessionResponse, roles: ['NotAdmin'] });

      run(adminGuard, '/admin');

      expect(decisions).toEqual(['/home']);
    });
  });

  describe('anonymousGuard', () => {
    it('lets a visitor with no session see the landing page', () => {
      run(anonymousGuard, '/');

      http.expectOne('/api/auth/refresh').flush(null, unauthorized);

      expect(decisions).toEqual([true]);
    });

    it('sends a signed-in user home instead', () => {
      store.accept(sessionResponse);

      run(anonymousGuard, '/');

      expect(decisions).toEqual(['/home']);
    });

    it('shares the one bootstrap refresh with the other guards', () => {
      run(anonymousGuard, '/');
      run(authGuard, '/receipts');

      http.expectOne('/api/auth/refresh').flush(sessionResponse);

      expect(decisions).toEqual(['/home', true]);
    });
  });
});
