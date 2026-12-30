import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ReceiptThumbnail } from './receipt-thumbnail';

const receiptId = '9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33';
const thumbnailUrl = `/api/receipts/${receiptId}/thumbnail`;

function host(fixture: ComponentFixture<ReceiptThumbnail>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function jpeg(): Blob {
  return new Blob([new Uint8Array(64)], { type: 'image/jpeg' });
}

describe('the receipt thumbnail', () => {
  let http: HttpTestingController;
  let created: number;
  let revoked: string[];

  beforeEach(() => {
    created = 0;
    revoked = [];

    URL.createObjectURL = () => `blob:kvitton/thumbnail/${++created}`;
    URL.revokeObjectURL = (url) => revoked.push(url);

    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render(): Promise<ComponentFixture<ReceiptThumbnail>> {
    const fixture = TestBed.createComponent(ReceiptThumbnail);

    fixture.componentRef.setInput('receiptId', receiptId);
    await fixture.whenStable();

    return fixture;
  }

  describe('with no IntersectionObserver', () => {
    it('fetches the bytes and draws them', async () => {
      const fixture = await render();

      http.expectOne(thumbnailUrl).flush(jpeg());
      await fixture.whenStable();

      const image = host(fixture).querySelector('img');

      expect(image?.getAttribute('src')).toBe('blob:kvitton/thumbnail/1');
      expect(image?.getAttribute('alt')).toBe('Bilden på kvittot');
    });

    it('leaves the empty frame when there is no thumbnail', async () => {
      const fixture = await render();

      http.expectOne(thumbnailUrl).flush(null, { status: 404, statusText: 'Not Found' });
      await fixture.whenStable();

      expect(host(fixture).querySelector('img')).toBeNull();
      expect(host(fixture).querySelector('.thumb')).not.toBeNull();
    });

    it('revokes the object URL when it goes away', async () => {
      const fixture = await render();

      http.expectOne(thumbnailUrl).flush(jpeg());
      await fixture.whenStable();

      fixture.destroy();

      expect(revoked).toEqual(['blob:kvitton/thumbnail/1']);
    });
  });

  describe('with an IntersectionObserver', () => {
    let observers: FakeIntersectionObserver[];

    beforeEach(() => {
      observers = [];
      (globalThis as { IntersectionObserver?: unknown }).IntersectionObserver = class extends (
        FakeIntersectionObserver
      ) {
        constructor(callback: IntersectionObserverCallback) {
          super(callback);
          observers.push(this);
        }
      };
    });

    afterEach(() => {
      delete (globalThis as { IntersectionObserver?: unknown }).IntersectionObserver;
    });

    function show(visible: boolean): void {
      for (const observer of observers) {
        observer.emit(visible);
      }
    }

    it('does not fetch until the frame nears the viewport', async () => {
      const fixture = await render();

      http.expectNone(thumbnailUrl);
      expect(observers).toHaveLength(1);

      show(true);
      await fixture.whenStable();

      http.expectOne(thumbnailUrl).flush(jpeg());
      await fixture.whenStable();

      expect(host(fixture).querySelector('img')?.getAttribute('src')).toBe(
        'blob:kvitton/thumbnail/1',
      );
    });

    it('drops the bytes once the frame is well past the viewport', async () => {
      const fixture = await render();

      show(true);
      await fixture.whenStable();
      http.expectOne(thumbnailUrl).flush(jpeg());
      await fixture.whenStable();

      show(false);
      await fixture.whenStable();

      expect(revoked).toEqual(['blob:kvitton/thumbnail/1']);
      expect(host(fixture).querySelector('img')).toBeNull();
    });

    it('re-fetches when the frame comes back', async () => {
      const fixture = await render();

      show(true);
      await fixture.whenStable();
      http.expectOne(thumbnailUrl).flush(jpeg());
      await fixture.whenStable();

      show(false);
      await fixture.whenStable();

      show(true);
      await fixture.whenStable();
      http.expectOne(thumbnailUrl).flush(jpeg());
      await fixture.whenStable();

      expect(host(fixture).querySelector('img')?.getAttribute('src')).toBe(
        'blob:kvitton/thumbnail/2',
      );
    });

    it('cancels an in-flight request when the frame leaves before it lands', async () => {
      const fixture = await render();

      show(true);
      await fixture.whenStable();
      const request = http.expectOne(thumbnailUrl);

      show(false);
      await fixture.whenStable();

      expect(request.cancelled).toBe(true);
    });
  });
});

class FakeIntersectionObserver {
  private readonly callback: IntersectionObserverCallback;
  private readonly targets: Element[] = [];

  constructor(callback: IntersectionObserverCallback) {
    this.callback = callback;
  }

  observe(target: Element): void {
    this.targets.push(target);
  }

  unobserve(): void {}

  disconnect(): void {}

  takeRecords(): IntersectionObserverEntry[] {
    return [];
  }

  emit(isIntersecting: boolean): void {
    this.callback(
      this.targets.map((target) => ({ target, isIntersecting }) as IntersectionObserverEntry),
      this as unknown as IntersectionObserver,
    );
  }
}
