import { DOCUMENT } from '@angular/common';
import { DestroyRef, Injectable, inject, signal } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class PageVisibility {
  private readonly document = inject(DOCUMENT);

  private readonly showing = signal(this.document.visibilityState !== 'hidden');

  readonly visible = this.showing.asReadonly();

  constructor() {
    const update = (): void => this.showing.set(this.document.visibilityState !== 'hidden');

    this.document.addEventListener('visibilitychange', update);

    inject(DestroyRef).onDestroy(() => {
      this.document.removeEventListener('visibilitychange', update);
    });
  }
}
