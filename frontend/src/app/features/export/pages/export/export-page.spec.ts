import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { DownloadedFile } from '../../data-access/export-api';
import { FileSaver } from '../../data-access/file-saver';
import { ExportPage } from './export-page';

describe('the export view', () => {
  let http: HttpTestingController;
  let saved: DownloadedFile[];

  beforeEach(() => {
    localStorage.clear();
    saved = [];

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: FileSaver, useValue: { save: (file: DownloadedFile) => saved.push(file) } },
      ],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  function render(): ComponentFixture<ExportPage> {
    const fixture = TestBed.createComponent(ExportPage);
    fixture.detectChanges();
    return fixture;
  }

  function text(fixture: ComponentFixture<ExportPage>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  function button(fixture: ComponentFixture<ExportPage>, label: string): HTMLButtonElement {
    return [...fixture.nativeElement.querySelectorAll('button')].find((b) =>
      (b as HTMLElement).textContent?.includes(label),
    ) as HTMLButtonElement;
  }

  function radio(fixture: ComponentFixture<ExportPage>, label: string): HTMLButtonElement {
    return [...fixture.nativeElement.querySelectorAll('[role="radio"]')].find((b) =>
      (b as HTMLElement).textContent?.includes(label),
    ) as HTMLButtonElement;
  }

  function settle(url: string, name: string, status = 200): void {
    const request = http.expectOne(url);

    if (status === 200) {
      request.flush(new Blob([new Uint8Array(8)]), {
        headers: { 'Content-Disposition': `attachment; filename="${name}"` },
      });
    } else {
      request.flush(null, { status, statusText: 'Server Error' });
    }
  }

  it('opens on the CSV + images format with the images switch on', () => {
    const fixture = render();

    expect(radio(fixture, 'CSV + bilder').getAttribute('aria-checked')).toBe('true');
    expect(text(fixture)).toContain('Inkludera originalbilder');
    expect(
      fixture.nativeElement.querySelector('[role="switch"]').getAttribute('aria-checked'),
    ).toBe('true');
    expect(text(fixture)).not.toContain('Denna månad');
  });

  it('exports the CSV and the image archive together, and saves both files', async () => {
    const fixture = render();

    button(fixture, 'Skapa export').click();

    const csv = http.expectOne('/api/export/csv');
    expect(csv.request.body).toEqual({});
    csv.flush(new Blob([new Uint8Array(8)]));

    settle('/api/export/archive', 'kvitton-arkiv.zip');
    await fixture.whenStable();
    fixture.detectChanges();

    expect(saved.map((f) => f.filename)).toEqual(['kvitton-export.csv', 'kvitton-arkiv.zip']);
    expect(text(fixture)).toContain('CSV-filen och bildarkivet laddades ned');
  });

  it('drops the archive when the images switch is off', async () => {
    const fixture = render();

    (fixture.nativeElement.querySelector('[role="switch"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    button(fixture, 'Skapa export').click();

    settle('/api/export/csv', 'kvitton-export.csv');
    await fixture.whenStable();

    expect(saved.map((f) => f.filename)).toEqual(['kvitton-export.csv']);
    http.expectNone('/api/export/archive');
  });

  it('exports a workbook for the Excel format', async () => {
    const fixture = render();

    radio(fixture, 'Excel').click();
    fixture.detectChanges();
    button(fixture, 'Skapa export').click();

    settle('/api/export/xlsx', 'kvitton-export.xlsx');
    await fixture.whenStable();

    expect(saved.map((f) => f.filename)).toEqual(['kvitton-export.xlsx']);
  });

  it('requests all purchases by default with blank dates', async () => {
    const fixture = render();
    radio(fixture, 'PDF-rapport').click();
    fixture.detectChanges();
    expect(button(fixture, 'Alla perioder').getAttribute('aria-pressed')).toBe('true');
    button(fixture, 'Skapa export').click();
    const request = http.expectOne('/api/export/pdf');
    expect(request.request.body).toEqual({});
    request.flush(new Blob());
    await fixture.whenStable();
  });

  it('fills both dates for presets and restores all time when both dates are cleared', async () => {
    const fixture = render();
    radio(fixture, 'PDF-rapport').click();
    fixture.detectChanges();
    const inputs = Array.from(
      fixture.nativeElement.querySelectorAll('input[type="date"]'),
    ) as HTMLInputElement[];
    for (const label of ['Denna månad', 'Förra månaden', 'I år']) {
      button(fixture, label).click();
      fixture.detectChanges();
      await fixture.whenStable();
      expect(inputs[0].value).toMatch(/-01$/);
      expect(inputs[1].value > inputs[0].value).toBe(true);
    }
    for (const input of inputs) {
      input.value = '';
      input.dispatchEvent(new Event('input'));
      fixture.detectChanges();
      expect(button(fixture, 'Skapa export').disabled).toBe(input === inputs[0]);
    }
    expect(button(fixture, 'Alla perioder').getAttribute('aria-pressed')).toBe('true');
  });

  it('shows the period picker for the PDF report and sends a from/to', async () => {
    const fixture = render();

    radio(fixture, 'PDF-rapport').click();
    fixture.detectChanges();

    button(fixture, 'Denna månad').click();
    fixture.detectChanges();

    button(fixture, 'Skapa export').click();

    const request = http.expectOne('/api/export/pdf');
    const body = request.request.body as { from: string; to: string };
    expect(body.from).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    expect(body.to).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    expect(body.from <= body.to).toBe(true);

    request.flush(new Blob([new Uint8Array(8)]));
    await fixture.whenStable();

    expect(saved).toHaveLength(1);
  });

  it('blocks the export when the custom period is back to front', () => {
    const fixture = render();

    radio(fixture, 'PDF-rapport').click();
    fixture.detectChanges();

    const [from, to] = fixture.nativeElement.querySelectorAll(
      'input[type="date"]',
    ) as NodeListOf<HTMLInputElement>;
    from.value = '2026-06-30';
    from.dispatchEvent(new Event('input'));
    to.value = '2026-06-01';
    to.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    expect(text(fixture)).toContain('Ange både ett från- och ett till-datum');
    expect(button(fixture, 'Skapa export').disabled).toBe(true);
  });

  it('shows the failure and lets the user try again', async () => {
    const fixture = render();

    (fixture.nativeElement.querySelector('[role="switch"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    button(fixture, 'Skapa export').click();
    settle('/api/export/csv', '', 500);
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Något gick fel.');
    expect(button(fixture, 'Skapa export').disabled).toBe(false);

    button(fixture, 'Skapa export').click();
    settle('/api/export/csv', 'kvitton-export.csv');
    await fixture.whenStable();
    fixture.detectChanges();

    expect(saved).toHaveLength(1);
  });

  it('says it in English too', () => {
    const fixture = render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('CSV + images (ZIP)');
    expect(body).toContain('Include original images');
    expect(body).toContain('Create export');
  });
});
