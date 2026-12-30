import { TestBed } from '@angular/core/testing';
import { PrepareReply, PrepareRequest, PreparedImage } from './image-preparation';
import { ImagePreparer } from './image-preparer';

class FakeWorker {
  static readonly started: FakeWorker[] = [];

  readonly posted: PrepareRequest[] = [];

  terminated = 0;

  private readonly listeners = new Map<string, ((event: unknown) => void)[]>();

  constructor() {
    FakeWorker.started.push(this);
  }

  addEventListener(type: string, listener: (event: unknown) => void): void {
    this.listeners.set(type, [...(this.listeners.get(type) ?? []), listener]);
  }

  postMessage(request: PrepareRequest): void {
    this.posted.push(request);
  }

  terminate(): void {
    this.terminated += 1;
  }

  reply(id: number, prepared: Partial<PreparedImage> = {}): void {
    const message: PrepareReply = {
      id,
      prepared: {
        blob: new Blob(['prepared']),
        sha256: 'f'.repeat(64),
        width: 2000,
        height: 1500,
        reEncoded: true,
        ...prepared,
      },
    };

    this.raise('message', { data: message });
  }

  fail(): void {
    this.raise('error', new Event('error'));
  }

  private raise(type: string, event: unknown): void {
    for (const listener of this.listeners.get(type) ?? []) {
      listener(event);
    }
  }
}

function installWorkerSupport(supported: boolean): void {
  const globals = globalThis as unknown as Record<string, unknown>;

  if (!supported) {
    delete globals['Worker'];
    delete globals['OffscreenCanvas'];
    return;
  }

  globals['Worker'] = FakeWorker;
  globals['OffscreenCanvas'] = class {};
}

describe('deciding where a photograph is prepared', () => {
  let preparer: ImagePreparer;

  beforeEach(() => {
    FakeWorker.started.length = 0;
    TestBed.configureTestingModule({});
    preparer = TestBed.inject(ImagePreparer);
  });

  afterEach(() => installWorkerSupport(false));

  describe('in a browser with a worker', () => {
    beforeEach(() => installWorkerSupport(true));

    it('starts one worker for the whole application, and not before the first photograph', () => {
      expect(FakeWorker.started).toHaveLength(0);

      void preparer.prepare(new Blob(['one']));
      void preparer.prepare(new Blob(['two']));

      expect(FakeWorker.started).toHaveLength(1);
    });

    it('posts the photograph and answers with what the worker sent back', async () => {
      const source = new Blob(['photograph']);
      const prepared = preparer.prepare(source);
      const worker = FakeWorker.started[0];

      expect(worker.posted[0].source).toBe(source);

      worker.reply(worker.posted[0].id, { sha256: 'a'.repeat(64) });

      expect((await prepared).sha256).toBe('a'.repeat(64));
    });

    it('matches replies to requests by id, in whatever order they arrive', async () => {
      const first = preparer.prepare(new Blob(['first']));
      const second = preparer.prepare(new Blob(['second']));
      const worker = FakeWorker.started[0];
      const [one, two] = worker.posted;

      expect(one.id).not.toBe(two.id);

      worker.reply(two.id, { width: 222 });
      worker.reply(one.id, { width: 111 });

      expect((await first).width).toBe(111);
      expect((await second).width).toBe(222);
    });

    it('ignores a reply to a request nobody made', async () => {
      const prepared = preparer.prepare(new Blob(['photograph']));
      const worker = FakeWorker.started[0];

      worker.reply(9999, { width: 999 });
      worker.reply(worker.posted[0].id, { width: 111 });

      expect((await prepared).width).toBe(111);
    });

    it('finishes what was in flight when the worker fails, and stops using it', async () => {
      const stranded = preparer.prepare(new Blob(['photograph']));
      const worker = FakeWorker.started[0];

      worker.fail();

      expect(await stranded).toEqual(
        expect.objectContaining({ reEncoded: false, sha256: expect.any(String) }),
      );
      expect(worker.terminated).toBe(1);

      await preparer.prepare(new Blob(['another']));

      expect(FakeWorker.started).toHaveLength(1);
    });

    it('releases the worker when the application is torn down', () => {
      void preparer.prepare(new Blob(['photograph']));

      TestBed.resetTestingModule();

      expect(FakeWorker.started[0].terminated).toBe(1);
    });
  });

  describe('in a browser without one', () => {
    it('does not start a worker that has nothing to draw on', async () => {
      installWorkerSupport(true);
      delete (globalThis as unknown as Record<string, unknown>)['OffscreenCanvas'];

      await preparer.prepare(new Blob(['photograph']));

      expect(FakeWorker.started).toHaveLength(0);
    });

    it('still answers, and still hashes what it will send', async () => {
      const source = new Blob(['photograph']);

      const prepared = await preparer.prepare(source);

      expect(prepared.blob).toBe(source);
      expect(prepared.reEncoded).toBe(false);
      expect(prepared.sha256).toMatch(/^[0-9a-f]{64}$/);
    });
  });
});
