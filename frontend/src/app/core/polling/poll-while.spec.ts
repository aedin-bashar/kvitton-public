import { TestBed } from '@angular/core/testing';
import { WritableSignal, signal } from '@angular/core';
import { POLL_EAGER_MS, POLL_EAGER_TICKS, POLL_PATIENT_MS, pollWhile } from './poll-while';

describe('asking again while there is something to wait for', () => {
  const onLine = Object.getOwnPropertyDescriptor(Navigator.prototype, 'onLine');
  const visibility = Object.getOwnPropertyDescriptor(Document.prototype, 'visibilityState');

  let watching: WritableSignal<boolean>;
  let asks: number;

  function pretendOnline(online: boolean): void {
    Object.defineProperty(navigator, 'onLine', { configurable: true, get: () => online });
  }

  function pretendVisible(visible: boolean): void {
    Object.defineProperty(document, 'visibilityState', {
      configurable: true,
      get: () => (visible ? 'visible' : 'hidden'),
    });

    document.dispatchEvent(new Event('visibilitychange'));
  }

  function start(initial = true): void {
    watching = signal(initial);
    asks = 0;

    TestBed.runInInjectionContext(() =>
      pollWhile(watching, () => {
        asks += 1;
      }),
    );

    TestBed.tick();
  }

  function after(milliseconds: number): void {
    vi.advanceTimersByTime(milliseconds);
    TestBed.tick();
  }

  beforeEach(() => {
    vi.useFakeTimers();
    pretendOnline(true);

    Object.defineProperty(document, 'visibilityState', {
      configurable: true,
      get: () => 'visible',
    });

    TestBed.configureTestingModule({});
  });

  afterEach(() => {
    vi.useRealTimers();

    expect(onLine).toBeDefined();
    expect(visibility).toBeDefined();
    delete (navigator as unknown as Record<string, unknown>)['onLine'];
    delete (document as unknown as Record<string, unknown>)['visibilityState'];
  });

  it('asks again once an interval has passed', () => {
    start();

    expect(asks).toBe(0);

    after(POLL_EAGER_MS);

    expect(asks).toBe(1);

    after(POLL_EAGER_MS);

    expect(asks).toBe(2);
  });

  it('stops as soon as there is nothing left to wait for', () => {
    start();
    after(POLL_EAGER_MS);

    watching.set(false);
    TestBed.tick();

    after(POLL_EAGER_MS * 10);

    expect(asks).toBe(1);
  });

  it('never starts when there was nothing to wait for', () => {
    start(false);
    after(POLL_EAGER_MS * 10);

    expect(asks).toBe(0);
  });

  it('starts again when something else begins moving', () => {
    start(false);
    after(POLL_EAGER_MS * 3);

    watching.set(true);
    TestBed.tick();
    after(POLL_EAGER_MS);

    expect(asks).toBe(1);
  });

  it('asks nothing while the document is hidden, and asks at once when it comes back', () => {
    start();
    after(POLL_EAGER_MS);

    expect(asks).toBe(1);

    pretendVisible(false);
    TestBed.tick();
    after(POLL_EAGER_MS * 10);

    expect(asks).toBe(1);

    pretendVisible(true);
    TestBed.tick();
    after(0);

    expect(asks).toBe(2);

    after(POLL_EAGER_MS);

    expect(asks).toBe(3);
  });

  it('asks nothing while the browser says it has no network', () => {
    pretendOnline(false);
    start();
    after(POLL_EAGER_MS * 10);

    expect(asks).toBe(0);

    pretendOnline(true);
    window.dispatchEvent(new Event('online'));
    TestBed.tick();
    after(0);

    expect(asks).toBe(1);
  });

  it('stays eager for as long as an analysis can take', () => {
    // Waiting for the worker, for a turn in DocumentAI and for the 300 second limit.
    expect(POLL_EAGER_MS * POLL_EAGER_TICKS).toBeGreaterThanOrEqual(6 * 60_000);
  });

  it('slows down in the end rather than running on at full speed', () => {
    start();
    after(POLL_EAGER_MS * POLL_EAGER_TICKS);

    expect(asks).toBe(POLL_EAGER_TICKS);

    after(POLL_EAGER_MS);

    expect(asks).toBe(POLL_EAGER_TICKS);

    after(POLL_PATIENT_MS - POLL_EAGER_MS);

    expect(asks).toBe(POLL_EAGER_TICKS + 1);
  });

  it('is eager again after a pause', () => {
    start();
    after(POLL_EAGER_MS * POLL_EAGER_TICKS + POLL_PATIENT_MS);

    expect(asks).toBe(POLL_EAGER_TICKS + 1);

    pretendVisible(false);
    TestBed.tick();
    pretendVisible(true);
    TestBed.tick();

    after(0);
    after(POLL_EAGER_MS);

    expect(asks).toBe(POLL_EAGER_TICKS + 3);
  });

  it('stops when its injector is destroyed', () => {
    start();
    after(POLL_EAGER_MS);

    TestBed.resetTestingModule();

    vi.advanceTimersByTime(POLL_EAGER_MS * 10);

    expect(asks).toBe(1);
  });
});
