import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AdminSettings } from '../../data-access/admin-settings';
import { SettingsPage } from './settings-page';

const settings: AdminSettings = {
  signupOpen: true,
  defaultUserMonthlyPages: 25,
  maintenanceBannerText: '',
};

describe('the admin app-settings view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render(): Promise<ComponentFixture<SettingsPage>> {
    const fixture = TestBed.createComponent(SettingsPage);
    fixture.detectChanges();
    http.expectOne('/api/admin/settings').flush(settings);
    http.expectOne('/api/admin/quota').flush({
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
      users: [],
      waitingQueue: [],
    });
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<SettingsPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('shows the locked global limit from the quota endpoint, not a stored setting', async () => {
    const fixture = await render();

    expect(text(fixture)).toContain('500');
  });

  it('toggling signup and saving sends all three fields in one PUT', async () => {
    const fixture = await render();

    const toggle = fixture.nativeElement.querySelector('[role="switch"]') as HTMLButtonElement;
    toggle.click();
    fixture.detectChanges();

    const save = [...fixture.nativeElement.querySelectorAll('button')].find(
      (candidate: HTMLButtonElement) => candidate.textContent?.trim() === 'Spara',
    ) as HTMLButtonElement;
    save.click();

    const req = http.expectOne('/api/admin/settings');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({
      signupOpen: false,
      defaultUserMonthlyPages: 25,
      maintenanceBannerText: '',
    });
    req.flush({ ...settings, signupOpen: false });

    await fixture.whenStable();
    fixture.detectChanges();
    expect(text(fixture)).toContain('Sparat');
  });

  it('sends a test email and reports the outcome', async () => {
    const fixture = await render();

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
