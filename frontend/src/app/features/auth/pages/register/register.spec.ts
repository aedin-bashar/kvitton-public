import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { authRoutes } from '../../auth.routes';
import { Register } from './register';

describe('the registration view', () => {
  let http: HttpTestingController;
  let router: Router;
  let harness: RouterTestingHarness;

  beforeEach(async () => {
    sessionStorage.clear();

    TestBed.configureTestingModule({
      providers: [provideRouter(authRoutes), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/register', Register);
  });

  afterEach(() => http.verify());

  async function settle(): Promise<void> {
    for (let turn = 0; turn < 200 && router.getCurrentNavigation() !== null; turn++) {
      await new Promise((resolve) => setTimeout(resolve, 1));
    }

    for (let turn = 0; turn < 5; turn++) {
      await new Promise((resolve) => setTimeout(resolve, 0));
    }

    harness.detectChanges();
  }

  function element<T extends HTMLElement>(selector: string): T {
    const found = harness.routeNativeElement?.querySelector<T>(selector);

    if (found === null || found === undefined) {
      throw new Error(`No ${selector} on the page.`);
    }

    return found;
  }

  function fill(selector: string, value: string): void {
    const input = element<HTMLInputElement>(selector);

    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  function consent(): void {
    element<HTMLInputElement>('input[type="checkbox"]').click();
    harness.detectChanges();
  }

  function submit(): void {
    element('form').dispatchEvent(new Event('submit'));
    harness.detectChanges();
  }

  function register(email = 'new@example.com', password = 'Kvitto12345'): void {
    fill('#email', email);
    fill('#password', password);
    consent();
    submit();
  }

  it('asks for an address and a password, and nothing else', () => {
    const inputs = [...(harness.routeNativeElement?.querySelectorAll('input') ?? [])];

    expect(inputs.map((input) => input.id)).toEqual(['email', 'password', '']);
    expect(inputs.at(-1)?.type).toBe('checkbox');
  });

  it('creates the account and sends the user to look for the link', async () => {
    register();

    const request = http.expectOne('/api/auth/register');

    expect(request.request.body).toEqual({
      email: 'new@example.com',
      password: 'Kvitto12345',
    });

    request.flush({ userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301', email: 'new@example.com' });
    await settle();

    expect(router.url).toBe('/verify-email');
    expect(sessionStorage.getItem('kvitton.pending_email')).toBe('new@example.com');
  });

  it('will not register without consent', () => {
    fill('#email', 'new@example.com');
    fill('#password', 'Kvitto12345');
    submit();

    http.expectNone('/api/auth/register');
    expect(element('#consent-error').textContent).toContain('godkänna villkoren');
  });

  it('says on the form itself that this is a demo and where receipts are read', () => {
    const body = harness.routeNativeElement?.textContent;

    expect(body).toContain('Det här är en demo');
    expect(body).toContain('projektets egen server');
    expect(body).not.toContain('Azure');
  });

  it('links the terms and the privacy policy from the consent line', () => {
    const terms = element<HTMLAnchorElement>('label a[href="/legal/terms"]');
    const privacy = element<HTMLAnchorElement>('label a[href="/legal/privacy"]');

    expect(terms.target).toBe('_blank');
    expect(privacy.target).toBe('_blank');
  });

  it('refuses a password the server would refuse, without asking it', () => {
    fill('#email', 'new@example.com');
    fill('#password', 'kort');
    consent();
    submit();

    http.expectNone('/api/auth/register');
    expect(harness.routeNativeElement?.textContent).toContain('uppfyller inte kraven');
  });

  it('says so when the address is taken', async () => {
    register();

    http
      .expectOne('/api/auth/register')
      .flush(
        { errorCode: 'auth.email_already_registered' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle();

    expect(element('[role="alert"]').textContent).toContain('finns redan ett konto');
    expect(router.url).toBe('/register');
  });

  it('turns a rejected password into its own wording', async () => {
    register();

    http.expectOne('/api/auth/register').flush(
      {
        errorCode: 'validation.failed',
        errors: { password: ['Passwords must have at least one digit.'] },
      },
      { status: 400, statusText: 'Bad Request' },
    );
    await settle();

    const alert = element('[role="alert"]').textContent ?? '';

    expect(alert).toContain('uppfyller inte kraven');
    expect(alert).not.toContain('Passwords must have');
  });

  describe('the strength meter', () => {
    it('states the three rules from spec §8.1 and no fourth', () => {
      const labels = [
        ...(harness.routeNativeElement?.querySelectorAll('#password-rules li > span:last-child') ??
          []),
      ];

      expect(labels.map((label) => label.textContent)).toEqual([
        'Minst 10 tecken',
        'Stor och liten bokstav',
        'Minst en siffra',
      ]);
    });

    it('says in words whether a rule is met', () => {
      fill('#password', 'Kvitto12345');
      harness.detectChanges();

      const met = [
        ...(harness.routeNativeElement?.querySelectorAll('#password-rules .sr-only') ?? []),
      ];

      expect(met.map((word) => word.textContent)).toEqual(['Uppfyllt', 'Uppfyllt', 'Uppfyllt']);
    });
  });
});
