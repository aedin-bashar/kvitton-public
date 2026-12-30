import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const SETTINGS_URL = '/api/admin/settings';
const EMAIL_TEST_URL = '/api/admin/email/test';

export interface AdminSettings {
  readonly signupOpen: boolean;
  readonly defaultUserMonthlyPages: number;
  readonly maintenanceBannerText: string;
}

export interface AdminTestEmailOutcome {
  readonly sent: boolean;
  readonly failureReason: string | null;
}

@Injectable({ providedIn: 'root' })
export class AdminSettingsApi {
  private readonly http = inject(HttpClient);

  get(): Observable<AdminSettings> {
    return this.http.get<AdminSettings>(SETTINGS_URL);
  }

  update(settings: AdminSettings): Observable<AdminSettings> {
    return this.http.put<AdminSettings>(SETTINGS_URL, settings);
  }

  sendTestEmail(): Observable<AdminTestEmailOutcome> {
    return this.http.post<AdminTestEmailOutcome>(EMAIL_TEST_URL, {});
  }
}
