import { DOCUMENT } from '@angular/common';
import { DestroyRef, Injectable, inject } from '@angular/core';
import {
  PrepareReply,
  PrepareRequest,
  PreparedImage,
  canvasSurface,
  prepareImage,
} from './image-preparation';

interface Outstanding {
  readonly source: Blob;
  readonly resolve: (prepared: PreparedImage) => void;
}

@Injectable({ providedIn: 'root' })
export class ImagePreparer {
  private readonly document = inject(DOCUMENT);
  private readonly outstanding = new Map<number, Outstanding>();

  private worker: Worker | null = null;
  private workerRuledOut = false;
  private lastId = 0;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.release());
  }

  prepare(source: Blob): Promise<PreparedImage> {
    const worker = this.open();

    if (worker === null) {
      return prepareImage(source, canvasSurface(this.document));
    }

    const id = ++this.lastId;

    return new Promise<PreparedImage>((resolve) => {
      this.outstanding.set(id, { source, resolve });
      worker.postMessage({ id, source } satisfies PrepareRequest);
    });
  }

  private open(): Worker | null {
    if (this.worker !== null || this.workerRuledOut) {
      return this.worker;
    }

    if (globalThis.Worker === undefined || globalThis.OffscreenCanvas === undefined) {
      this.workerRuledOut = true;
      return null;
    }

    try {
      const worker = new Worker(new URL('./image-preparation.worker', import.meta.url), {
        type: 'module',
      });

      worker.addEventListener('message', (event: MessageEvent<PrepareReply>) =>
        this.answer(event.data),
      );
      worker.addEventListener('error', () => this.giveUpOnTheWorker());

      this.worker = worker;

      return worker;
    } catch {
      this.workerRuledOut = true;

      return null;
    }
  }

  private answer(reply: PrepareReply): void {
    const waiting = this.outstanding.get(reply.id);

    if (waiting === undefined) {
      return;
    }

    this.outstanding.delete(reply.id);
    waiting.resolve(reply.prepared);
  }

  private giveUpOnTheWorker(): void {
    this.release();
    this.workerRuledOut = true;

    const stranded = [...this.outstanding.values()];

    this.outstanding.clear();

    for (const request of stranded) {
      void prepareImage(request.source, canvasSurface(this.document)).then(request.resolve);
    }
  }

  private release(): void {
    this.worker?.terminate();
    this.worker = null;
  }
}
