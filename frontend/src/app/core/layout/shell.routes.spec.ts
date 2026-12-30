import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { AuthSessionResponse } from '../auth/auth.models';
import { AuthService } from '../auth/auth.service';
import { HOME_ROUTE, LOGIN_ROUTE } from '../auth/auth.paths';
import { Capture } from '../../features/capture/pages/capture/capture';
import { CaptureQueue } from '../../features/capture/capture-queue';
import { ImagePreparer } from '../../features/capture/image-preparer';
import { PreparedImage } from '../../features/capture/image-preparation';
import { Login } from '../../features/auth/pages/login/login';
import { AppShell } from './app-shell';
import { NAV_SECTIONS } from './nav-sections';

function flushHome(http: HttpTestingController): void {
  for (const request of http.match(() => true)) {
    const url = request.request.url;
    request.flush(
      url === '/api/returns/open'
        ? []
        : url === '/api/receipts'
          ? { items: [], page: 1, pageSize: 6, totalCount: 0 }
          : { from: '2026-08-01', totalSpent: 0, receiptCount: 0, currencyCode: 'SEK' },
    );
  }
}

const sessionResponse: AuthSessionResponse = {
  accessToken: 'header.payload.signature',
  expiresAtUtc: '2026-08-01T10:15:00+00:00',
  userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
  email: 'user@example.com',
  roles: ['User'],
};

const unauthorized = { status: 401, statusText: 'Unauthorized' };

const unhashed: PreparedImage = {
  blob: new Blob([new Uint8Array(8)]),
  sha256: null,
  width: null,
  height: null,
  reEncoded: false,
};

