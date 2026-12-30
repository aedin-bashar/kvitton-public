import { TestBed } from '@angular/core/testing';
import { Connectivity } from './connectivity';

describe('connectivity', () => {
  const onLine = Object.getOwnPropertyDescriptor(Navigator.prototype, 'onLine');

  function pretend(online: boolean): void {
    Object.defineProperty(navigator, 'onLine', { configurable: true, get: () => online });
  }

  beforeEach(() => TestBed.configureTestingModule({}));

  afterEach(() => {
    expect(onLine).toBeDefined();
    delete (navigator as unknown as Record<string, unknown>)['onLine'];
  });

  it('starts from what the browser already believes', () => {
    pretend(false);

    expect(TestBed.inject(Connectivity).online()).toBe(false);
  });

  it('follows the browser’s own events', () => {
    pretend(true);

    const connectivity = TestBed.inject(Connectivity);

    expect(connectivity.online()).toBe(true);

    pretend(false);
    window.dispatchEvent(new Event('offline'));

    expect(connectivity.online()).toBe(false);

    pretend(true);
    window.dispatchEvent(new Event('online'));

    expect(connectivity.online()).toBe(true);
  });

  it('stops listening when its injector is destroyed', () => {
    pretend(true);

    const connectivity = TestBed.inject(Connectivity);

    TestBed.resetTestingModule();

    pretend(false);
    window.dispatchEvent(new Event('offline'));

    expect(connectivity.online()).toBe(true);
  });
});
