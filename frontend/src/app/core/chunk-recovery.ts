import { Location } from '@angular/common';
import { inject, InjectionToken } from '@angular/core';
import { NavigationError, Router } from '@angular/router';
import { SwUpdate } from '@angular/service-worker';

const lastRetry = 'kvitton.chunkRetry';
const updateTimeout = 10000;
export const openPage = new InjectionToken<(url: string) => void>('Open page', {
  factory: () => (url) => window.location.assign(url),
});

/** A cached shell can name chunks that later deployments removed. Fetch the new shell and reopen. */
export function recoverMissingChunk(event: NavigationError): void {
  if (!navigator.onLine) return;
  if (
    !/failed to fetch dynamically imported module|importing a module script failed|error loading dynamically imported module|ChunkLoadError/i.test(
      String(event.error),
    )
  )
    return;

  const router = inject(Router);
  const target = inject(Location).prepareExternalUrl(event.url);
  const open = inject(openPage);
  const updates = inject(SwUpdate);
  const previousId = router.lastSuccessfulNavigation()?.id;
  void updateAndOpen(
    async () => {
      if (updates.isEnabled) await updates.checkForUpdate();
    },
    () => {
      // Don't take the user back if they have since navigated elsewhere.
      if (router.lastSuccessfulNavigation()?.id === previousId && !router.currentNavigation()) {
        open(target);
      }
    },
  );
}

async function updateAndOpen(update: () => Promise<void>, open: () => void): Promise<void> {
  try {
    const storage = window.sessionStorage;
    const now = Date.now();
    if (now - Number(storage.getItem(lastRetry)) < 60000) return;
    storage.setItem(lastRetry, String(now));
  } catch {
    // No persistent loop guard available.
    return;
  }
  try {
    // The check never settles on a page without an active service worker.
    await Promise.race([update(), new Promise((resolve) => setTimeout(resolve, updateTimeout))]);
  } catch {
    // A full navigation can still get a fresh shell from the server.
  }
  // Let the router finish cancelling the failed navigation first.
  setTimeout(open, 0);
}
