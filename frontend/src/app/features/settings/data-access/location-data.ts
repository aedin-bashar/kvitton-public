import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

const CLEAR_LOCATIONS_URL = '/api/receipts/location';

export interface ClearedLocations {
  readonly cleared: number;
}

@Injectable({ providedIn: 'root' })
export class LocationData {
  private readonly http = inject(HttpClient);

  clearAll(): Observable<ClearedLocations> {
    return this.http.delete<ClearedLocations>(CLEAR_LOCATIONS_URL);
  }
}
