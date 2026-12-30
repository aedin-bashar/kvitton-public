import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Profile, UserProfile } from './profile';

const profile: UserProfile = {
  displayName: 'Bo Andersson',
  emailVerified: true,
  languageCode: 'sv',
  currencyCode: 'SEK',
  homeCity: 'Stockholm',
};

describe('Profile', () => {
  let service: Profile;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    service = TestBed.inject(Profile);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for the profile with a plain GET', () => {
    const answers: UserProfile[] = [];

    service.get().subscribe((answer) => answers.push(answer));

    const request = http.expectOne('/api/me/profile');
    expect(request.request.method).toBe('GET');

    request.flush(profile);

    expect(answers).toEqual([profile]);
  });

  it('saves with a PUT and returns the profile the server then holds', () => {
    const answers: UserProfile[] = [];

    service
      .save({
        displayName: 'Bo Andersson',
        languageCode: 'sv',
        currencyCode: 'SEK',
        homeCity: 'göteborg',
      })
      .subscribe((answer) => answers.push(answer));

    const request = http.expectOne('/api/me/profile');
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({
      displayName: 'Bo Andersson',
      languageCode: 'sv',
      currencyCode: 'SEK',
      homeCity: 'göteborg',
    });

    request.flush({ ...profile, homeCity: 'Göteborg' });

    expect(answers).toEqual([{ ...profile, homeCity: 'Göteborg' }]);
  });
});
