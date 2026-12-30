import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { catchError, map, Observable, of, shareReplay, throwError } from 'rxjs';
import { AccessTokenStore } from './access-token-store';
import { oneTabAtATime } from './tab-lock';
import {
  AuthenticatedUser,
  AuthSession,
  AuthSessionResponse,
  SecurityOverview,
  ChangePasswordRequest,
  ForgotPasswordRequest,
  LoginRequest,
  RegisterRequest,
  RegisterResponse,
  ResendVerificationRequest,
  ResetPasswordRequest,
  VerifyEmailRequest,
  VerifyEmailResponse,
} from './auth.models';

const AUTH_BASE = '/api/auth';

const WITH_COOKIE = { withCredentials: true } as const;

// The tabs share one refresh cookie, and each refresh replaces it. Two at once would present the
// same cookie twice, which the server must treat as theft.
const REFRESH_LOCK = 'kvitton-auth-refresh';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly store = inject(AccessTokenStore);

  private inFlightRefresh: Observable<AuthenticatedUser> | null = null;

  private bootstrap: Observable<AuthenticatedUser | null> | null = null;

  readonly user = this.store.user;

  readonly isAuthenticated = this.store.isAuthenticated;

  readonly isAdmin = this.store.isAdmin;

  register(request: RegisterRequest): Observable<RegisterResponse> {
    return this.http.post<RegisterResponse>(`${AUTH_BASE}/register`, request, WITH_COOKIE);
  }

  login(request: LoginRequest): Observable<AuthenticatedUser> {
    return this.http
      .post<AuthSessionResponse>(`${AUTH_BASE}/login`, request, WITH_COOKIE)
      .pipe(map((response) => this.adopt(response)));
  }

  refresh(): Observable<AuthenticatedUser> {
    this.inFlightRefresh ??= oneTabAtATime(
      REFRESH_LOCK,
      this.http.post<AuthSessionResponse>(`${AUTH_BASE}/refresh`, null, WITH_COOKIE),
    ).pipe(
      map((response) => {
        this.inFlightRefresh = null;

        return this.adopt(response);
      }),
      catchError((error: unknown) => {
        this.inFlightRefresh = null;
        this.store.clear();

        return throwError(() => error);
      }),
      shareReplay({ bufferSize: 1, refCount: false }),
    );

    return this.inFlightRefresh;
  }

  ensureSession(): Observable<AuthenticatedUser | null> {
    const current = this.store.user();

    if (current !== null) {
      return of(current);
    }

    this.bootstrap ??= this.refresh().pipe(
      catchError(() => of(null)),
      shareReplay({ bufferSize: 1, refCount: false }),
    );

    return this.bootstrap;
  }

  logout(): Observable<void> {
    return this.http.post<void>(`${AUTH_BASE}/logout`, null, WITH_COOKIE).pipe(
      catchError(() => of(undefined)),
      map(() => {
        this.forget();
      }),
    );
  }

  verifyEmail(request: VerifyEmailRequest): Observable<VerifyEmailResponse> {
    return this.http.post<VerifyEmailResponse>(`${AUTH_BASE}/verify-email`, request, WITH_COOKIE);
  }

  resendVerification(request: ResendVerificationRequest): Observable<void> {
    return this.http.post<void>(`${AUTH_BASE}/resend-verification`, request, WITH_COOKIE);
  }

  forgotPassword(request: ForgotPasswordRequest): Observable<void> {
    return this.http.post<void>(`${AUTH_BASE}/forgot-password`, request, WITH_COOKIE);
  }

  resetPassword(request: ResetPasswordRequest): Observable<void> {
    return this.http.post<void>(`${AUTH_BASE}/reset-password`, request, WITH_COOKIE).pipe(
      map(() => {
        this.forget();
      }),
    );
  }

  changePassword(request: ChangePasswordRequest): Observable<void> {
    return this.http.post<void>(`${AUTH_BASE}/change-password`, request, WITH_COOKIE);
  }

  listSessions(): Observable<readonly AuthSession[]> {
    return this.http.get<readonly AuthSession[]>(`${AUTH_BASE}/sessions`, WITH_COOKIE);
  }

  revokeSession(sessionId: string): Observable<void> {
    return this.http.delete<void>(`${AUTH_BASE}/sessions/${sessionId}`, WITH_COOKIE);
  }

  security(): Observable<SecurityOverview> {
    return this.http.get<SecurityOverview>(AUTH_BASE + '/security', WITH_COOKIE);
  }

  logoutOthers(): Observable<void> {
    return this.http.post<void>(AUTH_BASE + '/logout-others', null, WITH_COOKIE);
  }

  logoutAll(): Observable<void> {
    return this.http.post<void>(`${AUTH_BASE}/logout-all`, null, WITH_COOKIE).pipe(
      map(() => {
        this.forget();
      }),
    );
  }

  forget(): void {
    this.store.clear();
    this.inFlightRefresh = null;
    this.bootstrap = null;
  }

  private adopt(response: AuthSessionResponse): AuthenticatedUser {
    this.bootstrap = null;

    return this.store.accept(response);
  }
}
