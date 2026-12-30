import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { OfflineCaptureStore, StoredShot } from '../../../../core/offline/capture-store';
import { OfflineUploadSync } from '../../../../core/offline/offline-upload-sync';
import { PwaInstall } from '../../../../core/pwa/pwa-install';
import { PreparedImage } from '../../image-preparation';
import { ImagePreparer } from '../../image-preparer';
import { OfflinePage } from './offline-page';

function jpeg(bytes = 400): Blob {
  return new Blob([new Uint8Array(bytes).fill(7)], { type: 'image/jpeg' });
}

type NewShot = Omit<StoredShot, 'seq' | 'uploadAttempts' | 'uploadError'>;

function storedShot(over: Partial<NewShot> = {}): NewShot {
  return {
    id: crypto.randomUUID(),
    original: jpeg(900),
    source: 'camera',
    fileName: null,
    takenAt: new Date('2026-09-05T09:38:00').getTime(),
    prepared: jpeg(120_000),
    sha256: 'a'.repeat(64),
    width: 2000,
    height: 2667,
    reEncoded: true,
    ...over,
  };
}

class IdlePreparer {
  prepare(): Promise<PreparedImage> {
    return new Promise<PreparedImage>(() => undefined);
  }
}

async function settle(): Promise<void> {
  for (let i = 0; i < 20; i += 1) {
    await Promise.resolve();
    await new Promise<void>((resolve) => setTimeout(resolve, 0));
  }
}

describe('the offline queue view', () => {
  const onLine = Object.getOwnPropertyDescriptor(Navigator.prototype, 'onLine');

  let http: HttpTestingController;
  let store: OfflineCaptureStore;

  function pretendOnline(online: boolean): void {
    Object.defineProperty(navigator, 'onLine', { configurable: true, get: () => online });
  }

  beforeEach(() => {
    localStorage.clear();
    pretendOnline(false);

    let created = 0;
    URL.createObjectURL = () => `blob:kvitton/${(created += 1)}`;
    URL.revokeObjectURL = () => undefined;

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ImagePreparer, useClass: IdlePreparer },
        { provide: PwaInstall, useValue: { recordSuccessfulUpload: () => undefined } },
      ],
    });

    http = TestBed.inject(HttpTestingController);
    store = TestBed.inject(OfflineCaptureStore);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
    expect(onLine).toBeDefined();
    delete (navigator as unknown as Record<string, unknown>)['onLine'];
  });

  async function render(): Promise<ComponentFixture<OfflinePage>> {
    const fixture = TestBed.createComponent(OfflinePage);
    fixture.detectChanges();
    await settle();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<OfflinePage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('lists every queued shot, oldest first, with its time, size and status', async () => {
    await store.append(storedShot({ takenAt: new Date('2026-09-05T08:52:00').getTime() }));
    await store.append(storedShot({ takenAt: new Date('2026-09-05T09:38:00').getTime() }));

    const fixture = await render();

    const rows = fixture.nativeElement.querySelectorAll('.thumb');
    expect(rows.length).toBe(2);

    const body = text(fixture);
    expect(body).toContain('Fotat 08:52');
    expect(body).toContain('Fotat 09:38');
    expect(body).toContain('120 kB');
    expect(body).toContain('I kö');

    const times = [...fixture.nativeElement.querySelectorAll('.font-medium')].map((n) =>
      (n as HTMLElement).textContent?.trim(),
    );
    expect(times).toEqual(['Fotat 08:52', 'Fotat 09:38']);
  });

  it('says how many receipts are held on the device while there is no connection', async () => {
    await store.append(storedShot());
    await store.append(storedShot());

    const fixture = await render();

    expect(text(fixture)).toContain(
      'Ingen anslutning. 2 kvitton ligger säkert kvar på enheten och laddas upp automatiskt när du får täckning igen.',
    );
  });

  it('shows the empty state when nothing is waiting', async () => {
    const fixture = await render();

    const body = text(fixture);
    expect(body).toContain('Allt är uppladdat');
    expect(body).toContain('Inget väntar.');
    expect(fixture.nativeElement.querySelector('.thumb')).toBeNull();
  });

  it('draws a failed shot with its attempt count and a retry action', async () => {
    const shot = storedShot();
    await store.append(shot);
    await store.recordUploadFailure(shot.id, 2, 'transport');

    const fixture = await render();

    const body = text(fixture);
    expect(body).toContain('Misslyckades 2 ggr');

    const chip = fixture.nativeElement.querySelector('.chip-failed') as HTMLElement;
    expect(chip).not.toBeNull();

    const retry = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b) => (b as HTMLElement).textContent?.trim() === 'Försök',
    );
    expect(retry).toBeDefined();
  });

  it('removes a shot from both the in-memory queue and the store when its ✕ is pressed', async () => {
    await store.append(storedShot());
    await store.append(storedShot());

    const fixture = await render();

    const remove = fixture.nativeElement.querySelector(
      'button[aria-label="Ta bort bilden"]',
    ) as HTMLButtonElement;
    remove.click();
    await settle();
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelectorAll('.thumb').length).toBe(1);
    expect((await store.all()).length).toBe(1);
  });

  it('uploads the queue when it is opened online', async () => {
    pretendOnline(true);
    await store.append(storedShot());

    const fixture = await render();

    http.expectOne('/api/receipts').flush({ id: crypto.randomUUID(), status: 'Queued' });
    await settle();
    fixture.detectChanges();

    expect(await store.all()).toEqual([]);
    expect(text(fixture)).toContain('Allt är uppladdat');
  });

  it('runs another upload pass from the "try to upload them all now" button', async () => {
    await store.append(storedShot());

    const fixture = await render();

    const sync = TestBed.inject(OfflineUploadSync);
    const syncNow = vi.spyOn(sync, 'syncNow');

    (
      [...fixture.nativeElement.querySelectorAll('button')].find(
        (b) => (b as HTMLElement).textContent?.trim() === 'Försök ladda upp alla nu',
      ) as HTMLButtonElement
    ).click();

    expect(syncNow).toHaveBeenCalled();
  });

  it('says it in English too', async () => {
    await store.append(storedShot());

    const fixture = await render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('Waiting to upload');
    expect(body).toContain('Queued');
  });
});
