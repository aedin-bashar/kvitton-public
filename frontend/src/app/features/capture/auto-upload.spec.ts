import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { OfflineUploadSync } from '../../core/offline/offline-upload-sync';
import { AutoUpload, isImageFile } from './auto-upload';
import { CaptureQueue } from './capture-queue';
import { DocumentImage } from './document-image';
import { PreparedImage } from './image-preparation';

describe('automatic upload', () => {
  const added: Blob[] = [];
  let synced = 0;

  beforeEach(() => {
    added.length = 0;
    synced = 0;

    const prepared: PreparedImage = {
      blob: new Blob([new Uint8Array(4)]),
      sha256: null,
      width: 1,
      height: 1,
      reEncoded: true,
    };

    TestBed.configureTestingModule({
      providers: [
        {
          provide: CaptureQueue,
          useValue: {
            add: (blob: Blob) => {
              added.push(blob);
              return { id: 'shot', prepared: signal(prepared).asReadonly() };
            },
            settled: Promise.resolve(),
            reconcile: () => Promise.resolve(),
          },
        },
        {
          provide: OfflineUploadSync,
          useValue: {
            state: signal([]).asReadonly(),
            syncing: signal(false),
            uploaded: signal(['shot']),
            syncNow: async () => {
              synced += 1;
            },
          },
        },
        {
          provide: DocumentImage,
          useValue: { open: () => Promise.reject(new Error('no canvas in tests')) },
        },
      ],
    });
  });

  it('accepts images and files without a type, and rejects everything else', () => {
    expect(isImageFile(new File([], 'a.jpg', { type: 'image/jpeg' }))).toBe(true);
    expect(isImageFile(new File([], 'a.heic', { type: '' }))).toBe(true);
    expect(isImageFile(new File([], 'a.pdf', { type: 'application/pdf' }))).toBe(false);
  });

  it('queues the photo and starts the upload straight away, with no review step', async () => {
    const uploads = TestBed.inject(AutoUpload);
    const photo = new Blob([new Uint8Array(8)], { type: 'image/jpeg' });

    await uploads.add(photo, 'camera');

    expect(added).toEqual([photo]);
    expect(synced).toBe(1);
    expect(uploads.busy()).toBe(false);
  });

  it('reports an image missing from both the queue and completed uploads', async () => {
    vi.spyOn(TestBed.inject(OfflineUploadSync), 'uploaded').mockReturnValue([]);
    const uploads = TestBed.inject(AutoUpload);
    await uploads.add(new Blob(['image']), 'camera');
    expect(uploads.storageFailed()).toBe(true);
  });

  it('counts accepted and rejected files', () => {
    const uploads = TestBed.inject(AutoUpload);

    const result = uploads.addFiles([
      new File([new Uint8Array(1)], 'a.jpg', { type: 'image/jpeg' }),
      new File([new Uint8Array(1)], 'b.txt', { type: 'text/plain' }),
    ]);

    expect(result).toEqual({ accepted: 1, rejected: 1 });
    expect(uploads.rejected()).toBe(1);
  });
});
