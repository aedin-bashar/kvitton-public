import { TestBed } from '@angular/core/testing';
import { InsightsPeriod } from '../data-access/insights-period';
import { InsightsMonthPicker } from './insights-month-picker';

describe('InsightsMonthPicker', () => {
  beforeEach(() => {
    sessionStorage.clear();
    localStorage.clear();
    sessionStorage.setItem('kvitton.insights.month', 'current');
  });
  afterEach(() => sessionStorage.clear());
  function render() {
    const period = TestBed.inject(InsightsPeriod);
    period.observeCurrent('2026-10-01');
    const fixture = TestBed.createComponent(InsightsMonthPicker);
    fixture.detectChanges();
    return { fixture, period, root: fixture.nativeElement as HTMLElement };
  }
  it('disables the future arrow and exposes accessible button names', () => {
    const { root } = render();
    const arrows = root.querySelectorAll<HTMLButtonElement>('button[aria-label]');
    expect(arrows[0].getAttribute('aria-label')).toBe('Föregående månad');
    expect(arrows[1].disabled).toBe(true);
    arrows[0].click();
    expect(TestBed.inject(InsightsPeriod).month()).toBe('2026-09');
  });
  it('applies month and year, closes the chooser and returns focus', () => {
    const { root, fixture, period } = render();
    const summary = root.querySelector('summary')!;
    summary.click();
    fixture.detectChanges();
    Array.from(root.querySelectorAll('button'))
      .find((b) => b.textContent.trim() === 'Välj månad')!
      .click();
    fixture.detectChanges();
    const month = root.querySelector('select')!;
    month.value = '7';
    month.dispatchEvent(new Event('change'));
    const year = root.querySelector('input')!;
    year.value = '2025';
    year.dispatchEvent(new Event('input'));
    root.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    fixture.detectChanges();
    expect(period.month()).toBe('2025-07');
    expect(root.querySelector('details')!.open).toBe(false);
    expect(document.activeElement).toBe(summary);
  });
  it('rejects a future selection and Escape closes without changing the month', () => {
    const { root, fixture, period } = render();
    root.querySelector('summary')!.click();
    fixture.detectChanges();
    Array.from(root.querySelectorAll('button'))
      .find((b) => b.textContent.trim() === 'Välj månad')!
      .click();
    fixture.detectChanges();
    const month = root.querySelector('select')!;
    month.value = '12';
    month.dispatchEvent(new Event('change'));
    root.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    fixture.detectChanges();
    expect(period.month()).toBe('2026-10');
    expect(root.querySelector('[role=alert]')).not.toBeNull();
    root
      .querySelector('details')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    expect(root.querySelector('details')!.open).toBe(false);
  });
});
