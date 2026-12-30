import { HttpClient, HttpResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';

const EXPORT_BASE = '/api/export';

export interface ReceiptFilter {
  readonly status?: string;
  readonly category?: string;
}

export interface ReportPeriod {
  readonly from?: string;
  readonly to?: string;
}

export interface DownloadedFile {
  readonly blob: Blob;

  readonly filename: string;
}

@Injectable({ providedIn: 'root' })
export class ExportApi {
  private readonly http = inject(HttpClient);

  csv(filter: ReceiptFilter = {}): Observable<DownloadedFile> {
    return this.download(`${EXPORT_BASE}/csv`, filter, 'kvitton-export.csv');
  }

  xlsx(filter: ReceiptFilter = {}): Observable<DownloadedFile> {
    return this.download(`${EXPORT_BASE}/xlsx`, filter, 'kvitton-export.xlsx');
  }

  pdf(period: ReportPeriod = {}): Observable<DownloadedFile> {
    return this.download(`${EXPORT_BASE}/pdf`, period, 'kvitton-periodrapport.pdf');
  }

  archive(filter: ReceiptFilter = {}): Observable<DownloadedFile> {
    return this.download(`${EXPORT_BASE}/archive`, filter, 'kvitton-arkiv.zip');
  }

  private download(url: string, body: object, fallback: string): Observable<DownloadedFile> {
    return this.http.post(url, body, { observe: 'response', responseType: 'blob' }).pipe(
      map((response) => ({
        blob: response.body ?? new Blob(),
        filename: filenameFrom(response, fallback),
      })),
    );
  }
}

export function filenameFrom(response: HttpResponse<Blob>, fallback: string): string {
  const header = response.headers.get('Content-Disposition');

  if (header) {
    const encoded = /filename\*=UTF-8''([^;]+)/i.exec(header);

    if (encoded) {
      try {
        return decodeURIComponent(encoded[1].trim());
      } catch {}
    }

    const plain = /filename="?([^";]+)"?/i.exec(header);

    if (plain) {
      return plain[1].trim();
    }
  }

  return fallback;
}
