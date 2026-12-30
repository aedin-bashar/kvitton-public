import {
  HttpContextToken,
  HttpErrorResponse,
  HttpInterceptorFn,
  HttpRequest,
} from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';
import { AccessTokenStore } from '../auth/access-token-store';
import { LOGIN_ROUTE } from '../auth/auth.paths';
import { AuthService } from '../auth/auth.service';

const API_PREFIX = '/api/';

const NO_REFRESH_ON_401: readonly string[] = ['/api/auth/refresh', '/api/auth/login'];

const REPLAYED = new HttpContextToken<boolean>(() => false);

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith(API_PREFIX)) {
    return next(request);
  }

  const store = inject(AccessTokenStore);
  const auth = inject(AuthService);
  const router = inject(Router);

  return next(withBearer(request, store.accessToken())).pipe(
    catchError((error: unknown) => {
      if (!isExpiredToken(request, error)) {
        return throwError(() => error);
      }

      return auth.refresh().pipe(
        catchError((refreshFailure: unknown) => {
          auth.forget();
          sendToLogin(router);

          return throwError(() => refreshFailure);
        }),
        switchMap(() => next(replayOf(request, store.accessToken()))),
      );
    }),
  );
};

function isExpiredToken(request: HttpRequest<unknown>, error: unknown): boolean {
  return (
    error instanceof HttpErrorResponse &&
    error.status === 401 &&
    !request.context.get(REPLAYED) &&
    !NO_REFRESH_ON_401.includes(pathOf(request.url))
  );
}

function withBearer(request: HttpRequest<unknown>, token: string | null): HttpRequest<unknown> {
  return token === null
    ? request
    : request.clone({ setHeaders: { Authorization: `Bearer ${token}` } });
}

function replayOf(request: HttpRequest<unknown>, token: string | null): HttpRequest<unknown> {
  return withBearer(request.clone({ context: request.context.set(REPLAYED, true) }), token);
}

function sendToLogin(router: Router): void {
  const current = router.url;

  if (current.startsWith(LOGIN_ROUTE)) {
    return;
  }

  router.navigate([LOGIN_ROUTE], { queryParams: { returnUrl: current } }).catch(() => {});
}

function pathOf(url: string): string {
  const end = url.search(/[?#]/);

  return end === -1 ? url : url.slice(0, end);
}