describe('the authenticated routes', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.setItem('kvitton.insights.month', 'current');
    URL.createObjectURL = () => 'blob:kvitton/shot';
    URL.revokeObjectURL = () => undefined;

    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ImagePreparer, useValue: { prepare: async () => unhashed } },
      ],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function session(signedIn: boolean): void {
    TestBed.inject(AuthService).ensureSession().subscribe();

    const request = http.expectOne('/api/auth/refresh');

    if (signedIn) {
      request.flush(sessionResponse);
    } else {
      request.flush(null, unauthorized);
    }
  }

  it('shows the shell at the route the guards have been redirecting to', async () => {
    session(true);

    const harness = await RouterTestingHarness.create();

    expect(HOME_ROUTE).toBe('/home');
    await harness.navigateByUrl(HOME_ROUTE);

    flushHome(http);
    await harness.fixture.whenStable();

    const host = harness.fixture.nativeElement as HTMLElement;

    expect(harness.routeDebugElement?.componentInstance).toBeInstanceOf(AppShell);
    expect(host.querySelector('app-shell app-bottom-nav')).not.toBeNull();
    expect(host.querySelector('app-shell app-side-nav')).not.toBeNull();
    expect(host.querySelector('app-shell #main-content app-home')).not.toBeNull();
  });

  it('offers logout after the bell in the desktop header and returns to login', async () => {
    session(true);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(HOME_ROUTE);
    flushHome(http);
    await harness.fixture.whenStable();

    const host = harness.fixture.nativeElement as HTMLElement;
    const logout = host.querySelector<HTMLButtonElement>('header button[appLogout]')!;
    expect(logout.classList.contains('hidden')).toBe(true);
    expect(logout.classList.contains('md:flex')).toBe(true);
    expect(logout.textContent).toMatch(/Logga ut|Log out/);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    logout.click();
    harness.detectChanges();
    expect(logout.disabled).toBe(true);
    logout.click();
    http.expectOne('/api/auth/logout').flush(null, { status: 204, statusText: 'No Content' });
    expect(navigate).toHaveBeenCalledWith(LOGIN_ROUTE);
  });

  const rendered: Readonly<Record<string, string>> = {
    '/capture': 'app-capture',
    '/receipts': 'app-receipt-list',
    [HOME_ROUTE]: 'app-home',
    '/more': 'app-more',
    '/insights': 'app-insights-hub-page',
    '/map': 'app-map-page',
  };

  const INSIGHTS_HUB_READS: Readonly<Record<string, object>> = {
    '/api/insights/summary': {
      from: '2026-08-01',
      to: '2026-08-31',
      currencyCode: 'SEK',
      totalSpent: 4280,
      receiptCount: 32,
      averageReceipt: 134,
      largestReceipt: 1299,
      previousFrom: '2026-07-01',
      previousTotalSpent: 3821,
      changePercentage: 12,
    },
    '/api/insights/forecast': { projectedTotal: 5100, currencyCode: 'SEK' },
    '/api/insights/by-category': { categories: [] },
    '/api/insights/by-merchant': { merchantCount: 18 },
    '/api/insights/items/top': { items: [] },
    '/api/insights/trips': { homeAvailability: 'available', trips: [] },
    '/api/insights/vat': { from: '2026-08-01', totalVat: 612, currencyCode: 'SEK' },
  };

  for (const section of NAV_SECTIONS) {
    it(`resolves ${section.route}, which the navigation offers`, async () => {
      session(true);

      const harness = await RouterTestingHarness.create();
      await harness.navigateByUrl(section.route);

      if (section.route === HOME_ROUTE) {
        flushHome(http);
      }

      if (section.route === '/receipts') {
        for (const request of http.match((request) => request.url === '/api/receipts')) {
          request.flush({ items: [], page: 1, pageSize: 25, totalCount: 0 });
        }
      }

      if (section.route === '/more') {
        http.expectOne('/api/me/profile').flush({
          displayName: null,
          emailVerified: false,
          languageCode: 'sv',
          currencyCode: 'SEK',
          homeCity: null,
        });
      }

      if (section.route === '/insights') {
        for (const [url, body] of Object.entries(INSIGHTS_HUB_READS)) {
          http.expectOne((request) => request.url === url).flush(body);
        }
      }

      if (section.route === '/map') {
        for (const [url, body] of Object.entries(INSIGHTS_REPORTS['/insights/map'].reads)) {
          http.expectOne((request) => request.url === url).flush(body);
        }
      }

      const host = harness.fixture.nativeElement as HTMLElement;

      expect(TestBed.inject(Router).url).toBe(section.route);
      expect(host.querySelector(rendered[section.route])).not.toBeNull();
      expect(host.querySelector('app-shell main > header a[href$="/search"]')).toBeNull();
      if (section.route === '/receipts') {
        expect(host.querySelector('app-receipt-list input[type="search"]')).not.toBeNull();
      }
    });
  }

  it('renders /capture outside the shell', async () => {
    session(true);

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/capture');

    const host = harness.fixture.nativeElement as HTMLElement;

    expect(harness.routeDebugElement?.componentInstance).toBeInstanceOf(Capture);
    expect(host.querySelector('app-shell')).toBeNull();
    expect(host.querySelector('.bottom-nav')).toBeNull();
  });

  it('renders /receipts/:id inside the shell', async () => {
    session(true);

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/receipts/9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33');

    http.expectOne('/api/receipts/9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33').flush({
      id: '9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33',
      status: 'Queued',
      waitingReason: null,
      failureReason: null,
      waitingSinceUtc: null,
      nextAutomaticRetryAtUtc: null,
      uploadedAtUtc: '2026-07-27T15:42:00+00:00',
      updatedAtUtc: '2026-07-27T15:43:00+00:00',
      confirmedAtUtc: null,
    });

    await harness.fixture.whenStable();

    http
      .expectOne('/api/receipts/9f8c1a52-6d3b-4b0e-9a41-2c7f5d0e1b33/image')
      .flush(null, { status: 404, statusText: 'Not Found' });

    await harness.fixture.whenStable();

    const host = harness.fixture.nativeElement as HTMLElement;

    expect(host.querySelector('app-shell #main-content app-receipt-detail')).not.toBeNull();
    expect(host.querySelector('app-bottom-nav')).not.toBeNull();
  });

  const INSIGHTS_REPORTS: Readonly<
    Record<string, { component: string; reads: Readonly<Record<string, object>> }>
  > = {
    '/insights/spending': {
      component: 'app-spending-page',
      reads: {
        '/api/insights/spending-trend': {
          granularity: 'month',
          from: '2026-08-01',
          to: '2026-08-31',
          currencyCode: 'SEK',
          points: [],
        },
        '/api/insights/calendar': {
          year: 2026,
          month: 8,
          from: '2026-08-01',
          to: '2026-08-31',
          currencyCode: 'SEK',
          days: [],
          mostCommonWeekday: null,
          mostCommonHour: null,
          receiptsWithoutTime: 0,
          daysWithoutPurchase: 0,
        },
      },
    },
    '/insights/categories': {
      component: 'app-categories-page',
      reads: {
        '/api/insights/by-category': {
          from: '2026-08-01',
          to: '2026-08-31',
          previousFrom: '2026-07-01',
          previousTo: '2026-07-31',
          currencyCode: 'SEK',
          totalSpent: 0,
          receiptCount: 0,
          receiptsWithoutTotal: 0,
          categories: [],
        },
      },
    },
    '/insights/merchants': {
      component: 'app-merchants-page',
      reads: {
        '/api/insights/by-merchant': {
          from: '2026-08-01',
          to: '2026-08-31',
          currencyCode: 'SEK',
          totalSpent: 0,
          receiptCount: 0,
          receiptsWithoutTotal: 0,
          receiptsWithoutMerchant: 0,
          merchantCount: 0,
          merchants: [],
          newMerchants: [],
          newMerchantCount: 0,
        },
      },
    },
    '/insights/items': {
      component: 'app-items-page',
      reads: {
        '/api/insights/items/top': {
          from: '2026-08-01',
          to: '2026-08-31',
          currencyCode: 'SEK',
          itemCount: 0,
          linesCounted: 0,
          linesWithoutTotal: 0,
          linesWithoutKey: 0,
          receiptsWithItems: 0,
          averageItemsPerReceipt: null,
          averageItemPrice: null,
          items: [],
        },
      },
    },
    '/insights/vat': {
      component: 'app-vat-page',
      reads: {
        '/api/insights/vat': {
          from: '2026-08-01',
          to: '2026-08-31',
          businessOnly: false,
          currencyCode: 'SEK',
          totalVat: 612.4,
          tipTotal: 0,
          receiptCount: 9,
          receiptsWithVat: 7,
          receiptsWithBreakdown: 6,
          receiptsWithVatButNoBreakdown: 1,
          unbrokenTaxTotal: 12,
          rates: [],
        },
      },
    },
    '/insights/map': {
      component: 'app-map-page',
      reads: {
        '/api/insights/places': {
          currencyCode: 'SEK',
          totalSpent: 0,
          receiptCount: 0,
          receiptsWithoutMerchant: 0,
          receiptsWithoutCoordinates: 0,
          receiptsWithoutCity: 0,
          merchantCount: 0,
          mappedMerchantCount: 0,
          pins: [],
          cities: [],
          homeAvailability: 'notSet',
          unlocatedHomeCity: null,
          distanceFromHome: [],
        },
        '/api/insights/trips': { homeAvailability: 'notSet', unlocatedHomeCity: null, trips: [] },
      },
    },
  };

  for (const [route, { component, reads }] of Object.entries(INSIGHTS_REPORTS)) {
    it(`resolves ${route} as a real view inside the shell`, async () => {
      session(true);

      const harness = await RouterTestingHarness.create();
      await harness.navigateByUrl(route);

      for (const [url, body] of Object.entries(reads)) {
        http.expectOne((request) => request.url === url).flush(body);
      }

      await harness.fixture.whenStable();

      const host = harness.fixture.nativeElement as HTMLElement;

      expect(host.querySelector(`app-shell #main-content ${component}`)).not.toBeNull();
      expect(host.querySelector('app-bottom-nav')).not.toBeNull();
    });
  }

  it('resolves /search as a real view inside the shell', async () => {
    session(true);

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/search');

    const host = harness.fixture.nativeElement as HTMLElement;

    expect(TestBed.inject(Router).url).toBe('/search');
    expect(host.querySelector('app-shell #main-content app-search-page')).not.toBeNull();
    expect(host.querySelector('app-bottom-nav')).not.toBeNull();
  });

  it('redirects old budget bookmarks home without fetching budgets', async () => {
    session(true);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/budgets');
    http.expectNone('/api/budgets');
    flushHome(http);
    expect(TestBed.inject(Router).url).toBe('/home');
    expect(harness.fixture.nativeElement.querySelector('a[href="/budgets"]')).toBeNull();
  });

  it('resolves /warranties as a real view inside the shell', async () => {
    session(true);

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/warranties');

    http.expectOne('/api/warranties').flush([]);
    http.expectOne('/api/returns/open').flush([]);

    await harness.fixture.whenStable();

    const host = harness.fixture.nativeElement as HTMLElement;

    expect(TestBed.inject(Router).url).toBe('/warranties');
    expect(host.querySelector('app-shell #main-content app-warranties-page')).not.toBeNull();
    expect(host.querySelector('app-bottom-nav')).not.toBeNull();
  });

  it('resolves /export as a real view inside the shell', async () => {
    session(true);

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/export');

    const host = harness.fixture.nativeElement as HTMLElement;

    expect(TestBed.inject(Router).url).toBe('/export');
    expect(host.querySelector('app-shell #main-content app-export-page')).not.toBeNull();
    expect(host.querySelector('app-bottom-nav')).not.toBeNull();
  });

  it('resolves /settings/data as a real view inside the shell', async () => {
    session(true);

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/settings/data');

    const host = harness.fixture.nativeElement as HTMLElement;

    expect(TestBed.inject(Router).url).toBe('/settings/data');
    expect(host.querySelector('app-shell #main-content app-data-settings')).not.toBeNull();
    expect(host.querySelector('app-bottom-nav')).not.toBeNull();
  });

  it('sends a caller with no session to the login form, remembering where they were going', async () => {
    session(false);

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/receipts');

    expect(TestBed.inject(Router).url).toBe('/login?returnUrl=%2Freceipts');
  });

  it('still reaches the public routes past the shell', async () => {
    const harness = await RouterTestingHarness.create();

    expect(await harness.navigateByUrl(LOGIN_ROUTE, Login)).toBeInstanceOf(Login);
  });

  it('does not load the authenticated chunk to render the login form', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(LOGIN_ROUTE);

    expect(harness.fixture.nativeElement.querySelector('app-shell')).toBeNull();
    expect(harness.fixture.nativeElement.querySelector('app-bottom-nav')).toBeNull();
  });
});

