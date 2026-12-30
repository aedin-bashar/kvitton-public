import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { vi } from 'vitest';
import { AuthSession } from '../../../../core/auth/auth.models';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { SecuritySettings } from './security-settings';

function host(fixture: ComponentFixture<SecuritySettings>): HTMLElement {
  return fixture.nativeElement as HTMLElement;
}

function button(fixture: ComponentFixture<SecuritySettings>, contains: string): HTMLButtonElement {
  const found = Array.from(host(fixture).querySelectorAll<HTMLButtonElement>('button')).find((b) =>
    b.textContent?.includes(contains),
  );
  expect(found).toBeDefined();
  return found as HTMLButtonElement;
}

const thisDevice: AuthSession = {
  id: 'sess-current',
  deviceLabel: 'iPhone 15 · Safari',
  ipAddress: '203.0.113.9',
  lastActiveAtUtc: '2026-08-28T09:12:00+00:00',
  expiresAtUtc: '2026-09-27T09:12:00+00:00',
  isCurrent: true,
};

const otherDevice: AuthSession = {
  id: 'sess-other',
  deviceLabel: 'Windows · Chrome',
  ipAddress: '198.51.100.4',
  lastActiveAtUtc: '2026-08-27T21:14:00+00:00',
  expiresAtUtc: '2026-09-26T21:14:00+00:00',
  isCurrent: false,
};

