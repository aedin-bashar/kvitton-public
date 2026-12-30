import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TranslationService } from '../../core/i18n/translation.service';
import { ReceiptImageViewer } from './receipt-image-viewer';

@Component({
  imports: [ReceiptImageViewer],
  template: `
    @if (open()) {
      <app-receipt-image-viewer source="blob:kvitton/image" (closed)="open.set(false)" />
    }
  `,
})
class Host {
  readonly open = signal(true);
}

function host(fixture: ComponentFixture<Host>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function dialogOf(fixture: ComponentFixture<Host>): HTMLElement {
  const found = host(fixture).querySelector<HTMLElement>('[role="dialog"]');

  expect(found).not.toBeNull();

  return found as HTMLElement;
}

function surface(fixture: ComponentFixture<Host>): HTMLElement {
  return picture(fixture).parentElement!;
}

function picture(fixture: ComponentFixture<Host>): HTMLImageElement {
  return host(fixture).querySelector('img') as HTMLImageElement;
}

function scaleOf(fixture: ComponentFixture<Host>): number {
  return Number(/scale\(([\d.]+)\)/.exec(picture(fixture).style.transform)?.[1]);
}

function shiftOf(fixture: ComponentFixture<Host>): number {
  return Number(/translate\((-?[\d.]+)px/.exec(picture(fixture).style.transform)?.[1]);
}

function finger(type: string, id: number, x: number, y: number): Event {
  const event = new Event(type, { bubbles: true, cancelable: true });

  Object.assign(event, { pointerId: id, clientX: x, clientY: y, pointerType: 'touch' });

  return event;
}

async function pinch(
  fixture: ComponentFixture<Host>,
  from: readonly [number, number],
  to: readonly [number, number],
): Promise<void> {
  const target = surface(fixture);

  target.dispatchEvent(finger('pointerdown', 1, from[0], 0));
  target.dispatchEvent(finger('pointerdown', 2, from[1], 0));
  target.dispatchEvent(finger('pointermove', 1, to[0], 0));
  target.dispatchEvent(finger('pointermove', 2, to[1], 0));

  await fixture.whenStable();
}

async function lift(fixture: ComponentFixture<Host>, ...ids: readonly number[]): Promise<void> {
  for (const id of ids) {
    surface(fixture).dispatchEvent(finger('pointerup', id, 0, 0));
  }

  await fixture.whenStable();
}

function button(fixture: ComponentFixture<Host>, label: string): HTMLButtonElement {
  const found = host(fixture).querySelector<HTMLButtonElement>(`[aria-label="${label}"]`);

  expect(found).not.toBeNull();

  return found as HTMLButtonElement;
}

describe('the full-screen receipt image', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
  });

  afterEach(() => localStorage.clear());

  async function render(): Promise<ComponentFixture<Host>> {
    const fixture = TestBed.createComponent(Host);

    await fixture.whenStable();

    return fixture;
  }

  it('resets both zoom and pan to the fitted image', async () => {
    const fixture = await render();
    button(fixture, 'Zooma in').click();
    await fixture.whenStable();
    const target = surface(fixture);
    target.dispatchEvent(finger('pointerdown', 7, 100, 100));
    target.dispatchEvent(finger('pointermove', 7, 160, 100));
    await fixture.whenStable();
    expect(scaleOf(fixture)).toBeGreaterThan(1);
    expect(shiftOf(fixture)).not.toBe(0);
    button(fixture, 'Återställ zoom').click();
    await fixture.whenStable();
    expect(picture(fixture).style.transform).toBe('translate(0px, 0px) scale(1)');
  });

  it('opens fitted to the screen', async () => {
    const fixture = await render();

    expect(scaleOf(fixture)).toBe(1);
    expect(picture(fixture).getAttribute('src')).toBe('blob:kvitton/image');
  });

  it('zooms by the ratio the fingers spread', async () => {
    const fixture = await render();

    await pinch(fixture, [100, 200], [0, 300]);

    expect(scaleOf(fixture)).toBeCloseTo(3, 5);
  });

  it('keeps what is between the fingers between the fingers', async () => {
    const fixture = await render();

    await pinch(fixture, [150, 250], [200, 400]);

    expect(scaleOf(fixture)).toBeCloseTo(2, 5);
    expect(shiftOf(fixture)).toBeCloseTo(-100, 5);
  });

  it('will not pinch smaller than the screen', async () => {
    const fixture = await render();

    await pinch(fixture, [0, 300], [140, 160]);

    expect(scaleOf(fixture)).toBe(1);
  });

  it('will not zoom further than six times', async () => {
    const fixture = await render();

    await pinch(fixture, [190, 210], [0, 400]);

    expect(scaleOf(fixture)).toBe(6);
  });

  it('does not drag an image that already fits', async () => {
    const fixture = await render();
    const target = surface(fixture);

    target.dispatchEvent(finger('pointerdown', 1, 100, 100));
    target.dispatchEvent(finger('pointermove', 1, 220, 100));
    await fixture.whenStable();

    expect(shiftOf(fixture)).toBe(0);
  });

  it('drags a zoomed image by exactly what the finger moved', async () => {
    const fixture = await render();

    await pinch(fixture, [100, 200], [50, 250]);
    await lift(fixture, 1, 2);

    const before = shiftOf(fixture);
    const target = surface(fixture);

    target.dispatchEvent(finger('pointerdown', 3, 100, 100));
    target.dispatchEvent(finger('pointermove', 3, 160, 100));
    await fixture.whenStable();

    expect(shiftOf(fixture) - before).toBeCloseTo(60, 5);
  });

  it('will not let a zoomed image be dragged off the screen', async () => {
    const fixture = await render();
    const target = surface(fixture);
    const image = picture(fixture);

    target.getBoundingClientRect = () => new DOMRect(0, 0, 400, 800);
    Object.defineProperty(image, 'clientWidth', { value: 400 });
    Object.defineProperty(image, 'clientHeight', { value: 600 });

    button(fixture, 'Zooma in').click();
    await fixture.whenStable();

    target.dispatchEvent(finger('pointerdown', 1, 0, 0));
    target.dispatchEvent(finger('pointermove', 1, 5000, 0));
    await fixture.whenStable();

    expect(shiftOf(fixture)).toBe(300);
  });

  it('recentres itself when the last finger leaves a fitted image', async () => {
    const fixture = await render();

    await pinch(fixture, [100, 200], [0, 300]);
    await pinch(fixture, [0, 300], [199, 201]);
    await lift(fixture, 1, 2);

    expect(scaleOf(fixture)).toBe(1);
    expect(shiftOf(fixture)).toBe(0);
  });

  it('zooms on a wheel, and takes the event', async () => {
    const fixture = await render();
    const event = new WheelEvent('wheel', { deltaY: -100, cancelable: true, bubbles: true });

    surface(fixture).dispatchEvent(event);
    await fixture.whenStable();

    expect(scaleOf(fixture)).toBeGreaterThan(1);
    expect(event.defaultPrevented).toBe(true);
  });

  it('keeps the zoom controls outside the image pan and double-tap area', async () => {
    const fixture = await render();
    const zoom = button(fixture, 'Zooma in');

    expect(surface(fixture).contains(zoom)).toBe(false);
    zoom.dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));
    await fixture.whenStable();

    expect(scaleOf(fixture)).toBe(1);
  });

  it('goes in and back out on a double tap', async () => {
    const fixture = await render();

    surface(fixture).dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));
    await fixture.whenStable();

    expect(scaleOf(fixture)).toBe(2.5);

    surface(fixture).dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));
    await fixture.whenStable();

    expect(scaleOf(fixture)).toBe(1);
  });

  it('zooms from the keyboard-reachable controls', async () => {
    const fixture = await render();

    expect(button(fixture, 'Zooma ut').disabled).toBe(true);

    button(fixture, 'Zooma in').click();
    await fixture.whenStable();

    expect(scaleOf(fixture)).toBe(2.5);
    expect(button(fixture, 'Zooma ut').disabled).toBe(false);

    button(fixture, 'Zooma ut').click();
    await fixture.whenStable();

    expect(scaleOf(fixture)).toBe(1);
  });

  it('is a dialog that says what it is, and closes from its own control', async () => {
    const fixture = await render();
    const dialog = dialogOf(fixture);

    expect(dialog.getAttribute('aria-modal')).toBe('true');
    expect(dialog.getAttribute('aria-label')).toBe('Visa i helskärm');

    button(fixture, 'Stäng helskärmsläget').click();
    await fixture.whenStable();

    expect(host(fixture).querySelector('[role="dialog"]')).toBeNull();
  });

  it('closes on Escape', async () => {
    const fixture = await render();

    surface(fixture).dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }),
    );
    await fixture.whenStable();

    expect(host(fixture).querySelector('[role="dialog"]')).toBeNull();
  });

  it('speaks English when the language does', async () => {
    TestBed.inject(TranslationService).use('en');

    const fixture = await render();

    expect(host(fixture).textContent).toContain('🔍 Pinch to zoom');
    expect(button(fixture, 'Zoom in')).not.toBeNull();
  });
});
