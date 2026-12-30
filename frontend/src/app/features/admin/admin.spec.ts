import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Admin } from './admin';

describe('the admin sidebar', () => {
  let fixture: ComponentFixture<Admin>;

  beforeEach(async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });

    fixture = TestBed.createComponent(Admin);
    await fixture.whenStable();
  });

  function links(): HTMLAnchorElement[] {
    return [
      ...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLAnchorElement>('a.admin-nav'),
    ];
  }

  it('links to the ten sections in the order the mockup draws them', () => {
    expect(links().map((link) => link.getAttribute('href'))).toEqual([
      '/admin',
      '/admin/quota',
      '/admin/users',
      '/admin/receipts',
      '/admin/processing',
      '/admin/merchants',
      '/admin/rules',
      '/admin/health',
      '/admin/audit',
      '/admin/settings',
    ]);
  });

  it('labels every section in Swedish, copied verbatim from the mockup', () => {
    expect(links().map((link) => link.textContent?.trim())).toEqual([
      '▦ Översikt',
      '⏳ Kvot',
      '👥 Användare',
      '🧾 Kvitton',
      '⚙ Bearbetning',
      '🏪 Butiker',
      '🏷 Regler',
      '💚 Systemhälsa',
      '📜 Granskningslogg',
      '⚙ Inställningar',
    ]);
  });

  it('marks every icon decorative, since the label already carries the meaning', () => {
    for (const link of links()) {
      expect(link.querySelector('span')?.getAttribute('aria-hidden')).toBe('true');
    }
  });

  it('names the navigation and the brand block for a screen reader', () => {
    const host = fixture.nativeElement as HTMLElement;

    expect(host.querySelector('nav')?.getAttribute('aria-label')).toBe('Adminnavigering');
    expect(host.textContent).toContain('Kvitton');
    expect(host.textContent).toContain('Administration');
  });

  it('gives a keyboard user a way past the sidebar, per binding rule and spec §18.5', () => {
    const skipLink = (fixture.nativeElement as HTMLElement).querySelector('a.skip-link');

    expect(skipLink?.getAttribute('href')).toBe('#admin-content');
    expect(fixture.nativeElement.querySelector('#admin-content')).not.toBeNull();
  });
});
