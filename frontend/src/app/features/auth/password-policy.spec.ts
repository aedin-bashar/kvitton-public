import { FormControl } from '@angular/forms';
import {
  meetsPolicy,
  passwordPolicyValidator,
  passwordRules,
  passwordStrength,
} from './password-policy';

describe('the password policy', () => {
  const good = 'Kvitto12345';

  it('accepts the policy from spec §8.1', () => {
    expect(meetsPolicy(good)).toBe(true);
  });

  it('does not require a symbol', () => {
    expect(meetsPolicy('Abcdefghi1')).toBe(true);
  });

  it.each([
    ['too short', 'Kvitto1'],
    ['no upper case', 'kvitto12345'],
    ['no lower case', 'KVITTO12345'],
    ['no digit', 'Kvittokvitto'],
  ])('rejects a password with %s', (_reason, password) => {
    expect(meetsPolicy(password)).toBe(false);
  });

  it('reports which rules are met, in the order the meter draws them', () => {
    expect(passwordRules('kvittokvitto').map((rule) => rule.met)).toEqual([true, false, false]);
  });

  describe('the strength meter', () => {
    it.each([
      ['nothing typed', '', 0],
      ['no rule met', 'kvitto', 0],
      ['one rule met', 'Kvitto', 1],
      ['two rules met', 'Kvitto1', 2],
      ['every rule met', 'Kvitto1234', 3],
      ['every rule met and long', 'Kvitto12345678', 4],
    ])('fills %s to %s bars', (_case, password, expected) => {
      expect(passwordStrength(password)).toBe(expected);
    });

    it('leaves a valid password three bars, not four', () => {
      expect(meetsPolicy('Kvitto1234')).toBe(true);
      expect(passwordStrength('Kvitto1234')).toBe(3);
    });
  });

  describe('the validator', () => {
    it('passes a policy-compliant password', () => {
      expect(passwordPolicyValidator(new FormControl(good, { nonNullable: true }))).toBeNull();
    });

    it('fails one that is short', () => {
      expect(passwordPolicyValidator(new FormControl('Abc1', { nonNullable: true }))).toEqual({
        policy: true,
      });
    });

    it('says nothing about an empty field', () => {
      expect(passwordPolicyValidator(new FormControl('', { nonNullable: true }))).toBeNull();
    });
  });
});
