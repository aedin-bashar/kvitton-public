import { DOCUMENT } from '@angular/common';
import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';

interface InstallPromptEvent extends Event {
  prompt(): Promise<void>;
  readonly userChoice: Promise<{ readonly outcome: 'accepted' | 'dismissed' }>;
}

export const UPLOADS_BEFORE_INSTALL_PROMPT = 2;

export const SUCCESSFUL_UPLOADS_KEY = 'kvitton.pwa.successfulUploads';
export const INSTALL_PROMPT_SETTLED_KEY = 'kvitton.pwa.installPromptSettled';

@Injectable({ providedIn: 'root' })
export class PwaInstall {
  private readonly view = inject(DOCUMENT).defaultView;

  private readonly deferred = signal<InstallPromptEvent | null>(null);

  private readonly uploads = signal(readCount(this.view));

  private readonly spent = signal(readSpent(this.view));

  readonly canOfferInstall = computed(
    () =>
      this.deferred() !== null && !this.spent() && this.uploads() >= UPLOADS_BEFORE_INSTALL_PROMPT,
  );

  constructor() {
    const view = this.view;

    if (view === null) {
      return;
    }

    if ((view.matchMedia?.('(display-mode: standalone)').matches ?? false) === true) {
      this.spent.set(true);
    }

    const capture = (event: Event): void => {
      event.preventDefault();
      this.deferred.set(event as InstallPromptEvent);
    };

    const installed = (): void => {
      this.deferred.set(null);
      this.settle();
    };

    view.addEventListener('beforeinstallprompt', capture);
    view.addEventListener('appinstalled', installed);

    inject(DestroyRef).onDestroy(() => {
      view.removeEventListener('beforeinstallprompt', capture);
      view.removeEventListener('appinstalled', installed);
    });
  }

  recordSuccessfulUpload(): void {
    if (this.spent() || this.uploads() >= UPLOADS_BEFORE_INSTALL_PROMPT) {
      return;
    }

    const next = this.uploads() + 1;
    this.uploads.set(next);
    write(this.view, SUCCESSFUL_UPLOADS_KEY, String(next));
  }

  async offerInstall(): Promise<void> {
    const event = this.deferred();

    if (event === null) {
      return;
    }

    this.deferred.set(null);
    this.settle();

    await event.prompt();
  }

  dismiss(): void {
    this.deferred.set(null);
    this.settle();
  }

  private settle(): void {
    this.spent.set(true);
    write(this.view, INSTALL_PROMPT_SETTLED_KEY, '1');
  }
}

function readCount(view: Window | null): number {
  try {
    const stored = Number(view?.localStorage.getItem(SUCCESSFUL_UPLOADS_KEY));

    return Number.isInteger(stored) && stored > 0
      ? Math.min(stored, UPLOADS_BEFORE_INSTALL_PROMPT)
      : 0;
  } catch {
    return 0;
  }
}

function readSpent(view: Window | null): boolean {
  try {
    return view?.localStorage.getItem(INSTALL_PROMPT_SETTLED_KEY) === '1';
  } catch {
    return false;
  }
}

function write(view: Window | null, key: string, value: string): void {
  try {
    view?.localStorage.setItem(key, value);
  } catch {}
}
