import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { DownloadedFile } from './export-api';
import { ExportApi } from './export-api';

describe('ExportApi', () => {
  let api: ExportApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    api = TestBed.inject(ExportApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for the CSV as a blob and reads the name from Content-Disposition', () => {
    const answers: DownloadedFile[] = [];
    api.csv().subscribe((file) => answers.push(file));

    const request = http.expectOne('/api/export/csv');
    expect(request.request.method).toBe('POST');
    expect(request.request.responseType).toBe('blob');

    request.flush(new Blob([new Uint8Array(4)]), {
      headers: { 'Content-Disposition': 'attachment; filename="kvitton-export-2026-09-01.csv"' },
    });

    expect(answers[0].filename).toBe('kvitton-export-2026-09-01.csv');
    expect(answers[0].blob.size).toBe(4);
  });

  it('prefers the RFC 5987 filename* form for a non-ASCII name', () => {
    const answers: DownloadedFile[] = [];
    api.archive().subscribe((file) => answers.push(file));

    http.expectOne('/api/export/archive').flush(new Blob([new Uint8Array(1)]), {
      headers: {
        'Content-Disposition':
          'attachment; filename="kvitton-arkiv.zip"; filename*=UTF-8\'\'kvitton-arkiv-%C3%A5r.zip',
      },
    });

    expect(answers[0].filename).toBe('kvitton-arkiv-år.zip');
  });

  it('falls back to a default name when the header is absent', () => {
    const answers: DownloadedFile[] = [];
    api.pdf({ from: '2026-01-01', to: '2026-01-31' }).subscribe((file) => answers.push(file));

    const request = http.expectOne('/api/export/pdf');
    expect(request.request.body).toEqual({ from: '2026-01-01', to: '2026-01-31' });

    request.flush(new Blob([new Uint8Array(2)]));

    expect(answers[0].filename).toBe('kvitton-periodrapport.pdf');
  });
});
