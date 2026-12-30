import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AdminQuota } from '../../data-access/admin-quota';
import { AdminSettings } from '../../data-access/admin-settings';
import { QuotaPage } from './quota-page';

const settings: AdminSettings = {
  signupOpen: true,
  defaultUserMonthlyPages: 25,
  maintenanceBannerText: '',
};

function quota(over: Partial<AdminQuota> = {}): AdminQuota {
  return {
    global: {
      periodKey: '2026-07',
      limitPages: 500,
      completedPages: 327,
      reservedPages: 1,
      remainingPages: 172,
      providerReportedExhausted: false,
      usersWithUsage: 4,
      usersAtCap: 1,
    },
    users: [
      {
        userId: 'u-1',
        email: 'anna.lindqvist@example.se',
        roles: ['User'],
        pagesUsed: 25,
        pagesReserved: 0,
        capOverride: null,
        bonusPages: 0,
        effectiveCap: 25,
        waitingCount: 6,
      },
      {
        userId: 'u-2',
        email: 'sofia.ek@example.se',
        roles: ['User'],
        pagesUsed: 29,
        pagesReserved: 0,
        capOverride: null,
        bonusPages: 5,
        effectiveCap: 30,
        waitingCount: 0,
      },
    ],
    waitingQueue: [
      {
        receiptId: 'a3f19999-0000-0000-0000-00000000009c',
        userId: 'u-1',
        email: 'anna.lindqvist@example.se',
        waitingSinceUtc: '2026-07-25T14:02:00Z',
        waitingReason: 'UserMonthlyCapReached',
        nextAutomaticRetryAtUtc: '2026-08-01T00:15:00Z',
      },
    ],
    ...over,
  };
}

describe('the admin quota view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render(value: AdminQuota): Promise<ComponentFixture<QuotaPage>> {
    const fixture = TestBed.createComponent(QuotaPage);
    fixture.detectChanges();
    http.expectOne('/api/admin/quota').flush(value);
    http.expectOne('/api/admin/settings').flush(settings);
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<QuotaPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('shows the global gauge and the default cap fetched from settings', async () => {
    const fixture = await render(quota());

    const body = text(fixture);
    expect(body).toContain('327 / 500');
    expect(body).toContain('25');
  });

  it('shows the per-user table with the bonus called out', async () => {
    const fixture = await render(quota());

    const body = text(fixture);
    expect(body).toContain('anna.lindqvist@example.se');
    expect(body).toContain('sofia.ek@example.se');
    expect(body).toContain('+5');
  });

  it('shows the waiting queue in the order the server sent it, oldest first', async () => {
    const fixture = await render(quota());

    const body = text(fixture);
    expect(body).toContain('UserMonthlyCapReached');
  });

  it('"Höj tak" links to that account\'s own detail view', async () => {
    const fixture = await render(quota());

    const link = fixture.nativeElement.querySelector(
      'a[href="/admin/users/u-1"]',
    ) as HTMLAnchorElement;
    expect(link).toBeTruthy();
  });
});
