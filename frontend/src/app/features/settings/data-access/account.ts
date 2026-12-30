import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { DownloadedFile, filenameFrom } from '../../export/data-access/export-api';

const ACCOUNT_URL = '/api/me';
const DATA_EXPORT_URL = '/api/me/data-export';

@Injectable({ providedIn: 'root' })
export class Account {
  private readonly http = inject(HttpClient);

  exportMyData(): Observable<DownloadedFile> {
    return this.http.get(DATA_EXPORT_URL, { observe: 'response', responseType: 'blob' }).pipe(
      map((response) => ({
        blob: response.body ?? new Blob(),
        filename: filenameFrom(response, 'kvitton-mina-uppgifter.zip'),
      })),
    );
  }

  deleteMyAccount(): Observable<void> {
    return this.http.delete<void>(ACCOUNT_URL);
  }
}
