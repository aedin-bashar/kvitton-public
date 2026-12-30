import { TestBed } from '@angular/core/testing';
import { TranslationService } from '../../../core/i18n/translation.service';
import { InsightsPeriod } from './insights-period';

describe('InsightsPeriod calendar navigation', () => {
  beforeEach(() => {
    sessionStorage.clear();
    localStorage.clear();
    sessionStorage.setItem('kvitton.insights.month', 'current');
  });
  afterEach(() => {
    sessionStorage.clear();
    localStorage.clear();
  });
  it('defaults to all history and restores exact custom dates', () => {
    sessionStorage.clear();
    const state = TestBed.inject(InsightsPeriod);
    expect(state.label()).toBe('Hela perioden');
    expect(state.range()).toEqual({
      from: '1900-01-01',
      to: new Date().toISOString().slice(0, 10),
    });
    expect(state.custom('2024-02-30', '2024-03-01')).toBe(false);
    expect(state.custom('2024-03-01', '2024-02-29')).toBe(false);
    expect(state.custom('2024-02-29', '2024-03-01')).toBe(true);
    TestBed.resetTestingModule();
    expect(TestBed.inject(InsightsPeriod).range()).toEqual({
      from: '2024-02-29',
      to: '2024-03-01',
    });
  });
  function period(): InsightsPeriod {
    const value = TestBed.inject(InsightsPeriod);
    value.observeCurrent('2026-10-01');
    return value;
  }
  it('crosses year boundaries in both directions', () => {
    const value = period();
    value.select('2026-01');
    value.shift(-1);
    expect(value.month()).toBe('2025-12');
    value.shift(1);
    expect(value.month()).toBe('2026-01');
  });
  it('uses inclusive leap-month bounds, independent of DST', () => {
    const value = period();
    value.select('2024-02');
    expect(value.range()).toEqual({ from: '2024-02-01', to: '2024-02-29' });
    value.select('2025-02');
    expect(value.range().to).toBe('2025-02-28');
    value.select('2026-03');
    expect(value.range().to).toBe('2026-03-31');
  });
  it('rejects future, malformed and pre-minimum values without losing selection', () => {
    const value = period();
    value.select('2026-07');
    for (const invalid of ['2026-11', '1899-12', '2026-00', '2026-13', '2026-7', '', 'NaN-07']) {
      expect(value.select(invalid)).toBe(false);
      expect(value.month()).toBe('2026-07');
    }
    value.select('1900-01');
    value.shift(-1);
    expect(value.month()).toBe('1900-01');
    expect(value.canPrevious()).toBe(false);
  });
  it('retains an explicit month through route reconstruction and clears it on reset', () => {
    const value = period();
    value.select('2026-07');
    expect(sessionStorage.getItem('kvitton.insights.month')).toBe('2026-07');
    TestBed.resetTestingModule();
    const restored = TestBed.inject(InsightsPeriod);
    expect(restored.month()).toBe('2026-07');
    restored.reset();
    expect(restored.selected()).toBeNull();
    expect(restored.canNext()).toBe(false);
    expect(sessionStorage.getItem('kvitton.insights.month')).toBe('current');
  });
  it('ignores a malformed persisted month', () => {
    sessionStorage.setItem('kvitton.insights.month', 'garbage');
    expect(period().isAll()).toBe(true);
  });
  it('keeps navigation usable if browser storage throws', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('blocked');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('blocked');
    });
    const value = period();
    expect(value.select('2026-07')).toBe(true);
    expect(value.month()).toBe('2026-07');
    vi.restoreAllMocks();
  });
  it('uses Swedish and English month names and API default dates', () => {
    const value = period();
    expect(value.params().keys()).toEqual([]);
    value.select('2026-07');
    expect(value.label()).toBe('Juli 2026');
    TestBed.inject(TranslationService).use('en');
    expect(value.label()).toBe('July 2026');
    expect(value.params().get('to')).toBe('2026-07-31');
  });
});
