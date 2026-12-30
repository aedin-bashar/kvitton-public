import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  effect,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { TranslationKey } from '../../../../core/i18n/translations';
import { Connectivity } from '../../../../core/offline/connectivity';
import { Camera, CameraSession } from '../../camera';
import { AutoUpload } from '../../auto-upload';
import { OFFLINE_ROUTE, RECEIPTS_ROUTE } from '../../capture.paths';

type CameraState = 'starting' | 'live' | 'unavailable';

@Component({
  selector: 'app-capture',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  templateUrl: './capture.html',
})
export class Capture {
  private readonly camera = inject(Camera);
  private readonly router = inject(Router);
  private readonly translations = inject(TranslationService);

  protected readonly uploads = inject(AutoUpload);
  protected readonly connectivity = inject(Connectivity);
  protected readonly t = this.translations.t;

  protected readonly offlineRoute = OFFLINE_ROUTE;

  private readonly preview = viewChild<ElementRef<HTMLVideoElement>>('preview');

  private readonly session = signal<CameraSession | null>(null);

  protected readonly awaitingConnection = signal(false);
  private destroyed = false;

  protected readonly state = signal<CameraState>('starting');
  protected readonly torchOn = signal(false);
  protected readonly busy = signal(false);

  protected readonly notice = signal<TranslationKey | null>(null);

  constructor() {
    this.start();

    effect(() => {
      if (this.awaitingConnection() && this.connectivity.online()) {
        this.awaitingConnection.set(false);
        this.finish();
      }
    });

    effect(() => {
      const element = this.preview()?.nativeElement;
      const session = this.session();

      if (element === undefined || session === null || element.srcObject === session.stream) {
        return;
      }

      element.srcObject = session.stream;

      void Promise.resolve(element.play()).catch(() => undefined);
    });

    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      this.session()?.stop();
    });
  }

  protected get torchSupported(): boolean {
    return this.session()?.torchSupported === true;
  }

  protected async shoot(): Promise<void> {
    const element = this.preview()?.nativeElement;

    if (element === undefined || this.busy()) {
      return;
    }

    this.busy.set(true);

    try {
      void this.uploads.add(await this.camera.grab(element), 'camera');
      if (!this.destroyed) this.finish();
    } catch {
      this.notice.set('capture.shotFailed');
    } finally {
      this.busy.set(false);
    }
  }

  protected pick(event: Event): void {
    const input = event.target as HTMLInputElement;
    const { accepted, rejected } = this.uploads.addFiles([...(input.files ?? [])]);

    if (accepted > 0) this.finish();
    this.notice.set(rejected > 0 ? 'capture.notAnImage' : null);

    input.value = '';
  }

  protected async toggleTorch(): Promise<void> {
    const session = this.session();

    if (session === null || !session.torchSupported) {
      return;
    }

    const next = !this.torchOn();

    try {
      await session.setTorch(next);
      this.torchOn.set(next);
      this.notice.set(null);
    } catch {
      this.notice.set('capture.torchFailed');
    }
  }

  protected close(): void {
    void this.router.navigateByUrl(RECEIPTS_ROUTE);
  }

  private finish(): void {
    if (!this.connectivity.online()) {
      this.awaitingConnection.set(true);
      return;
    }
    void this.router.navigateByUrl(RECEIPTS_ROUTE, { replaceUrl: true });
  }

  private start(): void {
    if (!this.camera.supported()) {
      this.state.set('unavailable');
      return;
    }

    this.camera.open().then(
      (session) => {
        if (this.destroyed) {
          session.stop();
          return;
        }

        this.session.set(session);
        this.state.set('live');
      },
      () => this.state.set('unavailable'),
    );
  }
}
