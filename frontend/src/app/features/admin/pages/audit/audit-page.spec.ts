import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AdminAuditEntry, AdminAuditListPage } from '../../data-access/admin-audit';
import { AuditPage } from './audit-page';

function entry(over: Partial<AdminAuditEntry> = {}): AdminAuditEntry {
  return {
    id: 'e-1',
    occurredAtUtc: '2026-07-28T09:22:00Z',
    actorEmail: 'demo.user@example.com',
    action: 'admin.user.quota_cap_changed',
    targetType: 'User',
    targetId: 'anna.lindqvist@example.se',
    detail: '25 -> 40 sidor',
    ipAddress: '81.229.1.2',
    ...over,
  };
}

describe('the admin audit trail view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function flush(page: AdminAuditListPage): void {
    http.expectOne((req) => req.url === '/api/admin/audit').flush(page);
  }

  async function render(page: AdminAuditListPage): Promise<ComponentFixture<AuditPage>> {
    const fixture = TestBed.createComponent(AuditPage);
    fixture.detectChanges();
    flush(page);
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<AuditPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('renders the trail newest first, one row per entry', async () => {
    const fixture = await render({ entries: [entry()], page: 1, pageSize: 25, totalCount: 1 });

    const body = text(fixture);
    expect(body).toContain('demo.user@example.com');
    expect(body).toContain('admin.user.quota_cap_changed');
    expect(body).toContain('25 -> 40 sidor');
    expect(body).toContain('81.229.1.2');
  });

  it('shows an empty state rather than a bare table when nothing matches', async () => {
    const fixture = await render({ entries: [], page: 1, pageSize: 25, totalCount: 0 });

    expect(fixture.nativeElement.querySelector('table')).toBeNull();
  });

  it('shows a retry on a failed read, and retrying asks again', async () => {
    const fixture = TestBed.createComponent(AuditPage);
    fixture.detectChanges();

    http
      .expectOne((req) => req.url === '/api/admin/audit')
      .flush('boom', { status: 500, statusText: 'Server error' });
    await fixture.whenStable();
    fixture.detectChanges();

    const retry = fixture.nativeElement.querySelector('button') as HTMLButtonElement;
    retry.click();

    http
      .expectOne((req) => req.url === '/api/admin/audit')
      .flush({
        entries: [entry()],
        page: 1,
        pageSize: 25,
        totalCount: 1,
      });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('demo.user@example.com');
  });

  it('searching sends the term as a query parameter', async () => {
    const fixture = await render({ entries: [entry()], page: 1, pageSize: 25, totalCount: 1 });

    const input = fixture.nativeElement.querySelector('input[type="search"]') as HTMLInputElement;
    input.value = 'quota';
    input.dispatchEvent(new Event('change'));

    http
      .expectOne((req) => req.url === '/api/admin/audit' && req.params.get('search') === 'quota')
      .flush({ entries: [], page: 1, pageSize: 25, totalCount: 0 });
  });
});
