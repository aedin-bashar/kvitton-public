import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { Router, provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { AuthService } from '../../../../core/auth/auth.service';
import { TranslationService } from '../../../../core/i18n/translation.service';
import { DownloadedFile } from '../../../export/data-access/export-api';
import { FileSaver } from '../../../export/data-access/file-saver';
import { DataSettings } from './data-settings';

const EMAIL = 'demo.user@example.com';

describe('the /settings/data view', () => {
  let http: HttpTestingController;
  let saved: DownloadedFile[];
  let forget: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    localStorage.clear();
    saved = [];
    forget = vi.fn();

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: FileSaver, useValue: { save: (file: DownloadedFile) => saved.push(file) } },
        {
          provide: AuthService,
          useValue: { user: signal({ userId: 'u1', email: EMAIL, roles: [] }), forget },
        },
      ],
    });

    http = TestBed.inject(HttpTestingController);
    TestBed.inject(TranslationService);
  });

  afterEach(() => {
    localStorage.clear();
    http.verify();
  });

  function render(): ComponentFixture<DataSettings> {
    const fixture = TestBed.createComponent(DataSettings);
    fixture.detectChanges();
    return fixture;
  }

  function text(fixture: ComponentFixture<DataSettings>): string {
    return ((fixture.nativeElement as HTMLElement).textContent ?? '').replace(/\s+/g, ' ');
  }

  function button(fixture: ComponentFixture<DataSettings>, contains: string): HTMLButtonElement {
    const found = [...fixture.nativeElement.querySelectorAll('button')].find((b) =>
      (b as HTMLElement).textContent?.includes(contains),
    );
    expect(found).toBeDefined();
    return found as HTMLButtonElement;
  }

  it('states where receipts are read in plain language and the real retention', () => {
    const body = text(render());

    expect(body).toContain('min egen server');
    expect(body).not.toContain('Azure');
    expect(body).toContain('30 dagar');
    expect(body).toContain('ingen papperskorg att återställa från');
  });

  it('links the privacy policy (P10-17)', () => {
    const link = render().nativeElement.querySelector('a[href="/legal/privacy"]') as HTMLElement;

    expect(link).not.toBeNull();
    expect(link.textContent).toContain('Integritetspolicy');
  });

  it('downloads the data export and hands the file to the saver', async () => {
    const fixture = render();

    button(fixture, 'Ladda ner all min data').click();

    const request = http.expectOne('/api/me/data-export');
    expect(request.request.method).toBe('GET');
    request.flush(new Blob([new Uint8Array(8)]), {
      headers: { 'Content-Disposition': 'attachment; filename="kvitton-mina-uppgifter.zip"' },
    });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(saved.map((f) => f.filename)).toEqual(['kvitton-mina-uppgifter.zip']);
    expect(text(fixture)).toContain('filen laddades ned');
  });

  it('shows a failure and lets the user try the export again', async () => {
    const fixture = render();

    button(fixture, 'Ladda ner all min data').click();
    http.expectOne('/api/me/data-export').flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text(fixture)).toContain('Något gick fel.');

    button(fixture, 'Försök igen').click();
    http.expectOne('/api/me/data-export').flush(new Blob([new Uint8Array(8)]));
    await fixture.whenStable();

    expect(saved).toHaveLength(1);
  });

  it('arms the delete only once the address is typed, then erases and leaves for the login form', async () => {
    const fixture = render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);

    button(fixture, 'Radera mitt konto').click();
    fixture.detectChanges();

    const input = fixture.nativeElement.querySelector('#confirm-delete') as HTMLInputElement;
    expect(input).not.toBeNull();

    const confirm = (): HTMLButtonElement => button(fixture, 'Radera permanent');

    input.value = 'someone.else@example.com';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(confirm().disabled).toBe(true);

    input.value = EMAIL.toUpperCase();
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(confirm().disabled).toBe(false);

    confirm().click();

    const request = http.expectOne('/api/me');
    expect(request.request.method).toBe('DELETE');
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(forget).toHaveBeenCalled();
    expect(navigate).toHaveBeenCalledWith('/login');
  });

  it('can back out of the delete confirmation', () => {
    const fixture = render();

    button(fixture, 'Radera mitt konto').click();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('#confirm-delete')).not.toBeNull();

    button(fixture, 'Avbryt').click();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('#confirm-delete')).toBeNull();
  });

  it('says it in English too', () => {
    const fixture = render();

    TestBed.inject(TranslationService).use('en');
    fixture.detectChanges();

    const body = text(fixture);
    expect(body).toContain('Privacy and data');
    expect(body).toContain('Download all my data');
    expect(body).toContain('Delete my account');
  });
});
