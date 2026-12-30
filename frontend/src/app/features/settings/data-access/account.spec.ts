import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { DownloadedFile } from '../../export/data-access/export-api';
import { Account } from './account';

describe('Account', () => {
  let service: Account;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    service = TestBed.inject(Account);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for the data export as a blob and reads the name from Content-Disposition', () => {
    const answers: DownloadedFile[] = [];

    service.exportMyData().subscribe((answer) => answers.push(answer));

    const request = http.expectOne('/api/me/data-export');
    expect(request.request.method).toBe('GET');
    expect(request.request.responseType).toBe('blob');

    request.flush(new Blob([new Uint8Array(4)]), {
      headers: {
        'Content-Disposition': 'attachment; filename="kvitton-mina-uppgifter-2026-09-02.zip"',
      },
    });

    expect(answers).toHaveLength(1);
    expect(answers[0].filename).toBe('kvitton-mina-uppgifter-2026-09-02.zip');
  });

  it('falls back to a sensible name when the header is missing', () => {
    const answers: DownloadedFile[] = [];

    service.exportMyData().subscribe((answer) => answers.push(answer));

    http.expectOne('/api/me/data-export').flush(new Blob([new Uint8Array(4)]));

    expect(answers[0].filename).toBe('kvitton-mina-uppgifter.zip');
  });

  it('erases the account with a plain DELETE', () => {
    let done = false;

    service.deleteMyAccount().subscribe(() => (done = true));

    const request = http.expectOne('/api/me');
    expect(request.request.method).toBe('DELETE');

    request.flush(null, { status: 204, statusText: 'No Content' });

    expect(done).toBe(true);
  });
});
