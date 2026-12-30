import { defer, firstValueFrom, Observable } from 'rxjs';

// A frozen tab may keep the lock. After this long, continue without it instead of waiting forever.
export const TAB_LOCK_WAIT_MS = 10_000;

/** Runs the work in one tab at a time. Browsers without Web Locks run it directly. */
export function oneTabAtATime<T>(name: string, work: Observable<T>): Observable<T> {
  return defer(() => {
    const locks = globalThis.navigator?.locks;

    return locks === undefined ? work : withLock(locks, name, work);
  });
}

async function withLock<T>(locks: LockManager, name: string, work: Observable<T>): Promise<T> {
  let started = false;

  try {
    return await locks.request(name, { signal: AbortSignal.timeout(TAB_LOCK_WAIT_MS) }, () => {
      started = true;

      return firstValueFrom(work);
    });
  } catch (error: unknown) {
    if (started) {
      throw error;
    }

    return firstValueFrom(work);
  }
}
