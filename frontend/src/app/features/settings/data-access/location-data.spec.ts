import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ClearedLocations, LocationData } from './location-data';

describe('LocationData', () => {
  let service: LocationData;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    service = TestBed.inject(LocationData);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('clears every stored coordinate with a plain DELETE and returns the count', () => {
    const answers: ClearedLocations[] = [];

    service.clearAll().subscribe((answer) => answers.push(answer));

    const request = http.expectOne('/api/receipts/location');
    expect(request.request.method).toBe('DELETE');

    request.flush({ cleared: 7 });

    expect(answers).toEqual([{ cleared: 7 }]);
  });

  it('passes a zero count straight through — it is an ordinary success', () => {
    const answers: ClearedLocations[] = [];

    service.clearAll().subscribe((answer) => answers.push(answer));

    http.expectOne('/api/receipts/location').flush({ cleared: 0 });

    expect(answers).toEqual([{ cleared: 0 }]);
  });
});
