import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { AuthSessionResponse } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { Admin } from './admin';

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

const adminSession: AuthSessionResponse = {
  accessToken: 'header.payload.signature',
  expiresAtUtc: '2026-09-02T10:15:00+00:00',
  userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
  email: 'chefen@example.com',
  roles: ['User', 'Admin'],
};

const unauthorized = { status: 401, statusText: 'Unauthorized' };

const dashboard = {
  generatedAtUtc: '2026-09-05T09:00:00Z',
  startedAtUtc: '2026-09-01T09:00:00Z',
  uptimeSeconds: 345_600,
  users: { total: 1, verified: 1, unverified: 0, lockedOut: 0, admins: 1 },
  receipts: { total: 0, byStatus: [] },
  quota: {
    periodKey: '2026-09',
    limitPages: 500,
    completedPages: 0,
    reservedPages: 0,
    remainingPages: 500,
    providerReportedExhausted: false,
    usersWithUsage: 0,
    usersAtCap: 0,
  },
  processing: { windowDays: 30, attempts: 0, succeeded: 0, failed: 0, failureRatePercent: null },
  dataQuality: { confirmedReceipts: 0, inconsistentTotals: 0, correctedReceipts: 0 },
  workers: [],
  dailyProcessing: [],
};

describe('the admin route', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter(routes), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function session(kind: 'admin' | 'user' | 'none'): void {
    TestBed.inject(AuthService).ensureSession().subscribe();

    const request = http.expectOne('/api/auth/refresh');

    if (kind === 'none') {
      request.flush(null, unauthorized);
    } else {
      request.flush(kind === 'admin' ? adminSession : { ...adminSession, roles: ['User'] });
    }
  }

  it('resolves /admin to the admin shell for an admin', async () => {
    session('admin');

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/admin');

    http.expectOne('/api/admin/dashboard').flush(dashboard);
    await harness.fixture.whenStable();

    expect(TestBed.inject(Router).url).toBe('/admin');
    expect(harness.routeDebugElement?.componentInstance).toBeInstanceOf(Admin);
    expect(
      (harness.fixture.nativeElement as HTMLElement).querySelector('app-admin'),
    ).not.toBeNull();
  });

  it('sends a signed-in user without the role home', async () => {
    session('user');

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/admin');

    flushHome(http);
    await harness.fixture.whenStable();

    expect(TestBed.inject(Router).url).toBe('/home');
  });

  it('sends an anonymous caller to the login form, remembering where they were going', async () => {
    session('none');

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/admin');

    expect(TestBed.inject(Router).url).toBe('/login?returnUrl=%2Fadmin');
  });
});
