import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import {
  AdminProcessingAttempt,
  AdminProcessingAttemptPage,
} from '../../data-access/admin-processing';
import { ProcessingPage } from './processing-page';

function attempt(over: Partial<AdminProcessingAttempt> = {}): AdminProcessingAttempt {
  return {
    receiptId: 'f4a29999-0000-0000-0000-0000000000ab',
    attemptNumber: 1,
    outcome: 'Succeeded',
    startedAtUtc: '2026-07-28T09:38:12Z',
    finishedAtUtc: '2026-07-28T09:38:15Z',
    durationMs: 3100,
    providerOperationId: 'op_8f2a',
    errorCode: null,
    quotaReservationId: 'q-1',
    ...over,
  };
}

describe('the admin processing log view', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render(
    page: AdminProcessingAttemptPage,
  ): Promise<ComponentFixture<ProcessingPage>> {
    const fixture = TestBed.createComponent(ProcessingPage);
    fixture.detectChanges();
    http.expectOne((req) => req.url === '/api/admin/processing-attempts').flush(page);
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  function text(fixture: ComponentFixture<ProcessingPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  it('shows the success rate and the window counts from the summary', async () => {
    const fixture = await render({
      attempts: [attempt()],
      page: 1,
      pageSize: 20,
      totalCount: 1,
      summary: {
        windowAttempts: 100,
        succeeded: 98,
        quotaExhausted: 5,
        technicalFailures: 2,
        successRatePercent: 98,
      },
    });

    const body = text(fixture);
    expect(body).toContain('98 %');
    expect(body).toContain('100');
    expect(body).toContain('op_8f2a');
    expect(body).toContain('3.1 s');
  });

  it('a failed outcome is drawn as a failure chip, never colour alone', async () => {
    const fixture = await render({
      attempts: [attempt({ outcome: 'Failed', errorCode: 'UnreadableImage', durationMs: null })],
      page: 1,
      pageSize: 20,
      totalCount: 1,
      summary: {
        windowAttempts: 1,
        succeeded: 0,
        quotaExhausted: 0,
        technicalFailures: 1,
        successRatePercent: 0,
      },
    });

    const chip = fixture.nativeElement.querySelector('.chip-failed') as HTMLElement;
    expect(chip.textContent?.trim()).toBe('Failed');
    expect(text(fixture)).toContain('UnreadableImage');
  });

  it('shows a retry when the read fails', async () => {
    const fixture = TestBed.createComponent(ProcessingPage);
    fixture.detectChanges();

    http
      .expectOne((req) => req.url === '/api/admin/processing-attempts')
      .flush('boom', { status: 500, statusText: 'Server error' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('button')).toBeTruthy();
  });
});
