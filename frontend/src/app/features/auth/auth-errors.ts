import { HttpErrorResponse } from '@angular/common/http';
import { ErrorCode, problemDetailsOf } from '../../core/api/problem-details';
import { TranslationParams } from '../../core/i18n/translation.service';
import { TranslationKey } from '../../core/i18n/translations';

export interface AuthFailure {
  readonly key: TranslationKey;
  readonly params?: TranslationParams;

  readonly traceId: string | null;
}

export function authFailure(error: unknown, validationKey?: TranslationKey): AuthFailure {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return { key: 'error.offline', traceId: null };
  }

  const problem = problemDetailsOf(error);

  switch (problem?.errorCode) {
    case ErrorCode.InvalidCredentials:
      return { key: 'error.invalidCredentials', traceId: null };

    case ErrorCode.AccountLocked:
      return { key: 'error.accountLocked', traceId: null };

    case ErrorCode.EmailNotVerified:
      return { key: 'error.emailNotVerified', traceId: null };

    case ErrorCode.EmailAlreadyRegistered:
      return { key: 'error.emailAlreadyRegistered', traceId: null };

    case ErrorCode.TokenExpired:
      return { key: 'error.tokenExpired', traceId: null };

    case ErrorCode.ValidationFailed:
      return { key: validationKey ?? 'error.validationFailed', traceId: null };

    case ErrorCode.RateLimitExceeded:
      return typeof problem.retryAfterSeconds === 'number'
        ? {
            key: 'error.rateLimited',
            params: { seconds: problem.retryAfterSeconds },
            traceId: null,
          }
        : { key: 'error.rateLimitedSoon', traceId: null };

    default:
      return { key: 'error.unexpected', traceId: problem?.traceId ?? null };
  }
}
