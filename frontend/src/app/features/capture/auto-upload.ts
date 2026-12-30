import { Injectable, Injector, computed, inject, signal } from '@angular/core';
import { toObservable } from '@angular/core/rxjs-interop';
import { filter, firstValueFrom, timeout } from 'rxjs';
import { ShotSource } from '../../core/offline/capture-store';
import { OfflineUploadSync } from '../../core/offline/offline-upload-sync';
import { CaptureQueue } from './capture-queue';
import { DocumentImage } from './document-image';

const PREPARE_TIMEOUT_MS = 120_000;

export function isImageFile(file: File): boolean {
  return file.type === '' || file.type.startsWith('image/');
}

@Injectable({ providedIn: 'root' })
export class AutoUpload {
  private readonly queue = inject(CaptureQueue);
  private readonly sync = inject(OfflineUploadSync);
  private readonly images = inject(DocumentImage);
  private readonly injector = inject(Injector);

  private readonly pending = signal(0);
  readonly rejected = signal(0);
  readonly storageFailed = signal(false);

  readonly busy = computed(
    () => this.pending() > 0 || this.sync.state().some((item) => item.phase === 'uploading'),
  );
  readonly failed = computed(
    () => this.sync.state().filter((item) => item.phase === 'failed').length,
  );
  readonly waiting = computed(
    () => this.sync.state().filter((item) => item.phase !== 'failed').length,
  );

  pick(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.addFiles([...(input.files ?? [])]);
    input.value = '';
  }

  addFiles(files: readonly File[]): { accepted: number; rejected: number } {
    const images = files.filter(isImageFile);

    this.rejected.set(files.length - images.length);
    for (const image of images) {
      void this.add(image, 'file', image.name);
    }

    return { accepted: images.length, rejected: files.length - images.length };
  }

  async add(blob: Blob, source: ShotSource, fileName: string | null = null): Promise<void> {
    if (!this.pending()) this.storageFailed.set(false);
    this.pending.update((count) => count + 1);

    try {
      const cropped = await this.crop(blob);
      const shot = this.queue.add(cropped, source, cropped === blob ? fileName : null);

      await firstValueFrom(
        toObservable(shot.prepared, { injector: this.injector }).pipe(
          filter((prepared) => prepared !== null),
          timeout(PREPARE_TIMEOUT_MS),
        ),
      ).catch(() => undefined);

      await this.queue.settled;
      await this.sync.syncNow();
      await this.queue.reconcile();
      if (
        !this.sync.syncing() &&
        !this.sync.uploaded().includes(shot.id) &&
        !this.sync.state().some((item) => item.id === shot.id)
      ) {
        this.storageFailed.set(true);
      }
    } finally {
      this.pending.update((count) => count - 1);
    }
  }

  private async crop(blob: Blob): Promise<Blob> {
    try {
      const source = await this.images.open(blob);

      try {
        const canvas = this.images.oriented(source, 0);
        const corners = this.images.detect(canvas);

        return corners === null ? blob : await this.images.render(canvas, corners);
      } finally {
        source.close();
      }
    } catch {
      return blob;
    }
  }
}
