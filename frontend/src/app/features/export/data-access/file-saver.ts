import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import { DownloadedFile } from './export-api';

@Injectable({ providedIn: 'root' })
export class FileSaver {
  private readonly document = inject(DOCUMENT);

  save(file: DownloadedFile): void {
    const url = URL.createObjectURL(file.blob);
    const link = this.document.createElement('a');

    link.href = url;
    link.download = file.filename;
    link.rel = 'noopener';

    this.document.body.append(link);
    link.click();
    link.remove();

    setTimeout(() => URL.revokeObjectURL(url), 0);
  }
}
