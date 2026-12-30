const PENDING_EMAIL_KEY = 'kvitton.pending_email';

export function rememberPendingEmail(email: string): void {
  try {
    globalThis.sessionStorage?.setItem(PENDING_EMAIL_KEY, email);
  } catch {}
}

export function recallPendingEmail(): string | null {
  try {
    return globalThis.sessionStorage?.getItem(PENDING_EMAIL_KEY) ?? null;
  } catch {
    return null;
  }
}

export function forgetPendingEmail(): void {
  try {
    globalThis.sessionStorage?.removeItem(PENDING_EMAIL_KEY);
  } catch {}
}
