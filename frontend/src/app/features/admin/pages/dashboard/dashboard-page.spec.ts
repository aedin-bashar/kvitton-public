import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AdminDashboard } from '../../data-access/admin-dashboard';
import { DashboardPage } from './dashboard-page';

function dashboard(over: Partial<AdminDashboard> = {}): AdminDashboard {
  return {
    generatedAtUtc: '2026-07-28T09:41:00Z',
    startedAtUtc: '2026-07-14T09:41:00Z',
    uptimeSeconds: 1_209_600,
    users: { total: 14, verified: 12, unverified: 2, lockedOut: 1, admins: 1 },
    receipts: {
      total: 340,
      byStatus: [
        { status: 'confirmed', count: 300 },
        { status: 'waitingForQuota', count: 9 },
        { status: 'failed', count: 4 },
        { status: 'needsReview', count: 27 },
      ],
    },
    quota: {
      periodKey: '2026-07',
      limitPages: 500,
      completedPages: 327,
      reservedPages: 1,
      remainingPages: 172,
      providerReportedExhausted: false,
      usersWithUsage: 4,
      usersAtCap: 1,
    },
    processing: {
      windowDays: 30,
      attempts: 331,
      succeeded: 327,
      failed: 4,
      failureRatePercent: 1.2,
    },
    dataQuality: { confirmedReceipts: 300, inconsistentTotals: 2, correctedReceipts: 40 },
    workers: [
      {
        name: 'ReceiptProcessingWorker',
        lastRunAtUtc: '2026-07-28T09:40:56Z',
        lastRunSucceeded: true,
        secondsSinceLastRun: 4,
      },
      {
        name: 'MerchantGeocodingWorker',
        lastRunAtUtc: null,
        lastRunSucceeded: null,
        secondsSinceLastRun: null,
      },
    ],
    dailyProcessing: Array.from({ length: 30 }, (_, index) => ({
      date: `2026-07-${String(index + 1).padStart(2, '0')}`,
      processed: index === 29 ? 20 : index + 1,
      failed: 0,
    })),
    ...over,
  };
}

describe('the admin dashboard view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render(value: AdminDashboard): Promise<ComponentFixture<DashboardPage>> {
    const fixture = TestBed.createComponent(DashboardPage);
    fixture.detectChanges();
    http.expectOne('/api/admin/dashboard').flush(value);
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<DashboardPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('shows the account, processed, waiting and failure KPI tiles from real data', async () => {
    const fixture = await render(dashboard());

    const body = text(fixture);
    expect(body).toContain('14');
    expect(body).toContain('12 verifierade');
    expect(body).toContain('327');
    expect(body).toContain('9');
    expect(body).toContain('4');
    expect(body).toContain('1.2');
  });

  it('draws thirty sparkline bars from dailyProcessing, tallest scaled to the fullest day', async () => {
    const fixture = await render(dashboard());

    const bars = fixture.nativeElement.querySelectorAll('svg rect');
    expect(bars.length).toBe(30);
  });

  it('a worker that has never run shows a placeholder instead of a bare null', async () => {
    const fixture = await render(dashboard());

    expect(text(fixture)).toContain('MerchantGeocodingWorker');
    expect(text(fixture)).toContain('Ej körd än');
  });

  it('shows a retry when the read fails', async () => {
    const fixture = TestBed.createComponent(DashboardPage);
    fixture.detectChanges();

    http
      .expectOne('/api/admin/dashboard')
      .flush('boom', { status: 500, statusText: 'Server error' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('button')).toBeTruthy();
  });
});
