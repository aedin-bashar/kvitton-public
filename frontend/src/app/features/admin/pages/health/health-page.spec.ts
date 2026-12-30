import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AdminHealth } from '../../data-access/admin-health';
import { HealthPage } from './health-page';

function health(over: Partial<AdminHealth> = {}): AdminHealth {
  return {
    generatedAtUtc: '2026-07-28T09:41:00Z',
    startedAtUtc: '2026-07-14T09:41:00Z',
    uptimeSeconds: 14 * 86400 + 6 * 3600,
    database: {
      totalBytes: 1_975_000_000,
      imageStorageBytes: 1_729_000_000,
      largestTables: [
        { tableName: 'ReceiptImages', bytes: 1_729_000_000 },
        { tableName: 'ReceiptItems', bytes: 148_000_000 },
      ],
    },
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
    migrations: {
      isCurrent: true,
      latestAppliedMigration: '20260714_AddWarranties',
      pendingMigrations: [],
    },
    analysisProvider: {
      provider: 'AzureDocumentIntelligence',
      azureEndpointConfigured: true,
      azureApiKeyConfigured: true,
    },
    ...over,
  };
}

describe('the admin system health view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render(value: AdminHealth): Promise<ComponentFixture<HealthPage>> {
    const fixture = TestBed.createComponent(HealthPage);
    fixture.detectChanges();
    http.expectOne('/api/admin/health').flush(value);
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<HealthPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('shows uptime, database size and the migration state', async () => {
    const fixture = await render(health());

    const body = text(fixture);
    expect(body).toContain('14 d 6 h');
    expect(body).toContain('1,84 GB');
    expect(body).toContain('Aktuell');
    expect(body).toContain('20260714_AddWarranties');
  });

  it('never shows the key itself — only whether one is configured', async () => {
    const fixture = await render(health());

    const body = text(fixture);
    expect(body).not.toMatch(/[0-9a-f]{32}/);
    expect(body).toContain('AzureDocumentIntelligence');
  });

  it('shows pending migrations when the schema is behind', async () => {
    const fixture = await render(
      health({
        migrations: {
          isCurrent: false,
          latestAppliedMigration: null,
          pendingMigrations: ['20260901_X'],
        },
      }),
    );

    expect(text(fixture)).toContain('Efter');
  });

  it('sends a test email and reports the outcome', async () => {
    const fixture = await render(health());

    const button = [...fixture.nativeElement.querySelectorAll('button')].find(
      (candidate: HTMLButtonElement) => candidate.textContent?.includes('Skicka testmejl'),
    ) as HTMLButtonElement;
    button.click();

    http.expectOne('/api/admin/email/test').flush({ sent: true, failureReason: null });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Testmejl skickat');
  });
});
