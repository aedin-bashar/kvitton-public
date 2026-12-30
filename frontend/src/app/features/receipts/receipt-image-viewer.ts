import { A11yModule } from '@angular/cdk/a11y';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { TranslationService } from '../../core/i18n/translation.service';

interface Point {
  readonly x: number;
  readonly y: number;
}

interface Gesture {
  readonly distance: number | null;

  readonly at: Point;

  readonly scale: number;
  readonly offset: Point;
}

const CENTRE: Point = { x: 0, y: 0 };

const MIN_SCALE = 1;

const MAX_SCALE = 6;

const STEP_SCALE = 2.5;

const WHEEL_STEP = 1.15;

@Component({
  selector: 'app-receipt-image-viewer',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [A11yModule],
  template: `
    <div
      class="fixed inset-0 z-30 flex flex-col overflow-hidden pb-[calc(12px+env(safe-area-inset-bottom))] bg-[#0f172a]"
      role="dialog"
      aria-modal="true"
      [attr.aria-label]="t('detail.fullscreen')"
      cdkTrapFocus
      [cdkTrapFocusAutoCapture]="true"
      (keydown.escape)="close()"
    >
      <div
        #surface
        class="flex min-h-0 flex-1 touch-none items-center justify-center overflow-hidden"
        (pointerdown)="grab($event)"
        (pointermove)="move($event)"
        (pointerup)="release($event)"
        (pointercancel)="release($event)"
        (dblclick)="toggle($event)"
        (wheel)="roll($event)"
      >
        <img
          class="max-h-full max-w-full select-none"
          draggable="false"
          [src]="source()"
          [alt]="t('a11y.receiptImage')"
          [style.transform]="transform()"
        />
      </div>

      <button
        type="button"
        class="absolute top-[calc(8px+env(safe-area-inset-top))] right-2 flex h-11 w-11 items-center justify-center rounded-full bg-[rgb(15_23_42_/_0.72)] text-[17px] text-white"
        [attr.aria-label]="t('detail.close')"
        (click)="close()"
      >
        <span aria-hidden="true">✕</span>
      </button>

      <div
        class="flex shrink-0 self-center items-center gap-1 rounded-full bg-[rgb(15_23_42_/_0.72)] py-1 pr-1 pl-3"
      >
        <span class="text-2xs font-semibold text-white">{{ t('detail.pinch') }}</span>

        <button
          type="button"
          class="flex h-11 w-11 items-center justify-center text-[17px] text-white disabled:opacity-40"
          [attr.aria-label]="t('detail.zoomOut')"
          [disabled]="scale() <= minScale"
          (click)="zoomBy(1 / stepScale)"
        >
          <span aria-hidden="true">−</span>
        </button>

        <button
          type="button"
          class="flex h-11 w-11 items-center justify-center text-[17px] text-white disabled:opacity-40"
          [attr.aria-label]="t('detail.zoomIn')"
          [disabled]="scale() >= maxScale"
          (click)="zoomBy(stepScale)"
        >
          <span aria-hidden="true">＋</span>
        </button>
        <button
          type="button"
          class="flex h-11 min-w-11 items-center justify-center px-2 text-sm text-white"
          [attr.aria-label]="t('detail.resetZoom')"
          [title]="t('detail.resetZoom')"
          (click)="zoomBy(minScale / scale())"
        >
          <span aria-hidden="true">↺</span>
        </button>
      </div>
    </div>
  `,
})
export class ReceiptImageViewer {
  protected readonly t = inject(TranslationService).t;

  readonly source = input.required<string>();

  readonly closed = output<void>();

  protected readonly minScale = MIN_SCALE;
  protected readonly maxScale = MAX_SCALE;
  protected readonly stepScale = STEP_SCALE;

  protected readonly scale = signal(MIN_SCALE);

  private readonly offset = signal<Point>(CENTRE);

  protected readonly transform = computed(() => {
    const { x, y } = this.offset();

    return `translate(${x}px, ${y}px) scale(${this.scale()})`;
  });

  private readonly surface = viewChild<ElementRef<HTMLElement>>('surface');

  private readonly pointers = new Map<number, Point>();

  private gesture: Gesture | null = null;

  protected grab(event: PointerEvent): void {
    (event.target as Partial<HTMLElement>).setPointerCapture?.(event.pointerId);

    this.pointers.set(event.pointerId, { x: event.clientX, y: event.clientY });
    this.restart();
  }

