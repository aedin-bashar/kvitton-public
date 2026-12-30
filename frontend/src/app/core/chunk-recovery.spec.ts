import { APP_BASE_HREF } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import {
  NavigationError,
  provideRouter,
  Router,
  withNavigationErrorHandler,
} from '@angular/router';
import { SwUpdate } from '@angular/service-worker';
import { openPage, recoverMissingChunk } from './chunk-recovery';

describe('a page chunk removed by a deployment', () => {
  const missing = new TypeError('Failed to fetch dynamically imported module: chunk-old.js');
  const open = vi.fn();
  const checkForUpdate = vi.fn();
  const loadComponent = () => Promise.reject(missing);

  beforeEach(() => {
    sessionStorage.clear();
    vi.resetAllMocks();
    TestBed.configureTestingModule({
      providers: [
        provideRouter(
          [
            { path: '', pathMatch: 'full', loadComponent },
            { path: 'home', loadComponent },
            { path: 'receipts', loadComponent },
            { path: 'receipts/:id/review', loadComponent },
          ],
          withNavigationErrorHandler(recoverMissingChunk),
        ),
        { provide: APP_BASE_HREF, useValue: '/projects/kvitton/' },
        { provide: SwUpdate, useValue: { isEnabled: true, checkForUpdate } },
        { provide: openPage, useValue: open },
      ],
    });
  });

  afterEach(() => {
    vi.useRealTimers();
    sessionStorage.clear();
  });

  it.each(['/', '/home', '/receipts?status=NeedsReview', '/receipts/abc-123/review'])(
    'checks for a new shell and opens %s again under the deployment prefix once',
    async (url) => {
      const router = TestBed.inject(Router);
      checkForUpdate.mockResolvedValue(true);
      await expect(router.navigateByUrl(url)).rejects.toThrow('Failed to fetch');
      await vi.waitFor(() => expect(open).toHaveBeenCalledWith('/projects/kvitton' + url));
      await expect(router.navigateByUrl(url)).rejects.toThrow('Failed to fetch');
      expect(checkForUpdate).toHaveBeenCalledTimes(1);
      expect(open).toHaveBeenCalledTimes(1);
    },
  );

  it('opens the page even when the update check never answers', async () => {
    vi.useFakeTimers();
    checkForUpdate.mockReturnValue(new Promise(() => undefined));
    TestBed.runInInjectionContext(() =>
      recoverMissingChunk(new NavigationError(1, '/home', missing)),
    );
    await vi.advanceTimersByTimeAsync(9000);
    expect(open).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(2000);
    expect(open).toHaveBeenCalledExactlyOnceWith('/projects/kvitton/home');
  });

  it('leaves unrelated errors alone', () => {
    TestBed.runInInjectionContext(() =>
      recoverMissingChunk(new NavigationError(1, '/home', new Error('invalid data'))),
    );
    expect(checkForUpdate).not.toHaveBeenCalled();
  });
});
