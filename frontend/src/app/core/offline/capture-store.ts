import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';

export type ShotSource = 'camera' | 'file';

const DATABASE_NAME = 'kvitton-capture';
const DATABASE_VERSION = 1;
const STORE_NAME = 'shots';

export interface StoredShot {
  readonly id: string;

  readonly seq: number;

  readonly original: Blob;
  readonly selected?: Blob | null;
  readonly revision?: number;

  readonly source: ShotSource;

  readonly fileName: string | null;

  readonly takenAt: number;

  readonly prepared: Blob | null;

  readonly sha256: string | null;

  readonly width: number | null;
  readonly height: number | null;

  readonly reEncoded: boolean | null;

  readonly uploadAttempts: number;

  readonly uploadError: string | null;
}

export interface PreparedRecord {
  readonly blob: Blob;
  readonly sha256: string | null;
  readonly width: number | null;
  readonly height: number | null;
  readonly reEncoded: boolean;
}

interface PersistedBytes {
  readonly buffer: ArrayBuffer;
  readonly type: string;
}

interface PersistedShot extends Omit<StoredShot, 'original' | 'prepared' | 'selected'> {
  readonly original: PersistedBytes;
  readonly selected?: PersistedBytes | null;
  readonly prepared: PersistedBytes | null;
}

@Injectable({ providedIn: 'root' })
export class OfflineCaptureStore {
  private readonly indexedDb = inject(DOCUMENT).defaultView?.indexedDB ?? null;

  private connection: Promise<IDBDatabase | null> | null = null;

  async append(shot: Omit<StoredShot, 'seq' | 'uploadAttempts' | 'uploadError'>): Promise<void> {
    const database = await this.open();

    if (database === null) {
      return;
    }

    const record: Omit<PersistedShot, 'seq'> = {
      id: shot.id,
      original: await bytes(shot.original),
      selected: shot.selected ? await bytes(shot.selected) : null,
      revision: shot.revision ?? 0,
      source: shot.source,
      fileName: shot.fileName,
      takenAt: shot.takenAt,
      prepared: shot.prepared === null ? null : await bytes(shot.prepared),
      sha256: shot.sha256,
      width: shot.width,
      height: shot.height,
      reEncoded: shot.reEncoded,
      uploadAttempts: 0,
      uploadError: null,
    };

    try {
      const transaction = database.transaction(STORE_NAME, 'readwrite');
      transaction.objectStore(STORE_NAME).add(record);
      await settled(transaction);
    } catch {}
  }

  async attachPrepared(id: string, prepared: PreparedRecord, revision?: number): Promise<void> {
    const database = await this.open();

    if (database === null) {
      return;
    }

    const packed = await bytes(prepared.blob);

    try {
      const transaction = database.transaction(STORE_NAME, 'readwrite');
      const store = transaction.objectStore(STORE_NAME);
      const existing = await request<PersistedShot | undefined>(store.index('id').get(id));

      if (
        existing === undefined ||
        (revision !== undefined && (existing.revision ?? 0) !== revision)
      ) {
        return;
      }

      store.put({
        ...existing,
        prepared: packed,
        sha256: prepared.sha256,
        width: prepared.width,
        height: prepared.height,
        reEncoded: prepared.reEncoded,
      } satisfies PersistedShot);

      await settled(transaction);
    } catch {}
  }

  async recordUploadFailure(id: string, attempts: number, error: string | null): Promise<void> {
    const database = await this.open();

    if (database === null) {
      return;
    }

    try {
      const transaction = database.transaction(STORE_NAME, 'readwrite');
      const store = transaction.objectStore(STORE_NAME);
      const existing = await request<PersistedShot | undefined>(store.index('id').get(id));

      if (existing === undefined) {
        return;
      }

      store.put({
        ...existing,
        uploadAttempts: attempts,
        uploadError: error,
      } satisfies PersistedShot);

      await settled(transaction);
    } catch {}
  }

