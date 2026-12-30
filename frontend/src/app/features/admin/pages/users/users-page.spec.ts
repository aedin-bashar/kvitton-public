import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AdminUserListPage, AdminUserSummary } from '../../data-access/admin-users';
import { UsersPage } from './users-page';

function user(over: Partial<AdminUserSummary> = {}): AdminUserSummary {
  return {
    id: 'u-1',
    email: 'anna.lindqvist@example.se',
    emailVerified: true,
    lockedOut: false,
    lockoutEndsAtUtc: null,
    roles: ['User'],
    createdAtUtc: '2026-04-04T00:00:00Z',
    pagesUsed: 25,
    effectiveCap: 25,
    receiptCount: 92,
    ...over,
  };
}

describe('the admin users directory view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render(page: AdminUserListPage): Promise<ComponentFixture<UsersPage>> {
    const fixture = TestBed.createComponent(UsersPage);
    fixture.detectChanges();
    http.expectOne((req) => req.url === '/api/admin/users').flush(page);
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<UsersPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('sorts by pages used by default, matching the mockup caption', async () => {
    const fixture = TestBed.createComponent(UsersPage);
    fixture.detectChanges();

    const req = http.expectOne((r) => r.url === '/api/admin/users');
    expect(req.request.params.get('sort')).toBe('pagesUsed');
    req.flush({ users: [user()], page: 1, pageSize: 25, totalCount: 1 });

    await fixture.whenStable();
    expect(text(fixture)).toContain('anna.lindqvist@example.se');
  });

  it('shows a full quota bar as a warning, and a link to the account detail', async () => {
    const fixture = await render({
      users: [user({ pagesUsed: 25, effectiveCap: 25 })],
      page: 1,
      pageSize: 25,
      totalCount: 1,
    });

    const cell = fixture.nativeElement.querySelector('td.text-warn') as HTMLElement;
    expect(cell.textContent?.trim()).toBe('25/25');

    const link = fixture.nativeElement.querySelector(
      'a[href="/admin/users/u-1"]',
    ) as HTMLAnchorElement;
    expect(link.textContent?.trim()).toBe('Öppna');
  });

  it('a locked account shows the locked chip over verified/unverified', async () => {
    const fixture = await render({
      users: [user({ lockedOut: true })],
      page: 1,
      pageSize: 25,
      totalCount: 1,
    });

    const chip = fixture.nativeElement.querySelector('.chip-failed') as HTMLElement;
    expect(chip.textContent?.trim()).toBe('Låst');
  });

  it('clicking a filter chip re-asks with that filter', async () => {
    const fixture = await render({ users: [], page: 1, pageSize: 25, totalCount: 0 });

    const lockedChip = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.trim() === 'Låsta',
    ) as HTMLButtonElement;
    lockedChip.click();

    http
      .expectOne((req) => req.url === '/api/admin/users' && req.params.get('locked') === 'true')
      .flush({ users: [], page: 1, pageSize: 25, totalCount: 0 });
  });
});
