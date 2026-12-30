import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subscription } from 'rxjs';
import { TranslationService } from '../../core/i18n/translation.service';
import { Receipts } from './data-access/receipts';

const NEAR_VIEWPORT = '360px 0px';

@Component({
  selector: 'app-receipt-thumbnail',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="thumb">
      @if (url(); as source) {
        <img
          class="h-full w-full object-cover"
          [src]="source"
          [alt]="t('a11y.receiptImage')"
          decoding="async"
        />
      }
    </div>
  `,
})
export class ReceiptThumbnail {
  private readonly receipts = inject(Receipts);
  private readonly destroyRef = inject(DestroyRef);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly t = inject(TranslationService).t;

  readonly receiptId = input.required<string>();

  protected readonly url = signal<string | null>(null);

  private readonly near = signal(typeof IntersectionObserver === 'undefined');

  private request: Subscription | null = null;

  constructor() {
    effect(() => {
      const receiptId = this.receiptId();
      const near = this.near();

      untracked(() => {
        this.forget();

        if (!near) {
          return;
        }

        this.request = this.receipts
          .thumbnail(receiptId)
          .pipe(takeUntilDestroyed(this.destroyRef))
          .subscribe({
            next: (blob) => this.url.set(URL.createObjectURL(blob)),
            error: () => this.url.set(null),
          });
      });
    });

    const observer = this.watchVisibility();

    this.destroyRef.onDestroy(() => {
      observer?.disconnect();
      this.forget();
    });
  }

  private watchVisibility(): IntersectionObserver | null {
    if (typeof IntersectionObserver === 'undefined') {
      return null;
    }

    const observer = new IntersectionObserver(
      (entries) => this.near.set(entries.some((entry) => entry.isIntersecting)),
      { rootMargin: NEAR_VIEWPORT },
    );

    observer.observe(this.host.nativeElement);

    return observer;
  }

  private forget(): void {
    this.request?.unsubscribe();
    this.request = null;

    const current = this.url();

    if (current !== null) {
      URL.revokeObjectURL(current);
      this.url.set(null);
    }
  }
}