  async remove(id: string): Promise<void> {
    const database = await this.open();

    if (database === null) {
      return;
    }

    try {
      const transaction = database.transaction(STORE_NAME, 'readwrite');
      const store = transaction.objectStore(STORE_NAME);
      const key = await request<IDBValidKey | undefined>(store.index('id').getKey(id));

      if (key === undefined) {
        return;
      }

      store.delete(key);
      await settled(transaction);
    } catch {}
  }

  async clear(): Promise<void> {
    const database = await this.open();

    if (database === null) {
      return;
    }

    try {
      const transaction = database.transaction(STORE_NAME, 'readwrite');
      transaction.objectStore(STORE_NAME).clear();
      await settled(transaction);
    } catch {}
  }

  async all(): Promise<StoredShot[]> {
    const database = await this.open();

    if (database === null) {
      return [];
    }

    try {
      const transaction = database.transaction(STORE_NAME, 'readonly');
      const rows = await request<PersistedShot[]>(transaction.objectStore(STORE_NAME).getAll());

      return rows.map((row) => ({
        id: row.id,
        seq: row.seq,
        original: blob(row.original),
        selected: row.selected ? blob(row.selected) : null,
        revision: row.revision ?? 0,
        source: row.source,
        fileName: row.fileName,
        takenAt: row.takenAt,
        prepared: row.prepared === null ? null : blob(row.prepared),
        sha256: row.sha256,
        width: row.width,
        height: row.height,
        reEncoded: row.reEncoded,
        uploadAttempts: row.uploadAttempts,
        uploadError: row.uploadError,
      }));
    } catch {
      return [];
    }
  }

  async selectImage(id: string, selected: Blob | null, revision: number): Promise<void> {
    const database = await this.open();
    if (!database) return;
    const packed = selected ? await bytes(selected) : null;
    try {
      const transaction = database.transaction(STORE_NAME, 'readwrite');
      const store = transaction.objectStore(STORE_NAME);
      const row = await request<PersistedShot | undefined>(store.index('id').get(id));
      if (!row) return;
      store.put({
        ...row,
        selected: packed,
        revision,
        prepared: null,
        sha256: null,
        width: null,
        height: null,
        reEncoded: null,
        uploadAttempts: 0,
        uploadError: null,
      } satisfies PersistedShot);
      await settled(transaction);
    } catch {}
  }

  private open(): Promise<IDBDatabase | null> {
    if (this.connection !== null) {
      return this.connection;
    }

    const factory = this.indexedDb;

    if (factory === null) {
      this.connection = Promise.resolve(null);

      return this.connection;
    }

    this.connection = new Promise<IDBDatabase | null>((resolve) => {
      let opening: IDBOpenDBRequest;

      try {
        opening = factory.open(DATABASE_NAME, DATABASE_VERSION);
      } catch {
        resolve(null);

        return;
      }

      opening.onupgradeneeded = () => {
        const database = opening.result;

        if (!database.objectStoreNames.contains(STORE_NAME)) {
          const store = database.createObjectStore(STORE_NAME, {
            keyPath: 'seq',
            autoIncrement: true,
          });
          store.createIndex('id', 'id', { unique: true });
        }
      };

      opening.onsuccess = () => resolve(opening.result);
      opening.onerror = () => resolve(null);
      opening.onblocked = () => resolve(null);
    });

    return this.connection;
  }
}

async function bytes(source: Blob): Promise<PersistedBytes> {
  return { buffer: await source.arrayBuffer(), type: source.type };
}

function blob(stored: PersistedBytes): Blob {
  return new Blob([stored.buffer], { type: stored.type });
}

function request<T>(source: IDBRequest<T>): Promise<T> {
  return new Promise<T>((resolve, reject) => {
    source.onsuccess = () => resolve(source.result);
    source.onerror = () => reject(source.error);
  });
}

function settled(transaction: IDBTransaction): Promise<void> {
  return new Promise<void>((resolve, reject) => {
    transaction.oncomplete = () => resolve();
    transaction.onerror = () => reject(transaction.error);
    transaction.onabort = () => reject(transaction.error);
  });
}
