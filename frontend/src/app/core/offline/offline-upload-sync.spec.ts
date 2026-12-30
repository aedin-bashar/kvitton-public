import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PwaInstall } from '../pwa/pwa-install';
import { OfflineCaptureStore, StoredShot } from './capture-store';
import { CaptureCoordination } from './capture-coordination';
import { OfflineUploadSync } from './offline-upload-sync';

function jpeg(bytes = 16): Blob {
  return new Blob([new Uint8Array(bytes).fill(9)], { type: 'image/jpeg' });
}

function readyShot(over: Partial<Omit<StoredShot, 'seq' | 'uploadAttempts' | 'uploadError'>> = {}) {
  return {
    id: crypto.randomUUID(),
    original: jpeg(64),
    source: 'camera' as const,
    fileName: null,
    takenAt: Date.now(),
    prepared: jpeg(24),
    sha256: 'a'.repeat(64),
    width: 2000,
    height: 2667,
    reEncoded: true,
    ...over,
  };
}

async function settle(): Promise<void> {
  for (let i = 0; i < 15; i += 1) {
    await Promise.resolve();
    await new Promise<void>((resolve) => setTimeout(resolve, 0));
  }
}

describe('the offline upload drain', () => {
  const onLine = Object.getOwnPropertyDescriptor(Navigator.prototype, 'onLine');

  let http: HttpTestingController;
  let store: OfflineCaptureStore;
  let recordSuccessfulUpload: ReturnType<typeof vi.fn>;

  function pretendOnline(online: boolean): void {
    Object.defineProperty(navigator, 'onLine', { configurable: true, get: () => online });
  }

  function goOnline(): void {
    pretendOnline(true);
    window.dispatchEvent(new Event('online'));
    TestBed.tick();
  }

  beforeEach(() => {
    pretendOnline(false);
    recordSuccessfulUpload = vi.fn();

    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: PwaInstall, useValue: { recordSuccessfulUpload } },
      ],
    });

    http = TestBed.inject(HttpTestingController);
    store = TestBed.inject(OfflineCaptureStore);
  });

  afterEach(() => {
    http.verify();
    expect(onLine).toBeDefined();
    delete (navigator as unknown as Record<string, unknown>)['onLine'];
  });

  it('holds a reviewed shot on reconnect and sends the accepted bytes on retry', async () => {
    const row = readyShot();
    await store.append(row);
    const coordination = TestBed.inject(CaptureCoordination);
    expect(coordination.hold(row.id)).toBe(true);
    const sync = TestBed.inject(OfflineUploadSync);
    TestBed.tick();
    goOnline();
    await settle();
    http.expectNone('/api/receipts');
    await store.selectImage(row.id, jpeg(10), 1);
    await store.attachPrepared(
      row.id,
      { blob: jpeg(7), sha256: 'b'.repeat(64), width: 10, height: 10, reEncoded: true },
      1,
    );
    coordination.release(row.id);
    const pass = sync.syncNow();
    await settle();
    const request = http.expectOne('/api/receipts');
    expect((request.request.body as FormData).get('file')).toHaveProperty('size', 7);
    expect(coordination.hold(row.id)).toBe(false);
    request.flush({ id: row.id, status: 'Queued' });
    await pass;
    expect(await store.all()).toEqual([]);
  });

  it('does nothing while the device is offline', async () => {
    await store.append(readyShot());

    TestBed.inject(OfflineUploadSync);
    TestBed.tick();
    await settle();

    http.expectNone('/api/receipts');
    expect((await store.all()).length).toBe(1);
  });

  it('uploads every queued shot when connectivity returns, oldest first', async () => {
    const first = readyShot({ fileName: 'IMG_1.JPG' });
    const second = readyShot();
    await store.append(first);
    await store.append(second);

    const sync = TestBed.inject(OfflineUploadSync);
    TestBed.tick();

    goOnline();
    await settle();

    const request1 = http.expectOne('/api/receipts');
    expect(request1.request.method).toBe('POST');
    expect((request1.request.body as FormData).get('file')).toBeInstanceOf(Blob);
    request1.flush({ id: first.id, status: 'Queued' });
    await settle();

    http.expectOne('/api/receipts').flush({ id: second.id, status: 'Queued' });
    await settle();

    expect(await store.all()).toEqual([]);
    expect(recordSuccessfulUpload).toHaveBeenCalledTimes(2);
    expect(sync.uploaded()).toEqual([first.id, second.id]);
    expect(sync.state()).toEqual([]);
  });

  it('re-encodes keep the generic name; a passed-through file keeps its own', async () => {
    await store.append(readyShot({ reEncoded: false, fileName: 'IMG_9.JPG', prepared: jpeg(10) }));

    TestBed.inject(OfflineUploadSync);
    TestBed.tick();
    goOnline();
    await settle();

    const request = http.expectOne('/api/receipts');
    const file = (request.request.body as FormData).get('file') as File;
    expect(file.name).toBe('IMG_9.JPG');
    request.flush({ id: crypto.randomUUID(), status: 'Queued' });
    await settle();
  });

  it('skips a shot that has not finished preparing', async () => {
    await store.append(readyShot({ prepared: null, sha256: null }));
    await store.append(readyShot());

    TestBed.inject(OfflineUploadSync);
    TestBed.tick();
    goOnline();
    await settle();

    http.expectOne('/api/receipts').flush({ id: crypto.randomUUID(), status: 'Queued' });
    await settle();

    http.expectNone('/api/receipts');
    expect((await store.all()).length).toBe(1);
  });

  it('records a transport failure against the shot and stops the pass', async () => {
    const first = readyShot();
    const second = readyShot();
    await store.append(first);
    await store.append(second);

    const sync = TestBed.inject(OfflineUploadSync);
    TestBed.tick();
    goOnline();
    await settle();

    http.expectOne('/api/receipts').error(new ProgressEvent('error'));
    await settle();

    http.expectNone('/api/receipts');

    const rows = await store.all();
    expect(rows.length).toBe(2);
    expect(rows[0].uploadAttempts).toBe(1);
    expect(rows[0].uploadError).toBe('transport');
    expect(sync.state()[0].phase).toBe('failed');
    expect(sync.state()[1].phase).toBe('waiting');
  });

  it('records a rejection but carries on to the next shot', async () => {
    await store.append(readyShot());
    await store.append(readyShot());

    const sync = TestBed.inject(OfflineUploadSync);
    TestBed.tick();
    goOnline();
    await settle();

    http
      .expectOne('/api/receipts')
      .flush(
        { errorCode: 'receipt.file_too_large', status: 413 },
        { status: 413, statusText: 'Payload Too Large' },
      );
    await settle();

    http.expectOne('/api/receipts').flush({ id: crypto.randomUUID(), status: 'Queued' });
    await settle();

    const rows = await store.all();
    expect(rows.length).toBe(1);
    expect(rows[0].uploadError).toBe('receipt.file_too_large');
    expect(sync.state().map((item) => item.phase)).toEqual(['failed']);
  });

  it('drains a queue left over from a previous session as soon as it starts, online', async () => {
    await store.append(readyShot());
    pretendOnline(true);

    TestBed.inject(OfflineUploadSync);
    TestBed.tick();
    await settle();

    http.expectOne('/api/receipts').flush({ id: crypto.randomUUID(), status: 'Queued' });
    await settle();

    expect(await store.all()).toEqual([]);
  });

  it('is not ready until the first store read has come back', async () => {
    await store.append(readyShot());

    const sync = TestBed.inject(OfflineUploadSync);
    expect(sync.ready()).toBe(false);

    TestBed.tick();
    await settle();

    expect(sync.ready()).toBe(true);
    expect(sync.state().length).toBe(1);
  });

  it('discard drops one shot from the queue and republishes the state', async () => {
    const kept = readyShot();
    const gone = readyShot();
    await store.append(kept);
    await store.append(gone);

    const sync = TestBed.inject(OfflineUploadSync);
    TestBed.tick();
    await settle();

    await sync.discard(gone.id);

    expect((await store.all()).map((row) => row.id)).toEqual([kept.id]);
    expect(sync.state().map((item) => item.id)).toEqual([kept.id]);
  });

  it('syncNow runs a pass on demand', async () => {
    pretendOnline(true);
    const sync = TestBed.inject(OfflineUploadSync);
    TestBed.tick();
    await settle();

    await store.append(readyShot());

    const pass = sync.syncNow();
    await settle();

    http.expectOne('/api/receipts').flush({ id: crypto.randomUUID(), status: 'Queued' });
    await settle();
    await pass;

    expect(await store.all()).toEqual([]);
  });
});
