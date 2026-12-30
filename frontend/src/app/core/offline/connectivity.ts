import { DOCUMENT } from '@angular/common';
import { DestroyRef, Injectable, inject, signal } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class Connectivity {
  private readonly view = inject(DOCUMENT).defaultView;

  private readonly connected = signal(this.view?.navigator.onLine ?? true);

  readonly online = this.connected.asReadonly();

  constructor() {
    const view = this.view;

    if (view === null) {
      return;
    }

    const update = (): void => this.connected.set(view.navigator.onLine);

    view.addEventListener('online', update);
    view.addEventListener('offline', update);

    inject(DestroyRef).onDestroy(() => {
      view.removeEventListener('online', update);
      view.removeEventListener('offline', update);
    });
  }
}
