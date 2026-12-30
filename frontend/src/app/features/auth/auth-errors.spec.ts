import { HttpErrorResponse } from '@angular/common/http';
import { ProblemDetails } from '../../core/api/problem-details';
import { authFailure } from './auth-errors';

function problem(status: number, body: ProblemDetails): HttpErrorResponse {
  return new HttpErrorResponse({ status, error: body });
}

describe('authFailure', () => {
  it.each([
    ['auth.invalid_credentials', 401, 'error.invalidCredentials'],
    ['auth.account_locked', 403, 'error.accountLocked'],
    ['auth.email_not_verified', 403, 'error.emailNotVerified'],
    ['auth.email_already_registered', 409, 'error.emailAlreadyRegistered'],
    ['auth.token_expired', 400, 'error.tokenExpired'],
    ['validation.failed', 400, 'error.validationFailed'],
  ])('maps %s to a message of its own', (errorCode, status, key) => {
    expect(authFailure(problem(status, { errorCode })).key).toBe(key);
  });

  it('lets a form say what validation.failed means to it', () => {
    const failure = authFailure(
      problem(400, { errorCode: 'validation.failed' }),
      'form.password.policy',
    );

    expect(failure.key).toBe('form.password.policy');
  });

  it('repeats the retry delay the rate limiter sent', () => {
    const failure = authFailure(
      problem(429, { errorCode: 'rate_limit.exceeded', retryAfterSeconds: 60 }),
    );

    expect(failure).toEqual({ key: 'error.rateLimited', params: { seconds: 60 }, traceId: null });
  });

  it('falls back to a vaguer wait when the delay is missing', () => {
    expect(authFailure(problem(429, { errorCode: 'rate_limit.exceeded' })).key).toBe(
      'error.rateLimitedSoon',
    );
  });

  it('handles a failure with no Problem Details body', () => {
    const failure = authFailure(new HttpErrorResponse({ status: 401, error: null }));

    expect(failure).toEqual({ key: 'error.unexpected', traceId: null });
  });

  it('shows the trace id when nothing else explains the failure', () => {
    const failure = authFailure(problem(500, { errorCode: 'internal.error', traceId: 'abc-123' }));

    expect(failure).toEqual({ key: 'error.unexpected', traceId: 'abc-123' });
  });

  it('tells a disconnected client that it is disconnected', () => {
    const failure = authFailure(new HttpErrorResponse({ status: 0 }));

    expect(failure).toEqual({ key: 'error.offline', traceId: null });
  });

  it('never surfaces a trace id next to a message the user can act on', () => {
    const failure = authFailure(
      problem(401, { errorCode: 'auth.invalid_credentials', traceId: 'abc-123' }),
    );

    expect(failure.traceId).toBeNull();
  });
});