describe('the /settings/security view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();

    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
    TestBed.inject(TranslationService);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  async function render(
    sessions: readonly AuthSession[] = [thisDevice, otherDevice],
  ): Promise<ComponentFixture<SecuritySettings>> {
    const fixture = TestBed.createComponent(SecuritySettings);
    await fixture.whenStable();

    http.expectOne('/api/auth/security').flush({ passwordChangedAtUtc: null });
    http.expectOne('/api/auth/sessions').flush(sessions);
    await fixture.whenStable();

    return fixture;
  }

  it('lists the active devices, marks the current one, and shows no IP address', async () => {
    const fixture = await render();
    const text = host(fixture).textContent ?? '';

    expect(text).toContain('Aktiva enheter');
    expect(text).toMatch(/Aktiva enheter\s*\(2\)/);
    expect(text).toContain('iPhone 15 · Safari');
    expect(text).toContain('Den här enheten');
    expect(text).toContain('Windows · Chrome');

    expect(text).not.toContain('203.0.113.9');
    expect(text).not.toContain('198.51.100.4');
  });

  it('offers "Logga ut alla" only when there is more than one session', async () => {
    const fixture = await render([thisDevice]);
    expect(host(fixture).textContent).not.toContain('Logga ut alla');
  });

  it('opens the change-password form in place and posts the change', async () => {
    const fixture = await render();

    button(fixture, 'Byt lösenord').click();
    await fixture.whenStable();

    expect(host(fixture).querySelector('#current-password')).not.toBeNull();
    expect(host(fixture).querySelector('#new-password')).not.toBeNull();

    setInput(fixture, '#current-password', 'Str0ngPassword');
    setInput(fixture, '#new-password', 'N1ttonHundraTjugo'); // gitleaks:allow -- mock HTTP test value
    setInput(fixture, '#repeat-password', 'N1ttonHundraTjugo'); // gitleaks:allow -- mock HTTP test value
    await fixture.whenStable();

    button(fixture, 'Spara lösenord').click();
    await fixture.whenStable();

    const change = http.expectOne('/api/auth/change-password');
    expect(change.request.method).toBe('POST');
    expect(change.request.body).toEqual({
      currentPassword: 'Str0ngPassword',
      newPassword: 'N1ttonHundraTjugo', // gitleaks:allow -- mock HTTP test value
    });
    change.flush(null);
    http.expectOne('/api/auth/security').flush({ passwordChangedAtUtc: null });
    await fixture.whenStable();

    http.expectOne('/api/auth/sessions').flush([thisDevice]);
    await fixture.whenStable();

    expect(host(fixture).textContent).toContain('Lösenordet är ändrat');
  });

  it('marks the current-password field when the server rejects it', async () => {
    const fixture = await render();

    button(fixture, 'Byt lösenord').click();
    await fixture.whenStable();

    setInput(fixture, '#current-password', 'Wr0ngPassword');
    setInput(fixture, '#new-password', 'N1ttonHundraTjugo'); // gitleaks:allow -- mock HTTP test value
    setInput(fixture, '#repeat-password', 'N1ttonHundraTjugo'); // gitleaks:allow -- mock HTTP test value
    await fixture.whenStable();

    button(fixture, 'Spara lösenord').click();
    await fixture.whenStable();

    http
      .expectOne('/api/auth/change-password')
      .flush(
        { errorCode: 'validation.failed', errors: { currentPassword: ['x'] } },
        { status: 400, statusText: 'Bad Request' },
      );
    await fixture.whenStable();

    expect(
      host(fixture).querySelector('#current-password')?.closest('.field-invalid'),
    ).not.toBeNull();
    expect(host(fixture).textContent).toContain('Fel nuvarande lösenord');
  });

  it('marks the new-password field when the policy rejects it', async () => {
    const fixture = await render();

    button(fixture, 'Byt lösenord').click();
    await fixture.whenStable();

    setInput(fixture, '#current-password', 'Str0ngPassword');
    setInput(fixture, '#new-password', 'ValidPass123');
    setInput(fixture, '#repeat-password', 'ValidPass123');
    await fixture.whenStable();

    button(fixture, 'Spara lösenord').click();
    await fixture.whenStable();

    http
      .expectOne('/api/auth/change-password')
      .flush(
        { errorCode: 'validation.failed', errors: { newPassword: ['too short'] } },
        { status: 400, statusText: 'Bad Request' },
      );
    await fixture.whenStable();

    expect(host(fixture).querySelector('#new-password')?.closest('.field-invalid')).not.toBeNull();
  });

  it('revokes one device and re-reads the list', async () => {
    const fixture = await render();

    host(fixture).querySelector<HTMLButtonElement>('button.text-danger')!.click();
    await fixture.whenStable();

    const revoke = http.expectOne('/api/auth/sessions/sess-other');
    expect(revoke.request.method).toBe('DELETE');
    revoke.flush(null);
    await fixture.whenStable();

    http.expectOne('/api/auth/sessions').flush([thisDevice]);
    await fixture.whenStable();

    expect(host(fixture).textContent).not.toContain('Windows · Chrome');
  });

  it('confirms before logging out everywhere, then leaves for the login form', async () => {
    const fixture = await render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);

    button(fixture, 'Logga ut alla').click();
    await fixture.whenStable();

    expect(host(fixture).querySelector('[role="alertdialog"]')?.textContent).toContain(
      'även den här',
    );

    const dialog = host(fixture).querySelector('[role="alertdialog"]')!;
    const confirm = Array.from(dialog.querySelectorAll<HTMLButtonElement>('button')).find((b) =>
      b.textContent?.includes('Logga ut alla'),
    )!;
    confirm.click();
    await fixture.whenStable();

    http.expectOne('/api/auth/logout-all').flush(null);
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith('/login');
  });

  it('keeps the session visible when revoking a device fails', async () => {
    const fixture = await render();
    host(fixture).querySelector<HTMLButtonElement>('button.text-danger')!.click();
    http
      .expectOne('/api/auth/sessions/sess-other')
      .flush(null, { status: 503, statusText: 'Offline' });
    await fixture.whenStable();
    expect(host(fixture).textContent).toContain('Utloggningen kunde inte bekräftas');
    expect(host(fixture).textContent).toContain('Windows · Chrome');
  });

  it('reports sign-out failures and keeps the confirmation open for retry', async () => {
    const fixture = await render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl');
    button(fixture, 'Logga ut alla').click();
    await fixture.whenStable();
    host(fixture).querySelector<HTMLButtonElement>('[role="alertdialog"] button')!.click();
    http.expectOne('/api/auth/logout-all').flush(null, { status: 503, statusText: 'Offline' });
    await fixture.whenStable();
    expect(navigate).not.toHaveBeenCalled();
    expect(host(fixture).textContent).toContain('Utloggningen kunde inte bekräftas');
    expect(host(fixture).querySelector('[role="alertdialog"]')).not.toBeNull();
  });

  it('recognises mobile Chrome and signs out other devices only', async () => {
    const fixture = await render([
      thisDevice,
      {
        ...otherDevice,
        deviceLabel:
          'Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 Chrome/159.0.0.0 Mobile Safari/537.36',
      },
    ]);
    expect(host(fixture).textContent).toContain('Android · Chrome 159');
    expect(host(fixture).textContent).not.toContain('Mozilla');
    button(fixture, 'Logga ut alla andra').click();
    await fixture.whenStable();
    host(fixture).querySelector<HTMLButtonElement>('[role="alertdialog"] button')!.click();
    http.expectOne('/api/auth/logout-others').flush(null);
    http.expectOne('/api/auth/sessions').flush([thisDevice]);
    await fixture.whenStable();
    expect(host(fixture).textContent).toContain('Den här enheten');
  });

  it('requires matching passwords and can reveal the fields', async () => {
    const fixture = await render();
    button(fixture, 'Byt lösenord').click();
    await fixture.whenStable();
    setInput(fixture, '#current-password', 'Example123');
    setInput(fixture, '#new-password', 'Example456');
    setInput(fixture, '#repeat-password', 'Example789');
    button(fixture, 'Visa lösenorden').click();
    await fixture.whenStable();
    expect(button(fixture, 'Spara lösenord').disabled).toBe(true);
    expect(host(fixture).querySelector<HTMLInputElement>('#repeat-password')!.type).toBe('text');
  });

  it('only offers password and session controls', async () => {
    const fixture = await render();
    const text = host(fixture).textContent;
    expect(text).toContain('Byt lösenord');
    expect(text).toContain('Aktiva enheter');
    expect(text).not.toContain('Tvåfaktorsinloggning');
    expect(text).not.toContain('Senaste aktivitet');
  });

  it('says it in English too', async () => {
    const fixture = await render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const text = host(fixture).textContent ?? '';
    expect(text).toContain('Security');
    expect(text).toContain('Active devices');
    expect(text).toContain('Change password');
    expect(text).toContain('This device');
  });

  function setInput(
    fixture: ComponentFixture<SecuritySettings>,
    selector: string,
    value: string,
  ): void {
    const input = host(fixture).querySelector<HTMLInputElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }
});
