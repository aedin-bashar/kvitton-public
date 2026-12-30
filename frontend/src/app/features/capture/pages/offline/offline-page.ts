import { Location } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { Connectivity } from '../../../../core/offline/connectivity';
import {
  OfflineUploadPhase,
  OfflineUploadSync,
} from '../../../../core/offline/offline-upload-sync';
import { CapturedShot, CaptureQueue } from '../../capture-queue';

interface QueueRow {
  readonly id: string;
  readonly phase: OfflineUploadPhase;

  readonly previewUrl: string | null;

  readonly shotAt: string;

  readonly size: string | null;

  readonly chip: string;
}

@Component({
  selector: 'app-offline-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './offline-page.html',
})
export class OfflinePage {
  private readonly sync = inject(OfflineUploadSync);
  private readonly queue = inject(CaptureQueue);
  private readonly translations = inject(TranslationService);
  private readonly location = inject(Location);

  protected readonly connectivity = inject(Connectivity);
  protected readonly t = this.translations.t;

  protected readonly ready = this.sync.ready;
  protected readonly syncing = this.sync.syncing;

  protected readonly pending = computed(() => this.sync.state().length);

  protected readonly rows = computed<QueueRow[]>(() => {
    void this.translations.language();

    const shots = new Map(this.queue.shots().map((shot) => [shot.id, shot] as const));

    return this.sync.state().map((item) => {
      const shot = shots.get(item.id) ?? null;

      return {
        id: item.id,
        phase: item.phase,
        previewUrl: shot?.previewUrl ?? null,
        shotAt: shot ? this.shotAt(shot) : this.t('offline.shotUnknown'),
        size: shot ? this.shotSize(shot) : null,
        chip: this.chip(item.phase, item.attempts),
      };
    });
  });

  constructor() {
    effect(() => {
      this.sync.uploaded();
      void this.queue.reconcile();
    });
  }

  protected back(): void {
    this.location.back();
  }

  protected trySync(): void {
    void this.sync.syncNow();
  }

  protected remove(id: string): void {
    this.queue.remove(id);
    void this.sync.discard(id);
  }

  private chip(phase: OfflineUploadPhase, attempts: number): string {
    if (phase === 'uploading') {
      return this.t('offline.chip.uploading');
    }

    if (phase === 'failed') {
      return attempts <= 1
        ? this.t('offline.chip.failedOne')
        : this.t('offline.chip.failed', { count: attempts });
    }

    return this.t('offline.chip.queued');
  }

  private shotAt(shot: CapturedShot): string {
    const time = new Intl.DateTimeFormat(this.translations.language(), {
      hour: '2-digit',
      minute: '2-digit',
    }).format(shot.takenAt);

    return this.t('offline.shotAt', { time });
  }

  private shotSize(shot: CapturedShot): string {
    const language = this.translations.language();
    const kilobytes = (shot.prepared()?.blob ?? shot.blob).size / 1000;

    return kilobytes < 1000
      ? `${new Intl.NumberFormat(language, { maximumFractionDigits: 0 }).format(kilobytes)} kB`
      : `${new Intl.NumberFormat(language, { maximumFractionDigits: 1 }).format(kilobytes / 1000)} MB`;
  }
}
