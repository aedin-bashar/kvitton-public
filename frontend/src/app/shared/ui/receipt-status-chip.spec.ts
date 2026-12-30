import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TranslationService } from '../../core/i18n/translation.service';
import { ReceiptStatusChip } from './receipt-status-chip';

interface Inputs {
  readonly status?: string;
  readonly waitingReason?: string | null;
  readonly nextAutomaticRetryAtUtc?: string | null;
}

const RENEWAL = '2026-09-01T00:15:00+00:00';

async function render(inputs: Inputs = {}): Promise<ComponentFixture<ReceiptStatusChip>> {
  const fixture = TestBed.createComponent(ReceiptStatusChip);

  fixture.componentRef.setInput('status', inputs.status ?? 'WaitingForQuota');
  fixture.componentRef.setInput('waitingReason', inputs.waitingReason ?? null);
  fixture.componentRef.setInput('nextAutomaticRetryAtUtc', inputs.nextAutomaticRetryAtUtc ?? null);
  await fixture.whenStable();

  return fixture;
}

function host(fixture: ComponentFixture<ReceiptStatusChip>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function chip(fixture: ComponentFixture<ReceiptStatusChip>): HTMLElement | null {
  return host(fixture).querySelector<HTMLElement>('.chip');
}

function tooltip(fixture: ComponentFixture<ReceiptStatusChip>): HTMLElement | null {
  return host(fixture).querySelector<HTMLElement>('[role="tooltip"]');
}

describe('the receipt status chip', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
  });

  afterEach(() => localStorage.clear());

  it.each([
    ['Uploaded', 'chip-queued', '⏱ Läser kvittot'],
    ['Queued', 'chip-queued', '⏱ Läser kvittot'],
    ['Processing', 'chip-processing', '◐ Läser kvittot'],
    ['WaitingForQuota', 'chip-waiting', '⏳ Väntar på månadskvot'],
    ['NeedsReview', 'chip-saved', '✓ Sparat'],
    ['Confirmed', 'chip-saved', '✓ Sparat'],
    ['Failed', 'chip-failed', '⚠ Bearbetning misslyckades'],
  ])('draws %s as the mockup draws it', async (status, className, drawn) => {
    const fixture = await render({ status });

    expect(chip(fixture)?.classList.contains(className)).toBe(true);
    expect(chip(fixture)?.textContent?.trim().replace(/\s+/g, ' ')).toBe(drawn);
  });

  it('hides the glyph from a screen reader and keeps the label as text', async () => {
    const fixture = await render();

    expect(host(fixture).querySelector('[aria-hidden="true"]')?.textContent?.trim()).toBe('⏳');
    expect(chip(fixture)?.getAttribute('aria-label')).toBe('Väntar på månadskvot');
  });

  it('is reachable by keyboard and describes itself', async () => {
    const fixture = await render({
      waitingReason: 'MonthlyFreeQuotaExhausted',
      nextAutomaticRetryAtUtc: RENEWAL,
    });

    expect(chip(fixture)?.getAttribute('tabindex')).toBe('0');
    expect(tooltip(fixture)?.id).toBeTruthy();
    expect(chip(fixture)?.getAttribute('aria-describedby')).toBe(tooltip(fixture)?.id);
  });

  it('gives each tooltip an id of its own', async () => {
    const first = await render();
    const second = await render();

    expect(tooltip(first)?.id).not.toBe(tooltip(second)?.id);
  });

  it('says the month is spent, and when it renews', async () => {
    const fixture = await render({
      waitingReason: 'MonthlyFreeQuotaExhausted',
      nextAutomaticRetryAtUtc: RENEWAL,
    });

    expect(tooltip(fixture)?.textContent).toContain('Den fria månadskvoten');
    expect(tooltip(fixture)?.textContent).toContain('förnyas 1 september');
    expect(tooltip(fixture)?.textContent).toContain('Du behöver inte göra något.');
  });

  it('promises the behaviour and not a day when there is no date', async () => {
    const fixture = await render({ waitingReason: 'MonthlyFreeQuotaExhausted' });

    expect(tooltip(fixture)?.textContent).toContain('när kvoten förnyas.');
    expect(tooltip(fixture)?.textContent).not.toContain('{date}');
  });

  it('says a personal cap differently from the shared month', async () => {
    const fixture = await render({
      waitingReason: 'UserMonthlyCapReached',
      nextAutomaticRetryAtUtc: RENEWAL,
    });

    expect(tooltip(fixture)?.textContent).toContain('Du har använt dina kvitton');
    expect(tooltip(fixture)?.textContent).toContain('din kvot förnyas 1 september');
    expect(tooltip(fixture)?.textContent).not.toContain('Den fria månadskvoten');
  });

  it('says the provider is not answering, without inventing a date', async () => {
    const fixture = await render({ waitingReason: 'ProviderUnavailable' });

    expect(tooltip(fixture)?.textContent).toContain('tillfälligt otillgänglig');
    expect(tooltip(fixture)?.textContent).toContain('när tjänsten svarar igen');
  });

  it.each([null, 'SomethingThisBuildHasNotMet'])(
    'still explains itself when the reason is %s',
    async (waitingReason) => {
      const fixture = await render({ waitingReason });

      expect(tooltip(fixture)?.textContent?.trim()).toBe(
        'Kvittot är sparat och bearbetas automatiskt. Du behöver inte göra något.',
      );
    },
  );

  it('offers nothing to press, and nothing red', async () => {
    const fixture = await render({
      waitingReason: 'MonthlyFreeQuotaExhausted',
      nextAutomaticRetryAtUtc: RENEWAL,
    });

    expect(host(fixture).querySelector('button')).toBeNull();
    expect(host(fixture).querySelector('a')).toBeNull();
    expect(host(fixture).querySelector('.chip-failed, .alert-danger')).toBeNull();
    expect(host(fixture).querySelector('.alert-warn')).not.toBeNull();
    expect(host(fixture).textContent).not.toContain('Försök igen');
  });

  it.each(['Uploaded', 'Queued', 'Processing', 'NeedsReview', 'Confirmed', 'Failed'])(
    'leaves %s as a plain label',
    async (status) => {
      const fixture = await render({ status });

      expect(chip(fixture)?.hasAttribute('tabindex')).toBe(false);
      expect(chip(fixture)?.hasAttribute('aria-describedby')).toBe(false);
      expect(tooltip(fixture)).toBeNull();
    },
  );

  it('is dismissed with Escape, and comes back after the focus leaves', async () => {
    const fixture = await render({ waitingReason: 'MonthlyFreeQuotaExhausted' });
    const element = chip(fixture);

    expect(tooltip(fixture)?.classList.contains('tip-off')).toBe(false);

    element?.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await fixture.whenStable();

    expect(tooltip(fixture)?.classList.contains('tip-off')).toBe(true);

    element?.dispatchEvent(new FocusEvent('blur'));
    await fixture.whenStable();

    expect(tooltip(fixture)?.classList.contains('tip-off')).toBe(false);
  });

  it('comes back after the pointer leaves as well', async () => {
    const fixture = await render({ waitingReason: 'MonthlyFreeQuotaExhausted' });

    chip(fixture)?.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await fixture.whenStable();

    expect(tooltip(fixture)?.classList.contains('tip-off')).toBe(true);

    host(fixture).dispatchEvent(new MouseEvent('mouseleave'));
    await fixture.whenStable();

    expect(tooltip(fixture)?.classList.contains('tip-off')).toBe(false);
  });

  it('is its own positioning anchor', async () => {
    const fixture = await render();

    expect(host(fixture).classList.contains('tip-anchor')).toBe(true);
  });

  it('speaks English when the language does', async () => {
    TestBed.inject(TranslationService).use('en');

    const fixture = await render({
      waitingReason: 'MonthlyFreeQuotaExhausted',
      nextAutomaticRetryAtUtc: RENEWAL,
    });

    expect(chip(fixture)?.textContent).toContain('Waiting for monthly quota');
    expect(chip(fixture)?.getAttribute('aria-label')).toBe('Waiting for monthly quota');
    expect(tooltip(fixture)?.textContent).toContain(
      'The monthly free receipt-processing quota has been used.',
    );
    expect(tooltip(fixture)?.textContent).toContain('renews on September 1');
  });

  it('draws nothing for a status this build has never heard of', async () => {
    const fixture = await render({ status: 'Reticulating' });

    expect(chip(fixture)).toBeNull();
    expect(tooltip(fixture)).toBeNull();
    expect(host(fixture).textContent?.trim()).toBe('');
  });
});
