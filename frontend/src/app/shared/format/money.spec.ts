import { amountFormatter } from './money';

describe('amountFormatter', () => {
  it('groups thousands the way the chosen language does', () => {
    expect(amountFormatter('sv')(1250.5)).toBe('1\u00a0250,5');
    expect(amountFormatter('en')(1250.5)).toBe('1,250.5');
  });

  it('shows a dash for a month without a value', () => {
    expect(amountFormatter('sv')(null)).toBe('—');
  });
});
