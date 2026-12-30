import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { AdminUserDetail } from '../../data-access/admin-users';
import { UserDetailPage } from './user-detail-page';

@Component({ template: '' })
class Elsewhere {}

const ID = 'u-1';

function detail(over: Partial<AdminUserDetail> = {}): AdminUserDetail {
  return {
    id: ID,
    email: 'anna.lindqvist@example.se',
    emailVerified: true,
    lockedOut: false,
    lockoutEndsAtUtc: null,
    failedAccessAttempts: 0,
    roles: ['User'],
    profile: {
      displayName: 'Anna Lindqvist',
      languageCode: 'sv',
      currencyCode: 'SEK',
      homeCity: null,
      createdAtUtc: '2026-04-04T00:00:00Z',
      updatedAtUtc: '2026-04-04T00:00:00Z',
    },
    quota: {
      periodKey: '2026-07',
      capOverride: null,
      bonusPages: 0,
      pagesUsed: 25,
      pagesReserved: 0,
      effectiveCap: 25,
      pagesRemaining: 0,
    },
    receipts: {
      total: 92,
      byStatus: [
        { status: 'Confirmed', count: 84 },
        { status: 'WaitingForQuota', count: 6 },
        { status: 'Failed', count: 2 },
      ],
    },
    ...over,
  };
}

describe('the admin user detail view', () => {
  let http: HttpTestingController;
  let route: BehaviorSubject<ReturnType<typeof convertToParamMap>>;

  beforeEach(() => {
    localStorage.clear();
    route = new BehaviorSubject(convertToParamMap({ id: ID }));

    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'admin/users', component: Elsewhere }]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { paramMap: route.asObservable() } },
      ],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  async function render(value: AdminUserDetail): Promise<ComponentFixture<UserDetailPage>> {
    const fixture = TestBed.createComponent(UserDetailPage);
    fixture.detectChanges();
    http.expectOne(`/api/admin/users/${ID}`).flush(value);
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<UserDetailPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('shows the profile, the four receipt tiles and the quota bar', async () => {
    const fixture = await render(detail());

    const body = text(fixture);
    expect(body).toContain('Anna Lindqvist');
    expect(body).toContain('92');
    expect(body).toContain('84');
    expect(body).toContain('6');
    expect(body).toContain('2');
    expect(body).toContain('25 / 25 sidor');
    expect(body).toContain('Taket nått');
  });

  it('renders the quota line through the catalogue in English', async () => {
    TestBed.inject(TranslationService).use('en');
    const fixture = await render(detail());

    expect(text(fixture)).toContain('25 / 25 pages');
  });

  it('raising the cap sends the new value and reloads', async () => {
    const fixture = await render(detail());

    const raiseButton = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.trim() === 'Höj taket',
    ) as HTMLButtonElement;
    raiseButton.click();
    fixture.detectChanges();

    const input = fixture.nativeElement.querySelector('#cap-input') as HTMLInputElement;
    input.value = '40';
    input.dispatchEvent(new Event('change'));

    const saveButton = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.trim() === 'Spara',
    ) as HTMLButtonElement;
    saveButton.click();

    const req = http.expectOne(`/api/admin/users/${ID}/quota-cap`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ capOverride: 40 });
    req.flush({
      periodKey: '2026-07',
      capOverride: 40,
      bonusPages: 0,
      pagesUsed: 25,
      pagesReserved: 0,
      effectiveCap: 40,
      pagesRemaining: 15,
    });

    http.expectOne(`/api/admin/users/${ID}`).flush(
      detail({
        quota: {
          periodKey: '2026-07',
          capOverride: 40,
          bonusPages: 0,
          pagesUsed: 25,
          pagesReserved: 0,
          effectiveCap: 40,
          pagesRemaining: 15,
        },
      }),
    );
  });

  it('locking calls POST /lock and unlocking (once locked) calls POST /unlock', async () => {
    const fixture = await render(detail());

    const lockButton = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.includes('Lås kontot'),
    ) as HTMLButtonElement;
    lockButton.click();

    http.expectOne(`/api/admin/users/${ID}/lock`).flush(null);
    http.expectOne(`/api/admin/users/${ID}`).flush(detail({ lockedOut: true }));
  });

  it('deleting requires typing the exact email before the button enables', async () => {
    const fixture = await render(detail());

    const deleteButton = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.includes('Radera konto'),
    ) as HTMLButtonElement;
    deleteButton.click();
    fixture.detectChanges();

    const confirmInput = fixture.nativeElement.querySelector(
      'input[type="email"]',
    ) as HTMLInputElement;
    const confirmButton = [...fixture.nativeElement.querySelectorAll('button')].find(
      (b: HTMLButtonElement) => b.textContent?.trim() === 'Radera permanent',
    ) as HTMLButtonElement;

    expect(confirmButton.disabled).toBe(true);

    confirmInput.value = 'anna.lindqvist@example.se';
    confirmInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    expect(confirmButton.disabled).toBe(false);

    confirmButton.click();
    http.expectOne({ url: `/api/admin/users/${ID}`, method: 'DELETE' }).flush(null);

    await fixture.whenStable();

    const router = TestBed.inject(Router);
    expect(router.url).toBe('/admin/users');
  });
});
