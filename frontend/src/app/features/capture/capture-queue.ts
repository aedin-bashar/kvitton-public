import { Injectable, Signal, WritableSignal, computed, inject, signal } from '@angular/core';
import { OfflineCaptureStore, ShotSource } from '../../core/offline/capture-store';
import { PreparedImage } from './image-preparation';
import { ImagePreparer } from './image-preparer';

export type { ShotSource };

export interface CapturedShot {
  readonly id: string;

  readonly blob: Blob;
  readonly edited?: boolean;

  readonly previewUrl: string;

  readonly takenAt: Date;
  readonly source: ShotSource;

  readonly fileName: string | null;

  readonly prepared: Signal<PreparedImage | null>;
}

@Injectable({ providedIn: 'root' })
export class CaptureQueue {
  private readonly preparer = inject(ImagePreparer);
  private readonly store = inject(OfflineCaptureStore);
  private readonly queued = signal<readonly CapturedShot[]>([]);
  private readonly hydrated = signal(false);
  readonly ready = this.hydrated.asReadonly();

  private readonly live = new Map<
    string,
    {
      readonly original: Blob;
      readonly prepared: WritableSignal<PreparedImage | null>;
      revision: number;
    }
  >();

  private tail: Promise<unknown> = Promise.resolve();

  readonly shots = this.queued.asReadonly();

  readonly count = computed(() => this.queued().length);

  constructor() {
    this.enqueue(async () => {
      try {
        await this.hydrate();
      } finally {
        this.hydrated.set(true);
      }
    });
  }

  get settled(): Promise<void> {
    return this.tail.then(
      () => undefined,
      () => undefined,
    );
  }

  add(blob: Blob, source: ShotSource, fileName: string | null = null): CapturedShot {
    const id = identifier();
    const prepared = signal<PreparedImage | null>(null);

    const shot: CapturedShot = {
      id,
      blob,
      previewUrl: URL.createObjectURL(blob),
      takenAt: new Date(),
      source,
      fileName,
      prepared: prepared.asReadonly(),
    };

    this.live.set(id, { original: blob, prepared, revision: 0 });
    this.queued.update((shots) => [...shots, shot]);

    this.enqueue(() =>
      this.store.append({
        id,
        original: blob,
        source,
        fileName,
        takenAt: shot.takenAt.getTime(),
        prepared: null,
        sha256: null,
        width: null,
        height: null,
        reEncoded: null,
      }),
    );

    this.prepare(id, blob, prepared);

    return shot;
  }

  selectImage(id: string, selected: Blob | null): void {
    const entry = this.live.get(id);
    const shot = this.queued().find((shot) => shot.id === id);
    if (!entry || !shot) return;
    const revision = ++entry.revision;
    entry.prepared.set(null);
    URL.revokeObjectURL(shot.previewUrl);
    this.queued.update((shots) =>
      shots.map((current) =>
        current.id === id
          ? {
              ...current,
              edited: selected !== null,
              previewUrl: URL.createObjectURL(selected ?? entry.original),
            }
          : current,
      ),
    );
    this.enqueue(() => this.store.selectImage(id, selected, revision));
    this.prepare(id, selected ?? entry.original, entry.prepared);
  }

  remove(id: string): void {
    const shot = this.queued().find((queued) => queued.id === id);

    if (shot === undefined) {
      return;
    }

    URL.revokeObjectURL(shot.previewUrl);
    this.live.delete(id);
    this.queued.update((shots) => shots.filter((queued) => queued.id !== id));
    this.enqueue(() => this.store.remove(id));
  }

  reconcile(): Promise<void> {
    const candidates = this.queued().map((shot) => shot.id);

    if (candidates.length > 0) {
      this.enqueue(() => this.reconcileNow(candidates));
    }

    return this.settled;
  }

  clear(): void {
    for (const shot of this.queued()) {
      URL.revokeObjectURL(shot.previewUrl);
    }

    this.live.clear();
    this.queued.set([]);
    this.enqueue(() => this.store.clear());
  }

  private async hydrate(): Promise<void> {
    const stored = await this.store.all();

    if (stored.length === 0) {
      return;
    }

    const restored = stored.map((row) => {
      const prepared = signal<PreparedImage | null>(
        row.prepared === null
          ? null
          : {
              blob: row.prepared,
              sha256: row.sha256,
              width: row.width,
              height: row.height,
              reEncoded: row.reEncoded ?? false,
            },
      );

      this.live.set(row.id, { original: row.original, prepared, revision: row.revision ?? 0 });

      const shot: CapturedShot = {
        id: row.id,
        blob: row.original,
        previewUrl: URL.createObjectURL(row.selected ?? row.original),
        edited: !!row.selected,
        takenAt: new Date(row.takenAt),
        source: row.source,
        fileName: row.fileName,
        prepared: prepared.asReadonly(),
      };

      return shot;
    });

    this.queued.update((current) => [...restored, ...current]);

    for (const row of stored) {
      const entry = row.prepared === null ? this.live.get(row.id) : undefined;

      if (entry !== undefined) {
        this.prepare(row.id, row.selected ?? entry.original, entry.prepared);
      }
    }
  }

  private async reconcileNow(candidates: readonly string[]): Promise<void> {
    const kept = new Set((await this.store.all()).map((row) => row.id));
    const stale = new Set(
      candidates.filter((id) => !kept.has(id) && this.queued().some((shot) => shot.id === id)),
    );

    if (stale.size === 0) {
      return;
    }

    for (const shot of this.queued()) {
      if (stale.has(shot.id)) {
        URL.revokeObjectURL(shot.previewUrl);
        this.live.delete(shot.id);
      }
    }

    this.queued.update((shots) => shots.filter((shot) => !stale.has(shot.id)));
  }

  private prepare(id: string, source: Blob, prepared: WritableSignal<PreparedImage | null>): void {
    const revision = this.live.get(id)?.revision;
    void this.preparer.prepare(source).then((result) => {
      if (!this.live.has(id) || this.live.get(id)?.revision !== revision) {
        return;
      }

      prepared.set(result);

      this.enqueue(() =>
        this.store.attachPrepared(
          id,
          {
            blob: result.blob,
            sha256: result.sha256,
            width: result.width,
            height: result.height,
            reEncoded: result.reEncoded,
          },
          revision,
        ),
      );
    });
  }

  private enqueue(operation: () => Promise<unknown>): void {
    this.tail = this.tail.then(operation, operation).catch(() => undefined);
  }
}

let counter = 0;

function identifier(): string {
  return globalThis.crypto?.randomUUID?.() ?? `shot-${++counter}`;
}
