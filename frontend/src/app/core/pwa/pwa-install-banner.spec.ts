import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TranslationService } from '../i18n/translation.service';
import { PwaInstallBanner } from './pwa-install-banner';
import { PwaInstall } from './pwa-install';

class StubPwaInstall {
  readonly canOfferInstall = signal(false);
  offered = 0;
  dismissed = 0;

  offerInstall(): Promise<void> {
    this.offered++;

    return Promise.resolve();
  }

  dismiss(): void {
    this.dismissed++;
    this.canOfferInstall.set(false);
  }
}

function host(fixture: ComponentFixture<PwaInstallBanner>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

describe('the PWA install banner', () => {
  let pwa: StubPwaInstall;

  beforeEach(() => {
    localStorage.clear();
    pwa = new StubPwaInstall();

    TestBed.configureTestingModule({
      providers: [{ provide: PwaInstall, useValue: pwa }],
    });
    TestBed.inject(TranslationService);
  });

  afterEach(() => localStorage.clear());

  async function render(): Promise<ComponentFixture<PwaInstallBanner>> {
    const fixture = TestBed.createComponent(PwaInstallBanner);

    await fixture.whenStable();

    return fixture;
  }

  it('renders nothing until the offer is available', async () => {
    const fixture = await render();

    expect(host(fixture).textContent?.trim()).toBe('');
  });

  it('draws a polite alert with the mockup’s wording once the offer is available', async () => {
    pwa.canOfferInstall.set(true);
    const fixture = await render();

    expect(host(fixture).querySelector('[role="status"]')).not.toBeNull();
    expect(host(fixture).textContent).toContain('Lägg till Kvitton på hemskärmen');
  });

  it('asks the service to show the browser dialog', async () => {
    pwa.canOfferInstall.set(true);
    const fixture = await render();

    host(fixture).querySelector<HTMLButtonElement>('button.text-brand-dark')!.click();

    expect(pwa.offered).toBe(1);
  });

  it('dismisses on the close control and disappears', async () => {
    pwa.canOfferInstall.set(true);
    const fixture = await render();

    host(fixture).querySelector<HTMLButtonElement>('button[aria-label="Stäng"]')!.click();
    await fixture.whenStable();

    expect(pwa.dismissed).toBe(1);
    expect(host(fixture).textContent?.trim()).toBe('');
  });

  it('follows the language catalogue', async () => {
    pwa.canOfferInstall.set(true);
    const fixture = await render();
    TestBed.inject(TranslationService).use('en');
    await fixture.whenStable();

    expect(host(fixture).textContent).toContain('Add Kvitton to your home screen');
  });
});
