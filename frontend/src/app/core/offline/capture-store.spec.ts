import { DOCUMENT } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { OfflineCaptureStore, StoredShot } from './capture-store';

function jpeg(bytes = 16): Blob {
  return new Blob([new Uint8Array(bytes).fill(7)], { type: 'image/jpeg' });
}

function shot(
  over: Partial<Omit<StoredShot, 'seq' | 'uploadAttempts' | 'uploadError'>> = {},
): Omit<StoredShot, 'seq' | 'uploadAttempts' | 'uploadError'> {
  return {
    id: crypto.randomUUID(),
    original: jpeg(),
    source: 'camera',
    fileName: null,
    takenAt: Date.now(),
    prepared: null,
    sha256: null,
    width: null,
    height: null,
    reEncoded: null,
    ...over,
  };
}

describe('the offline capture store', () => {
  let store: OfflineCaptureStore;

  beforeEach(() => {
    store = TestBed.inject(OfflineCaptureStore);
  });

  it('atomically persists selected pixels and rejects stale preparation across reload', async () => {
    const written = shot({ prepared: jpeg(8), sha256: 'a'.repeat(64) });
    await store.append(written);
    await store.selectImage(written.id, jpeg(4), 1);
    await store.attachPrepared(
      written.id,
      { blob: jpeg(12), sha256: 'old', width: 2, height: 2, reEncoded: true },
      0,
    );
    TestBed.resetTestingModule();
    store = TestBed.inject(OfflineCaptureStore);
    const [row] = await store.all();
    expect(row.selected?.size).toBe(4);
    expect(row.original.size).toBe(16);
    expect(row.prepared).toBeNull();
    expect(row.sha256).toBeNull();
    await store.attachPrepared(
      written.id,
      { blob: jpeg(6), sha256: 'new', width: 2, height: 2, reEncoded: true },
      1,
    );
    expect((await store.all())[0].sha256).toBe('new');
  });

  it('round-trips a photograph: blob, metadata, and no hash yet', async () => {
    const written = shot({ source: 'file', fileName: 'IMG_0001.JPG', original: jpeg(64) });

    await store.append(written);

    const [row] = await store.all();
    expect(row.id).toBe(written.id);
    expect(row.source).toBe('file');
    expect(row.fileName).toBe('IMG_0001.JPG');
    expect(row.takenAt).toBe(written.takenAt);
    expect(new Uint8Array(await row.original.arrayBuffer())).toEqual(
      new Uint8Array(await written.original.arrayBuffer()),
    );
    expect(row.prepared).toBeNull();
    expect(row.sha256).toBeNull();
    expect(row.uploadAttempts).toBe(0);
    expect(row.uploadError).toBeNull();
  });

  it('records a failed upload attempt, and a later reload still shows it', async () => {
    const written = shot();
    await store.append(written);

    await store.recordUploadFailure(written.id, 2, 'transport');

    const [row] = await store.all();
    expect(row.uploadAttempts).toBe(2);
    expect(row.uploadError).toBe('transport');

    TestBed.resetTestingModule();
    const [reloaded] = await TestBed.inject(OfflineCaptureStore).all();
    expect(reloaded.uploadAttempts).toBe(2);
  });

  it('ignores a failed-attempt record for a shot it no longer holds', async () => {
    await store.recordUploadFailure('not-a-shot', 1, 'unexpected');

    expect(await store.all()).toEqual([]);
  });

  it('keeps shots in the order they were appended, not by id', async () => {
    const first = shot();
    const second = shot();
    const third = shot();

    await store.append(first);
    await store.append(second);
    await store.append(third);

    expect((await store.all()).map((row) => row.id)).toEqual([first.id, second.id, third.id]);
  });

  it('attaches the prepared copy and client hash to a stored shot', async () => {
    const written = shot();
    await store.append(written);

    await store.attachPrepared(written.id, {
      blob: jpeg(8),
      sha256: 'a'.repeat(64),
      width: 2000,
      height: 2667,
      reEncoded: true,
    });

    const [row] = await store.all();
    expect(row.sha256).toBe('a'.repeat(64));
    expect(row.prepared?.size).toBe(8);
    expect(row.width).toBe(2000);
    expect(row.height).toBe(2667);
    expect(row.reEncoded).toBe(true);
  });

  it('ignores a prepared copy for a shot that is no longer stored', async () => {
    await store.attachPrepared('not-a-shot', {
      blob: jpeg(),
      sha256: null,
      width: null,
      height: null,
      reEncoded: false,
    });

    expect(await store.all()).toEqual([]);
  });

  it('removes one shot and leaves the rest', async () => {
    const first = shot();
    const second = shot();
    await store.append(first);
    await store.append(second);

    await store.remove(first.id);

    expect((await store.all()).map((row) => row.id)).toEqual([second.id]);
  });

  it('removing an id it does not hold is a no-op', async () => {
    const only = shot();
    await store.append(only);

    await store.remove('not-a-shot');

    expect((await store.all()).map((row) => row.id)).toEqual([only.id]);
  });

  it('clears everything', async () => {
    await store.append(shot());
    await store.append(shot());

    await store.clear();

    expect(await store.all()).toEqual([]);
  });

  it('a second store reads what the first one wrote — the reload', async () => {
    const written = shot();
    await store.append(written);
    await store.attachPrepared(written.id, {
      blob: jpeg(8),
      sha256: 'b'.repeat(64),
      width: 1000,
      height: 1333,
      reEncoded: true,
    });

    TestBed.resetTestingModule();
    const reloaded = TestBed.inject(OfflineCaptureStore);

    const [row] = await reloaded.all();
    expect(row.id).toBe(written.id);
    expect(row.sha256).toBe('b'.repeat(64));
    expect(row.prepared?.size).toBe(8);
  });

  it('is a silent no-op when the browser has no IndexedDB', async () => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [{ provide: DOCUMENT, useValue: { defaultView: {} } as unknown as Document }],
    });
    const withoutDb = TestBed.inject(OfflineCaptureStore);

    await withoutDb.append(shot());

    expect(await withoutDb.all()).toEqual([]);
  });
});
