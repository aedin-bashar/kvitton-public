import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const PROFILE_URL = '/api/me/profile';

export interface UserProfile {
  readonly displayName: string | null;

  readonly emailVerified: boolean;

  readonly languageCode: string;

  readonly currencyCode: string;

  readonly homeCity: string | null;
}

export interface UpdateProfile {
  readonly displayName: string | null;
  readonly languageCode: string;
  readonly currencyCode: string;
  readonly homeCity: string | null;
}

@Injectable({ providedIn: 'root' })
export class Profile {
  private readonly http = inject(HttpClient);

  get(): Observable<UserProfile> {
    return this.http.get<UserProfile>(PROFILE_URL);
  }

  save(profile: UpdateProfile): Observable<UserProfile> {
    return this.http.put<UserProfile>(PROFILE_URL, profile);
  }
}
