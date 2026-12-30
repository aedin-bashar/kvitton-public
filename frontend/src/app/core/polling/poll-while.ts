import { DOCUMENT } from '@angular/common';
import { Signal, effect, inject } from '@angular/core';
import { Connectivity } from '../offline/connectivity';
import { PageVisibility } from './page-visibility';

export const POLL_EAGER_MS = 5_000;

export const POLL_PATIENT_MS = 30_000;

// Ten minutes. Reading one receipt with the model and OCR can take five, after a wait in the queue.
export const POLL_EAGER_TICKS = 120;

export function pollWhile(watching: Signal<boolean>, ask: () => void): void {
  const view = inject(DOCUMENT).defaultView;
  const visible = inject(PageVisibility).visible;
  const online = inject(Connectivity).online;

  let paused = false;

  effect((onCleanup) => {
    if (view === null || !watching()) {
      paused = false;
      return;
    }

    if (!visible() || !online()) {
      paused = true;
      return;
    }

    // What is on screen may be old after a pause, so the first question does not wait.
    let resuming = paused;
    let ticks = 0;
    let handle = 0;
    paused = false;

    const schedule = (): void => {
      handle = view.setTimeout(
        () => {
          resuming = false;
          ticks += 1;
          schedule();
          ask();
        },
        resuming ? 0 : ticks < POLL_EAGER_TICKS ? POLL_EAGER_MS : POLL_PATIENT_MS,
      );
    };

    schedule();
    onCleanup(() => view.clearTimeout(handle));
  });
}
