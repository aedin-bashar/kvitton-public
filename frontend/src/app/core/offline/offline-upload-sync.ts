import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, Signal, effect, inject, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ErrorCode, errorCodeOf } from '../api/problem-details';
import { PwaInstall } from '../pwa/pwa-install';
import { OfflineCaptureStore, StoredShot } from './capture-store';
import { Connectivity } from './connectivity';
import { CaptureCoordination } from './capture-coordination';

const RECEIPTS_ENDPOINT = '/api/receipts';

const COMPLETED_HISTORY = 200;

export type OfflineUploadPhase = 'waiting' | 'uploading' | 'failed';

export interface OfflineUploadItem {
  readonly id: string;

  readonly phase: OfflineUploadPhase;

  readonly attempts: number;

  readonly error: string | null;
}

@Injectable({ providedIn: 'root' })
export class OfflineUploadSync {
  private readonly store = inject(OfflineCaptureStore);
  private readonly coordination = inject(CaptureCoordination);
  private readonly connectivity = inject(Connectivity);
  private readonly pwaInstall = inject(PwaInstall);
  private readonly http = inject(HttpClient);

  private readonly items = signal<readonly OfflineUploadItem[]>([]);
  private readonly draining = signal(false);
  private readonly completed = signal<readonly string[]>([]);
  private readonly hydrated = signal(false);

  readonly state: Signal<readonly OfflineUploadItem[]> = this.items.asReadonly();

  readonly syncing = this.draining.asReadonly();

  readonly ready = this.hydrated.asReadonly();

  readonly uploaded = this.completed.asReadonly();

  private uploadingId: string | null = null;

  private drainAgain = false;

  private wasOnline: boolean;

  constructor() {
    this.wasOnline = this.connectivity.online();

    effect(() => {
      const online = this.connectivity.online();
      const reconnected = online && !this.wasOnline;
      this.wasOnline = online;

      if (reconnected) {
        void this.drain();
      }
    });

    void this.refreshState();

    if (this.connectivity.online()) {
      void this.drain();
    }
  }

  async syncNow(): Promise<void> {
    await this.drain();
  }

  async discard(id: string): Promise<void> {
    await this.store.remove(id);
    await this.refreshState();
  }

  private async refreshState(): Promise<void> {
    const rows = await this.store.all();

    this.hydrated.set(true);

    this.items.set(
      rows.map((row) => ({
        id: row.id,
        phase:
          row.id === this.uploadingId ? 'uploading' : row.uploadAttempts > 0 ? 'failed' : 'waiting',
        attempts: row.uploadAttempts,
        error: row.uploadError,
      })),
    );
  }

  private async drain(): Promise<void> {
    if (this.draining()) {
      this.drainAgain = true;
      return;
    }

    if (!this.connectivity.online()) {
      await this.refreshState();

      return;
    }

    this.draining.set(true);

    try {
      await this.refreshState();

      const rows = await this.store.all();

      for (const row of rows) {
        if (row.prepared === null) {
          continue;
        }

        if (!this.connectivity.online()) {
          break;
        }

        if (!this.coordination.claim(row.id)) continue;
        try {
          const latest = (await this.store.all()).find((current) => current.id === row.id);
          if (!latest?.prepared) continue;
          if (await this.send(latest, latest.prepared)) break;
        } finally {
          this.coordination.finish(row.id);
        }
      }
    } finally {
      this.draining.set(false);
      await this.refreshState();
    }

    if (this.drainAgain) {
      this.drainAgain = false;
      await this.drain();
    }
  }

  private async send(row: StoredShot, prepared: Blob): Promise<boolean> {
    this.uploadingId = row.id;
    this.patch(row.id, { phase: 'uploading' });

    try {
      await firstValueFrom(this.http.post(RECEIPTS_ENDPOINT, bodyFor(row, prepared)));

      this.uploadingId = null;
      await this.store.remove(row.id);
      this.pwaInstall.recordSuccessfulUpload();
      this.completed.update((ids) => [...ids, row.id].slice(-COMPLETED_HISTORY));

      return false;
    } catch (error) {
      this.uploadingId = null;

      if (errorCodeOf(error) === ErrorCode.DuplicateExact) {
        await this.store.remove(row.id);
        this.completed.update((ids) => [...ids, row.id].slice(-COMPLETED_HISTORY));

        return false;
      }

      const transport = error instanceof HttpErrorResponse && error.status === 0;
      const code = errorCodeOf(error) ?? (transport ? 'transport' : 'unexpected');
      const attempts = row.uploadAttempts + 1;

      await this.store.recordUploadFailure(row.id, attempts, code);
      this.patch(row.id, { phase: 'failed', attempts, error: code });

      return transport;
    }
  }

  private patch(id: string, change: Partial<Omit<OfflineUploadItem, 'id'>>): void {
    this.items.update((items) =>
      items.map((item) => (item.id === id ? { ...item, ...change } : item)),
    );
  }
}

function bodyFor(row: StoredShot, prepared: Blob): FormData {
  const body = new FormData();

  const name = row.reEncoded || row.fileName === null ? 'kvitto.jpg' : row.fileName;

  body.append('file', prepared, name);

  return body;
}

export function onReceiptsUploaded(refresh: () => void): void {
  const sync = inject(OfflineUploadSync);
  let previous = sync.uploaded();
  effect(() => {
    if (sync.syncing() || sync.uploaded() === previous) return;
    previous = sync.uploaded();
    untracked(refresh);
  });
}
