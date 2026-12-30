import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TranslationService } from '../../core/i18n/translation.service';
import { LearnedRuleToast } from './learned-rule-toast';

@Component({
  imports: [LearnedRuleToast],
  template: `
    <app-learned-rule-toast
      [merchant]="merchant()"
      [category]="category()"
      [canUndo]="canUndo()"
      (undo)="undo.set(undo() + 1)"
      (dismissed)="dismissed.set(dismissed() + 1)"
    />
  `,
})
class Host {
  readonly merchant = signal('ICA Maxi');
  readonly category = signal('Livsmedel');
  readonly canUndo = signal(true);
  readonly undo = signal(0);
  readonly dismissed = signal(0);
}

function host(fixture: ComponentFixture<Host>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function buttonWithText(fixture: ComponentFixture<Host>, label: string): HTMLButtonElement | null {
  return (
    Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).find(
      (button) => button.textContent?.trim() === label,
    ) ?? null
  );
}

describe('the learned-rule toast', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
    TestBed.inject(TranslationService);
  });

  afterEach(() => localStorage.clear());

  async function render(): Promise<ComponentFixture<Host>> {
    const fixture = TestBed.createComponent(Host);

    await fixture.whenStable();

    return fixture;
  }

  it("writes spec §12's sentence with the merchant and category filled in", async () => {
    const fixture = await render();

    expect(host(fixture).textContent).toContain('ICA Maxi läggs hädanefter under Livsmedel.');
  });

  it('is a polite live region so a screen reader announces it without taking focus', async () => {
    const fixture = await render();

    expect(host(fixture).querySelector('[role="status"]')).not.toBeNull();
  });

  it('emits undo when the affordance is pressed', async () => {
    const fixture = await render();

    buttonWithText(fixture, 'Ångra')!.click();

    expect(fixture.componentInstance.undo()).toBe(1);
  });

  it('hides the undo affordance when there is no category to revert to', async () => {
    const fixture = await render();
    fixture.componentInstance.canUndo.set(false);
    await fixture.whenStable();

    expect(buttonWithText(fixture, 'Ångra')).toBeNull();
  });

  it('emits dismissed from the close control', async () => {
    const fixture = await render();

    host(fixture).querySelector<HTMLButtonElement>('button[aria-label="Stäng"]')!.click();

    expect(fixture.componentInstance.dismissed()).toBe(1);
  });

  it('switches language with the catalogue', async () => {
    const fixture = await render();
    TestBed.inject(TranslationService).use('en');
    await fixture.whenStable();

    expect(host(fixture).textContent).toContain(
      'ICA Maxi will be filed under Livsmedel from now on.',
    );
  });
});
