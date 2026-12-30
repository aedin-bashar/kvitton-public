import { AbstractControl, ValidationErrors } from '@angular/forms';
import { TranslationKey } from '../../core/i18n/translations';

export interface PasswordRule {
  readonly label: TranslationKey;
  readonly met: boolean;
}

const MINIMUM_LENGTH = 10;

const STRONG_LENGTH = 14;

export function passwordRules(password: string): readonly PasswordRule[] {
  return [
    { label: 'password.rule.length', met: password.length >= MINIMUM_LENGTH },
    { label: 'password.rule.case', met: /\p{Lu}/u.test(password) && /\p{Ll}/u.test(password) },
    { label: 'password.rule.digit', met: /[0-9]/.test(password) },
  ];
}

export function meetsPolicy(password: string): boolean {
  return passwordRules(password).every((rule) => rule.met);
}

export function passwordPolicyValidator(control: AbstractControl): ValidationErrors | null {
  const value = control.value as string;

  return value.length === 0 || meetsPolicy(value) ? null : { policy: true };
}

export function passwordStrength(password: string): number {
  if (password.length === 0) {
    return 0;
  }

  const met = passwordRules(password).filter((rule) => rule.met).length;

  return met === 3 && password.length >= STRONG_LENGTH ? 4 : met;
}
