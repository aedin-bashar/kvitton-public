import { onReceiptsUploaded } from '../../core/offline/offline-upload-sync';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  effect,
  inject,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslationService } from '../../core/i18n/translation.service';
import { AutoUpload } from './auto-upload';
import { OFFLINE_ROUTE } from './capture.paths';

const DONE_MESSAGE_MS = 4000;

function carriesFiles(event: DragEvent): boolean {
  return event.dataTransfer?.types.includes('Files') ?? false;
}

@Component({
  selector: 'app-upload-overlay',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  host: {
    '(window:dragover)': 'dragOver($event)',
    '(window:dragleave)': 'dragLeave($event)',
    '(window:drop)': 'drop($event)',
  },
  template: `
    @if (dragging()) {
      <div
        class="bg-brand/10 border-brand pointer-events-none fixed inset-3 z-50 flex items-center justify-center rounded-2xl border-2 border-dashed backdrop-blur-sm"
      >
        <div class="bg-surface rounded-2xl px-6 py-4 text-center shadow-lg">
          <div class="text-3xl" aria-hidden="true">🧾</div>
          <div class="mt-1 text-base font-semibold">{{ t('upload.drop') }}</div>
        </div>
      </div>
    }

    <div
      class="fixed right-4 bottom-[calc(88px+env(safe-area-inset-bottom))] left-4 z-40 flex flex-col items-center justify-center gap-2 md:bottom-6 md:left-auto"
      role="status"
      aria-live="polite"
    >
      @if (uploads.rejected()) {
        <div class="alert alert-warn">{{ t('capture.notAnImage') }}</div>
      }
      @if (uploads.busy()) {
        <div
          class="bg-ink flex items-center gap-2 rounded-full px-4 py-2.5 text-sm text-white shadow-lg"
        >
          <span class="spinner" aria-hidden="true"></span>
          {{ t('upload.busy') }}
        </div>
      } @else if (uploads.storageFailed()) {
        <div class="alert alert-danger">{{ t('upload.storageFailed') }}</div>
      } @else if (uploads.failed() > 0) {
        <a
          class="bg-danger flex min-h-11 items-center gap-2 rounded-full px-4 text-sm font-semibold text-white shadow-lg"
          [routerLink]="offlineRoute"
        >
          <span aria-hidden="true">⚠</span>
          {{ t('upload.failed', { count: uploads.failed() }) }}
        </a>
      } @else if (uploads.waiting() > 0) {
        <a
          class="bg-ink flex min-h-11 items-center rounded-full px-4 text-sm text-white shadow-lg"
          [routerLink]="offlineRoute"
        >
          {{ t('upload.queued', { count: uploads.waiting() }) }}
        </a>
      } @else if (done()) {
        <div
          class="bg-ink flex items-center gap-2 rounded-full px-4 py-2.5 text-sm text-white shadow-lg"
        >
          <span class="text-[#5eead4]" aria-hidden="true">✓</span>
          {{ t('upload.done') }}
        </div>
      }
    </div>
  `,
})
export class UploadOverlay {
  protected readonly uploads = inject(AutoUpload);
  protected readonly t = inject(TranslationService).t;
  protected readonly offlineRoute = OFFLINE_ROUTE;

  protected readonly dragging = signal(false);
  protected readonly done = signal(false);

  private timer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    onReceiptsUploaded(() => {
      this.done.set(true);
      clearTimeout(this.timer);
      this.timer = setTimeout(() => this.done.set(false), DONE_MESSAGE_MS);
    });
    effect((cleanup) => {
      if (!this.uploads.rejected()) return;
      const timer = setTimeout(() => this.uploads.rejected.set(0), DONE_MESSAGE_MS);
      cleanup(() => clearTimeout(timer));
    });

    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
  }

  protected dragOver(event: DragEvent): void {
    if (!carriesFiles(event)) return;
    event.preventDefault();
    this.dragging.set(true);
  }

  protected dragLeave(event: DragEvent): void {
    if (event.relatedTarget === null) this.dragging.set(false);
  }

  protected drop(event: DragEvent): void {
    if (!carriesFiles(event)) return;
    event.preventDefault();
    this.dragging.set(false);
    this.uploads.addFiles([...(event.dataTransfer?.files ?? [])]);
  }
}
