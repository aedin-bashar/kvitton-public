import { TestBed } from '@angular/core/testing';
import { OfflineCaptureStore } from '../../core/offline/capture-store';
import { CaptureQueue } from './capture-queue';
import { PreparedImage } from './image-preparation';
import { ImagePreparer } from './image-preparer';

class ScriptedPreparer {
  readonly asked: Blob[] = [];

  private readonly waiting: ((prepared: PreparedImage) => void)[] = [];

  prepare(source: Blob): Promise<PreparedImage> {
    this.asked.push(source);

    return new Promise<PreparedImage>((resolve) => this.waiting.push(resolve));
  }

  async answer(index: number, prepared: Partial<PreparedImage> = {}): Promise<void> {
    this.waiting[index]({
      blob: new Blob([new Uint8Array(400)], { type: 'image/jpeg' }),
      sha256: 'a'.repeat(64),
      width: 2000,
      height: 1500,
      reEncoded: true,
      ...prepared,
    });

    await Promise.resolve();
  }
}

function trackObjectUrls(): { readonly created: string[]; readonly revoked: string[] } {
  const created: string[] = [];
  const revoked: string[] = [];

  URL.createObjectURL = (): string => {
    const url = `blob:kvitton/${created.length + 1}`;
    created.push(url);
    return url;
  };

  URL.revokeObjectURL = (url: string): void => {
    revoked.push(url);
  };

  return { created, revoked };
}