describe('the shell component', () => {
  it('gives the skip link a target that exists', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });

    const fixture = TestBed.createComponent(AppShell);
    await fixture.whenStable();

    const host = fixture.nativeElement as HTMLElement;
    const skip = host.querySelector<HTMLAnchorElement>('.skip-link');

    expect(skip?.getAttribute('href')).toBe('#main-content');
    expect(skip?.textContent?.trim()).toBe('Hoppa till innehållet');
    expect(host.querySelector('#main-content')).not.toBeNull();
  });

  it('carries both navigations, each hidden at the other one’s size', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });

    const fixture = TestBed.createComponent(AppShell);
    await fixture.whenStable();

    const host = fixture.nativeElement as HTMLElement;

    expect(host.querySelector('app-bottom-nav')?.classList.contains('md:hidden')).toBe(true);
    expect(host.querySelector('app-side-nav')?.classList.contains('hidden')).toBe(true);
    expect(host.querySelector('app-side-nav')?.classList.contains('md:block')).toBe(true);
  });

  it('reserves the height of the bottom bar under the content', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });

    const fixture = TestBed.createComponent(AppShell);
    await fixture.whenStable();

    const main = (fixture.nativeElement as HTMLElement).querySelector('#main-content');

    expect(main?.className).toContain('pb-[calc(76px+env(safe-area-inset-bottom))]');
    expect(main?.className).toContain('md:pb-0');
  });
});
