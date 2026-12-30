export const KvittonRole = {
  User: 'User',
  Admin: 'Admin',
} as const;

export type KvittonRole = (typeof KvittonRole)[keyof typeof KvittonRole];

export interface RegisterRequest {
  readonly email: string;

  readonly password: string;
}

export interface RegisterResponse {
  readonly userId: string;
  readonly email: string;
}

export interface LoginRequest {
  readonly code?: string;
  readonly email: string;
  readonly password: string;

  readonly rememberMe: boolean;
}

export interface AuthSessionResponse {
  readonly accessToken: string;

  readonly expiresAtUtc: string;

  readonly userId: string;
  readonly email: string;

  readonly roles: readonly string[];
}

export interface AuthenticatedUser {
  readonly userId: string;
  readonly email: string;
  readonly roles: readonly string[];
}

export interface VerifyEmailRequest {
  readonly userId: string;
  readonly token: string;
}

export interface VerifyEmailResponse {
  readonly alreadyVerified: boolean;
}

export interface ResendVerificationRequest {
  readonly email: string;
}

export interface ForgotPasswordRequest {
  readonly email: string;
}

export interface ResetPasswordRequest {
  readonly userId: string;
  readonly token: string;
  readonly newPassword: string;
}

export interface ChangePasswordRequest {
  readonly currentPassword: string;
  readonly newPassword: string;
}

export interface AuthSession {
  readonly id: string;

  readonly deviceLabel: string | null;

  readonly ipAddress: string;

  readonly lastActiveAtUtc: string;

  readonly expiresAtUtc: string;

  readonly isCurrent: boolean;
}

export interface SecurityOverview {
  readonly passwordChangedAtUtc: string | null;
}