describe('the capture queue', () => {
  let queue: CaptureQueue;
  let preparer: ScriptedPreparer;
  let urls: { readonly created: string[]; readonly revoked: string[] };

  beforeEach(() => {
    urls = trackObjectUrls();
    preparer = new ScriptedPreparer();
    TestBed.configureTestingModule({
      providers: [{ provide: ImagePreparer, useValue: preparer }],
    });
    queue = TestBed.inject(CaptureQueue);
  });

  function photograph(bytes = 1024): Blob {
    return new Blob([new Uint8Array(bytes)], { type: 'image/jpeg' });
  }

  it('ignores preparation finishing after an edit and keeps other shots isolated', async () => {
    const first = queue.add(photograph(100), 'camera');
    const second = queue.add(photograph(200), 'file');
    const selected = photograph(50);
    queue.selectImage(first.id, selected);
    expect(first.prepared()).toBeNull();
    expect(preparer.asked[2]).toBe(selected);
    await preparer.answer(2, { sha256: 'b'.repeat(64) });
    await preparer.answer(0, { sha256: 'a'.repeat(64) });
    await preparer.answer(1, { sha256: 'c'.repeat(64) });
    expect(first.prepared()?.sha256).toBe('b'.repeat(64));
    expect(second.prepared()?.sha256).toBe('c'.repeat(64));
    expect(queue.shots()[0].blob).toBe(first.blob);
    expect(queue.shots()[0].edited).toBe(true);
    expect(urls.revoked).toContain(first.previewUrl);
    queue.selectImage(first.id, null);
    expect(preparer.asked[3]).toBe(first.blob);
    expect(first.prepared()).toBeNull();
    expect(queue.shots()[0].edited).toBe(false);
  });

  it('keeps shots in the order they were photographed', () => {
    const first = queue.add(photograph(), 'camera');
    const second = queue.add(photograph(), 'camera');

    expect(queue.shots().map((shot) => shot.id)).toEqual([first.id, second.id]);
    expect(queue.count()).toBe(2);
  });

  it('gives every shot its own preview url', () => {
    const first = queue.add(photograph(), 'camera');
    const second = queue.add(photograph(), 'camera');

    expect(first.previewUrl).not.toBe(second.previewUrl);
    expect(urls.created).toEqual([first.previewUrl, second.previewUrl]);
  });

  it('remembers where a shot came from, and what a picked file was called', () => {
    const picked = queue.add(photograph(), 'file', 'IMG_0042.HEIC');

    expect(picked.source).toBe('file');
    expect(picked.fileName).toBe('IMG_0042.HEIC');
    expect(queue.add(photograph(), 'camera').fileName).toBeNull();
  });

  it('discards one shot without disturbing the others', () => {
    const first = queue.add(photograph(), 'camera');
    const second = queue.add(photograph(), 'camera');

    queue.remove(first.id);

    expect(queue.shots().map((shot) => shot.id)).toEqual([second.id]);
  });

  it('revokes the preview url of a shot it discards', () => {
    const shot = queue.add(photograph(), 'camera');

    queue.remove(shot.id);

    expect(urls.revoked).toEqual([shot.previewUrl]);
  });

  it('revokes every preview url when it is emptied', () => {
    const first = queue.add(photograph(), 'camera');
    const second = queue.add(photograph(), 'camera');

    queue.clear();

    expect(queue.count()).toBe(0);
    expect(urls.revoked).toEqual([first.previewUrl, second.previewUrl]);
  });

  it('ignores an id it does not hold, rather than revoking something else', () => {
    queue.add(photograph(), 'camera');

    queue.remove('not-a-shot');

    expect(queue.count()).toBe(1);
    expect(urls.revoked).toEqual([]);
  });

  it('is one queue for the whole application', () => {
    expect(TestBed.inject(CaptureQueue)).toBe(queue);
  });

  describe('and what will be uploaded', () => {
    it('queues a photograph before it has been prepared', () => {
      const shot = queue.add(photograph(), 'camera');

      expect(queue.count()).toBe(1);
      expect(shot.prepared()).toBeNull();
      expect(preparer.asked).toEqual([shot.blob]);
    });

    it('hands each shot its own prepared copy when it arrives', async () => {
      const first = queue.add(photograph(), 'camera');
      const second = queue.add(photograph(), 'camera');

      await preparer.answer(1, { sha256: 'b'.repeat(64) });
      await preparer.answer(0, { sha256: 'c'.repeat(64) });

      expect(first.prepared()?.sha256).toBe('c'.repeat(64));
      expect(second.prepared()?.sha256).toBe('b'.repeat(64));
    });

    it('keeps the photographed bytes beside the prepared ones', async () => {
      const shot = queue.add(photograph(4096), 'camera');

      await preparer.answer(0);

      expect(shot.blob.size).toBe(4096);
      expect(shot.prepared()?.blob.size).toBe(400);
    });

    it('prepares a picked file too, not only a photographed one', () => {
      const picked = queue.add(photograph(), 'file', 'IMG_0042.JPG');

      expect(preparer.asked).toEqual([picked.blob]);
    });
  });

  describe('and surviving a reload', () => {
    function reload(withPreparer: ScriptedPreparer = new ScriptedPreparer()): CaptureQueue {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({
        providers: [{ provide: ImagePreparer, useValue: withPreparer }],
      });

      return TestBed.inject(CaptureQueue);
    }

    it('restores the selected edit after reload and can still reset to original', async () => {
      const original = photograph(200);
      const first = queue.add(original, 'file');
      queue.selectImage(first.id, photograph(50));
      await preparer.answer(1, { sha256: 'f'.repeat(64) });
      await queue.settled;
      const fresh = new ScriptedPreparer();
      const reloaded = reload(fresh);
      await reloaded.settled;
      expect(reloaded.shots()[0].edited).toBe(true);
      expect(reloaded.shots()[0].blob.size).toBe(200);
      expect(reloaded.shots()[0].prepared()?.sha256).toBe('f'.repeat(64));
      expect(fresh.asked).toHaveLength(0);
      reloaded.selectImage(first.id, null);
      expect(fresh.asked[0].size).toBe(200);
    });

    it('re-prepares the selected pixels when reload interrupts preparation', async () => {
      const first = queue.add(photograph(200), 'camera');
      queue.selectImage(first.id, photograph(50));
      await queue.settled;
      const fresh = new ScriptedPreparer();
      const reloaded = reload(fresh);
      await reloaded.settled;
      expect(fresh.asked[0].size).toBe(50);
      expect(reloaded.shots()[0].blob.size).toBe(200);
    });

    it('writes each shot to the offline store', async () => {
      const shot = queue.add(photograph(), 'file', 'IMG_0001.JPG');
      await queue.settled;

      const [row] = await TestBed.inject(OfflineCaptureStore).all();
      expect(row.id).toBe(shot.id);
      expect(row.source).toBe('file');
      expect(row.fileName).toBe('IMG_0001.JPG');
      expect(row.prepared).toBeNull();
    });

    it('restores the shots, in order, on construction', async () => {
      const first = queue.add(photograph(), 'camera');
      const second = queue.add(photograph(), 'file', 'IMG_0002.JPG');
      await queue.settled;

      const reloaded = reload();
      await reloaded.settled;

      expect(reloaded.count()).toBe(2);
      expect(reloaded.shots().map((shot) => shot.id)).toEqual([first.id, second.id]);
      expect(reloaded.shots()[1].fileName).toBe('IMG_0002.JPG');
      expect(reloaded.shots()[0].previewUrl).not.toBe(reloaded.shots()[1].previewUrl);
    });

    it('re-prepares a shot whose prepared copy never landed before the reload', async () => {
      queue.add(photograph(), 'camera');
      await queue.settled;

      const freshPreparer = new ScriptedPreparer();
      const reloaded = reload(freshPreparer);
      await reloaded.settled;

      expect(freshPreparer.asked).toHaveLength(1);

      await freshPreparer.answer(0, { sha256: 'd'.repeat(64) });
      expect(reloaded.shots()[0].prepared()?.sha256).toBe('d'.repeat(64));
    });

    it('keeps a prepared copy across the reload, and does not prepare it again', async () => {
      queue.add(photograph(), 'camera');
      await preparer.answer(0, { sha256: 'e'.repeat(64) });
      await queue.settled;

      const freshPreparer = new ScriptedPreparer();
      const reloaded = reload(freshPreparer);
      await reloaded.settled;

      expect(reloaded.shots()[0].prepared()?.sha256).toBe('e'.repeat(64));
      expect(freshPreparer.asked).toHaveLength(0);
    });

    it('drops a removed shot from the offline store', async () => {
      const shot = queue.add(photograph(), 'camera');
      await queue.settled;

      queue.remove(shot.id);
      await queue.settled;

      expect(await TestBed.inject(OfflineCaptureStore).all()).toEqual([]);
    });

    it('empties the offline store when it is cleared', async () => {
      queue.add(photograph(), 'camera');
      queue.add(photograph(), 'camera');
      await queue.settled;

      queue.clear();
      await queue.settled;

      expect(await TestBed.inject(OfflineCaptureStore).all()).toEqual([]);
    });
  });

  describe('and a background drain', () => {
    it('drops a shot the store no longer has, and revokes its preview', async () => {
      const first = queue.add(photograph(), 'camera');
      const second = queue.add(photograph(), 'camera');
      await queue.settled;

      await TestBed.inject(OfflineCaptureStore).remove(first.id);
      await queue.reconcile();

      expect(queue.shots().map((shot) => shot.id)).toEqual([second.id]);
      expect(urls.revoked).toContain(first.previewUrl);
    });

    it('keeps a shot photographed while the reconcile was in flight', async () => {
      const first = queue.add(photograph(), 'camera');
      await queue.settled;
      await TestBed.inject(OfflineCaptureStore).remove(first.id);

      const pass = queue.reconcile();
      const late = queue.add(photograph(), 'camera');
      await pass;
      await queue.settled;

      expect(queue.shots().map((shot) => shot.id)).toEqual([late.id]);
    });

    it('does nothing when every queued shot is still in the store', async () => {
      const first = queue.add(photograph(), 'camera');
      const second = queue.add(photograph(), 'camera');
      await queue.settled;

      await queue.reconcile();

      expect(queue.shots().map((shot) => shot.id)).toEqual([first.id, second.id]);
      expect(urls.revoked).toEqual([]);
    });
  });
});