  protected move(event: PointerEvent): void {
    if (!this.pointers.has(event.pointerId) || this.gesture === null) {
      return;
    }

    this.pointers.set(event.pointerId, { x: event.clientX, y: event.clientY });

    const fingers = [...this.pointers.values()];
    const gesture = this.gesture;

    if (gesture.distance !== null && fingers.length >= 2) {
      const span = distanceBetween(fingers[0], fingers[1]);

      this.zoomAround(
        gesture.scale * (span / gesture.distance),
        this.pointOn(midpointOf(fingers)),
        gesture,
      );

      return;
    }

    if (fingers.length !== 1 || this.scale() <= MIN_SCALE) {
      return;
    }

    const at = this.pointOn(fingers[0]);

    this.offset.set(
      this.contained({
        x: gesture.offset.x + (at.x - gesture.at.x),
        y: gesture.offset.y + (at.y - gesture.at.y),
      }),
    );
  }

  protected release(event: PointerEvent): void {
    this.pointers.delete(event.pointerId);
    this.restart();

    if (this.pointers.size === 0 && this.scale() <= MIN_SCALE) {
      this.offset.set(CENTRE);
    }
  }

  protected toggle(event: MouseEvent): void {
    const wanted = this.scale() > MIN_SCALE ? MIN_SCALE : STEP_SCALE;

    this.zoomAround(wanted, this.pointOn({ x: event.clientX, y: event.clientY }));
  }

  protected roll(event: WheelEvent): void {
    event.preventDefault();

    const factor = event.deltaY < 0 ? WHEEL_STEP : 1 / WHEEL_STEP;

    this.zoomAround(this.scale() * factor, this.pointOn({ x: event.clientX, y: event.clientY }));
  }

  protected zoomBy(factor: number): void {
    this.zoomAround(this.scale() * factor, CENTRE);
  }

  protected close(): void {
    this.closed.emit();
  }

  private zoomAround(wanted: number, at: Point, from?: Gesture): void {
    const anchor = from?.at ?? at;
    const scale = from?.scale ?? this.scale();
    const offset = from?.offset ?? this.offset();
    const next = clamp(wanted, MIN_SCALE, MAX_SCALE);
    const ratio = next / scale;

    this.scale.set(next);
    this.offset.set(
      next <= MIN_SCALE
        ? CENTRE
        : this.contained({
            x: at.x - ratio * (anchor.x - offset.x),
            y: at.y - ratio * (anchor.y - offset.y),
          }),
    );
  }

  private restart(): void {
    const fingers = [...this.pointers.values()];

    this.gesture =
      fingers.length === 0
        ? null
        : {
            distance: fingers.length >= 2 ? distanceBetween(fingers[0], fingers[1]) : null,
            at: this.pointOn(fingers.length >= 2 ? midpointOf(fingers) : fingers[0]),
            scale: this.scale(),
            offset: this.offset(),
          };
  }

  private pointOn(client: Point): Point {
    const box = this.surface()?.nativeElement.getBoundingClientRect();

    if (box === undefined || box.width === 0) {
      return client;
    }

    return { x: client.x - (box.left + box.width / 2), y: client.y - (box.top + box.height / 2) };
  }

  private contained(offset: Point): Point {
    const surface = this.surface()?.nativeElement;
    const image = surface?.querySelector('img');

    if (surface === undefined || surface === null || image === null || image === undefined) {
      return offset;
    }

    const frame = surface.getBoundingClientRect();

    if (frame.width === 0 || image.clientWidth === 0) {
      return offset;
    }

    const scale = this.scale();

    return {
      x: clampAbs(offset.x, Math.max(0, (image.clientWidth * scale - frame.width) / 2)),
      y: clampAbs(offset.y, Math.max(0, (image.clientHeight * scale - frame.height) / 2)),
    };
  }
}

function distanceBetween(a: Point, b: Point): number {
  return Math.hypot(a.x - b.x, a.y - b.y);
}

function midpointOf(points: readonly Point[]): Point {
  return { x: (points[0].x + points[1].x) / 2, y: (points[0].y + points[1].y) / 2 };
}

function clamp(value: number, lowest: number, highest: number): number {
  return Math.min(highest, Math.max(lowest, value));
}

function clampAbs(value: number, limit: number): number {
  return clamp(value, -limit, limit);
}
