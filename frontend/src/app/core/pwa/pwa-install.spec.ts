import { TestBed } from '@angular/core/testing';
import {
  INSTALL_PROMPT_SETTLED_KEY,
  PwaInstall,
  SUCCESSFUL_UPLOADS_KEY,
  UPLOADS_BEFORE_INSTALL_PROMPT,
} from './pwa-install';

class FakeInstallPromptEvent extends Event {
  preventedDefault = false;
  prompted = false;

  readonly userChoice = Promise.resolve({ outcome: 'accepted' as const });

  constructor() {
    super('beforeinstallprompt');
  }

  override preventDefault(): void {
    this.preventedDefault = true;
  }

  async prompt(): Promise<void> {
    this.prompted = true;
  }
}

describe('the PWA install offer', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
  });

  afterEach(() => {
    TestBed.resetTestingModule();
    localStorage.clear();
  });

  function offer(): {
    service: PwaInstall;
    fire: (event?: FakeInstallPromptEvent) => FakeInstallPromptEvent;
  } {
    const service = TestBed.inject(PwaInstall);

    return {
      service,
      fire: (event = new FakeInstallPromptEvent()) => {
        window.dispatchEvent(event);

        return event;
      },
    };
  }

  it('offers nothing before the browser has said the app is installable', () => {
    const { service } = offer();

    service.recordSuccessfulUpload();
    service.recordSuccessfulUpload();

    expect(service.canOfferInstall()).toBe(false);
  });

  it('suppresses the browser’s own infobar when it fires', () => {
    const { fire } = offer();

    expect(fire().preventedDefault).toBe(true);
  });

  it('does not offer on the first successful upload — spec §18.3', () => {
    const { service, fire } = offer();
    fire();

    service.recordSuccessfulUpload();

    expect(service.canOfferInstall()).toBe(false);
  });

  it('offers once the second successful upload lands', () => {
    const { service, fire } = offer();
    fire();

    service.recordSuccessfulUpload();
    service.recordSuccessfulUpload();

    expect(service.canOfferInstall()).toBe(true);
  });

  it('counts uploads across sessions — a stored one plus a new one reaches the threshold', () => {
    localStorage.setItem(SUCCESSFUL_UPLOADS_KEY, '1');

    const { service, fire } = offer();
    fire();

    service.recordSuccessfulUpload();

    expect(service.canOfferInstall()).toBe(true);
  });

  it('shows the browser dialog and spends the offer when the banner’s action is taken', async () => {
    const { service, fire } = offer();
    const event = fire();
    service.recordSuccessfulUpload();
    service.recordSuccessfulUpload();

    await service.offerInstall();

    expect(event.prompted).toBe(true);
    expect(service.canOfferInstall()).toBe(false);
    expect(localStorage.getItem(INSTALL_PROMPT_SETTLED_KEY)).toBe('1');
  });

  it('stays spent for a later session once the offer has been made', async () => {
    const first = offer();
    first.fire();
    first.service.recordSuccessfulUpload();
    first.service.recordSuccessfulUpload();
    await first.service.offerInstall();

    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});

    const { service, fire } = offer();
    fire();
    service.recordSuccessfulUpload();
    service.recordSuccessfulUpload();

    expect(service.canOfferInstall()).toBe(false);
  });

  it('spends the offer when the user closes the banner', () => {
    const { service, fire } = offer();
    fire();
    service.recordSuccessfulUpload();
    service.recordSuccessfulUpload();

    service.dismiss();

    expect(service.canOfferInstall()).toBe(false);
    expect(localStorage.getItem(INSTALL_PROMPT_SETTLED_KEY)).toBe('1');
  });

  it('spends the offer when the app reports it was installed', () => {
    const { service, fire } = offer();
    fire();
    service.recordSuccessfulUpload();
    service.recordSuccessfulUpload();

    window.dispatchEvent(new Event('appinstalled'));

    expect(service.canOfferInstall()).toBe(false);
  });

  it('never lets the stored tally grow past the threshold', () => {
    const { service, fire } = offer();
    fire();

    for (let i = 0; i < 10; i++) {
      service.recordSuccessfulUpload();
    }

    expect(Number(localStorage.getItem(SUCCESSFUL_UPLOADS_KEY))).toBe(
      UPLOADS_BEFORE_INSTALL_PROMPT,
    );
  });

  it('stops listening once its injector is destroyed', () => {
    const { service } = offer();

    TestBed.resetTestingModule();

    window.dispatchEvent(new FakeInstallPromptEvent());
    service.recordSuccessfulUpload();
    service.recordSuccessfulUpload();

    expect(service.canOfferInstall()).toBe(false);
  });
});
