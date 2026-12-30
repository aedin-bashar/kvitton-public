import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { PrivacyPage } from './pages/privacy/privacy-page';
import { TermsPage } from './pages/terms/terms-page';

describe('the /legal routes', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter(routes)] });
  });

  afterEach(() => localStorage.clear());

  it('serves the privacy policy at /legal/privacy', async () => {
    const harness = await RouterTestingHarness.create();

    expect(await harness.navigateByUrl('/legal/privacy', PrivacyPage)).toBeInstanceOf(PrivacyPage);
  });

  it('serves the terms at /legal/terms', async () => {
    const harness = await RouterTestingHarness.create();

    expect(await harness.navigateByUrl('/legal/terms', TermsPage)).toBeInstanceOf(TermsPage);
  });

  it('redirects a bare /legal to the privacy policy', async () => {
    const harness = await RouterTestingHarness.create();

    expect(await harness.navigateByUrl('/legal', PrivacyPage)).toBeInstanceOf(PrivacyPage);
  });
});
