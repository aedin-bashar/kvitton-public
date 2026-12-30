import { HttpErrorResponse } from '@angular/common/http';

export interface ProblemDetails {
  readonly type?: string;
  readonly title?: string;
  readonly status?: number;
  readonly detail?: string;
  readonly instance?: string;

  readonly errorCode?: string;

  readonly traceId?: string;

  readonly errors?: Readonly<Record<string, readonly string[]>>;

  readonly retryAfterSeconds?: number;
}

export const ErrorCode = {
  InvalidCredentials: 'auth.invalid_credentials',
  EmailNotVerified: 'auth.email_not_verified',
  AccountLocked: 'auth.account_locked',
  TokenExpired: 'auth.token_expired',
  RefreshTokenReused: 'auth.refresh_token_reused',
  EmailAlreadyRegistered: 'auth.email_already_registered',
  FileTypeNotSupported: 'receipt.file_type_not_supported',
  FileTooLarge: 'receipt.file_too_large',
  FileCorrupt: 'receipt.file_corrupt',
  DuplicateExact: 'receipt.duplicate_exact',
  NotFound: 'receipt.not_found',
  InvalidState: 'receipt.invalid_state',
  CategoryNotFound: 'category.not_found',
  MerchantNotFound: 'merchant.not_found',
  ValidationFailed: 'validation.failed',
  RateLimitExceeded: 'rate_limit.exceeded',
  InternalError: 'internal.error',
} as const;

export type ErrorCode = (typeof ErrorCode)[keyof typeof ErrorCode];

export function problemDetailsOf(error: unknown): ProblemDetails | null {
  if (!(error instanceof HttpErrorResponse)) {
    return null;
  }

  const body: unknown = error.error;

  if (typeof body === 'string') {
    try {
      return asProblemDetails(JSON.parse(body));
    } catch {
      return null;
    }
  }

  return asProblemDetails(body);
}

export function errorCodeOf(error: unknown): string | null {
  const code = problemDetailsOf(error)?.errorCode;

  return typeof code === 'string' ? code : null;
}

function asProblemDetails(body: unknown): ProblemDetails | null {
  return typeof body === 'object' && body !== null ? (body as ProblemDetails) : null;
}
