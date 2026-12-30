import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { LOGIN_ROUTE } from '../../core/auth/auth.paths';
import { AuthService } from '../../core/auth/auth.service';
import { authRoutes } from './auth.routes';
import { ForgotPassword } from './pages/forgot-password/forgot-password';
import { Landing } from './pages/landing/landing';
import { Login } from './pages/login/login';
import { Register } from './pages/register/register';
import { ResetPassword } from './pages/reset-password/reset-password';
import { VerifyEmail } from './pages/verify-email/verify-email';

const unauthorized = { status: 401, statusText: 'Unauthorized' };

describe('the public routes', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter(authRoutes), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function signedOut(): void {
    TestBed.inject(AuthService).ensureSession().subscribe();
    http.expectOne('/api/auth/refresh').flush(null, unauthorized);
  }

  it('shows the landing page at /', async () => {
    signedOut();

    const harness = await RouterTestingHarness.create();

    expect(await harness.navigateByUrl('/', Landing)).toBeInstanceOf(Landing);
  });

  it('shows the login form at the route the guards redirect to', async () => {
    const harness = await RouterTestingHarness.create();

    expect(LOGIN_ROUTE).toBe('/login');
    expect(await harness.navigateByUrl(LOGIN_ROUTE, Login)).toBeInstanceOf(Login);
  });

  it('shows the registration form at /register', async () => {
    const harness = await RouterTestingHarness.create();

    expect(await harness.navigateByUrl('/register', Register)).toBeInstanceOf(Register);
  });

  it('shows the forgot-password form at /forgot-password', async () => {
    const harness = await RouterTestingHarness.create();

    expect(await harness.navigateByUrl('/forgot-password', ForgotPassword)).toBeInstanceOf(
      ForgotPassword,
    );
  });

  it('answers the verification link, query string and all', async () => {
    const harness = await RouterTestingHarness.create();

    const page = await harness.navigateByUrl(
      '/verify-email?userId=3f2504e0-4f89-11d3-9a0c-0305e82c3301&token=abc',
      VerifyEmail,
    );

    expect(page).toBeInstanceOf(VerifyEmail);
    http.expectOne('/api/auth/verify-email').flush({ alreadyVerified: false });
  });

  it('answers the reset link, query string and all', async () => {
    const harness = await RouterTestingHarness.create();

    const page = await harness.navigateByUrl(
      '/reset-password?userId=3f2504e0-4f89-11d3-9a0c-0305e82c3301&token=abc',
      ResetPassword,
    );

    expect(page).toBeInstanceOf(ResetPassword);
  });
});
