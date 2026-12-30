import { DOCUMENT } from '@angular/core';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AccessTokenStore } from '../auth/access-token-store';
import { authInterceptor } from './auth.interceptor';
import { apiBasePathInterceptor } from './api-base-path.interceptor';

describe('API requests under a deployed base href', () => {
  let client: HttpClient;
  let http: HttpTestingController;

  const session = {
    accessToken: 'header.stale.signature',
    expiresAtUtc: '2099-01-01T00:00:00Z',
    userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
    email: 'user@example.com',
    roles: ['User'],
  };

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor, apiBasePathInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    vi.spyOn(TestBed.inject(DOCUMENT), 'baseURI', 'get').mockReturnValue(
      'https://example.com/projects/kvitton/',
    );
    client = TestBed.inject(HttpClient);
    http = TestBed.inject(HttpTestingController);
    TestBed.inject(AccessTokenStore).accept(session);
  });

  afterEach(() => {
    http.verify();
    vi.restoreAllMocks();
  });

  it('prefixes API queries and preserves the bearer token', () => {
    client.get('/api/receipts?status=Confirmed').subscribe();
    const request = http.expectOne('/projects/kvitton/api/receipts?status=Confirmed');
    expect(request.request.headers.get('Authorization')).toBe(`Bearer ${session.accessToken}`);
    request.flush([]);
  });

  it('refreshes and replays a 401 under the same prefix exactly once', () => {
    let response: unknown;
    client.get('/api/quota').subscribe((value) => (response = value));
    http.expectOne('/projects/kvitton/api/quota').flush(null, {
      status: 401,
      statusText: 'Unauthorized',
    });
    http
      .expectOne('/projects/kvitton/api/auth/refresh')
      .flush({ ...session, accessToken: 'header.fresh.signature' });
    const replay = http.expectOne('/projects/kvitton/api/quota');
    expect(replay.request.headers.get('Authorization')).toBe('Bearer header.fresh.signature');
    replay.flush({ remaining: 25 });
    expect(response).toEqual({ remaining: 25 });
  });

  it('keeps root-hosted development API paths unchanged', () => {
    vi.spyOn(TestBed.inject(DOCUMENT), 'baseURI', 'get').mockReturnValue('http://localhost:4200/');
    client.get('/api/quota').subscribe();
    http.expectOne('/api/quota').flush({});
  });

  it('leaves external URLs and assets untouched and sends no bearer token', () => {
    for (const url of ['https://other.example/api/data', '/assets/icon.svg']) {
      client.get(url).subscribe();
      const request = http.expectOne(url);
      expect(request.request.headers.has('Authorization')).toBe(false);
      request.flush({});
    }
  });
});
