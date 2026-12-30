import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { BottomNav } from './bottom-nav';
import { SideNav } from './side-nav';

describe('the desktop sidebar', () => {
  let fixture: ComponentFixture<SideNav>;

  beforeEach(async () => {
    localStorage.clear();

    TestBed.configureTestingModule({ providers: [provideRouter([])] });

    fixture = TestBed.createComponent(SideNav);
    await fixture.whenStable();
  });

  function links(): HTMLAnchorElement[] {
    return [...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLAnchorElement>('a')];
  }

  it('keeps phone destinations and surfaces warranties without budgets', async () => {
    const phone = TestBed.createComponent(BottomNav);
    await phone.whenStable();

    const phoneTargets = [...(phone.nativeElement as HTMLElement).querySelectorAll('a.nav-item')]
      .map((link) => link.getAttribute('href'))
      .filter((href) => href !== '/capture');

    const desktop = links().map((link) => link.getAttribute('href'));

    expect(desktop).not.toContain('/budgets');
    expect(desktop).toEqual(expect.arrayContaining([...phoneTargets, '/map', '/warranties']));
  });

  it('offers a primary upload button that accepts several images', () => {
    const label = (fixture.nativeElement as HTMLElement).querySelector('label.bg-brand');
    const input = label?.querySelector<HTMLInputElement>('input[type="file"]');

    expect(label?.textContent).toContain('Ladda upp kvitto');
    expect(input?.accept).toBe('image/*');
    expect(input?.multiple).toBe(true);
  });

  it('names the navigation for a screen reader', () => {
    const nav = (fixture.nativeElement as HTMLElement).querySelector('nav');

    expect(nav?.getAttribute('aria-label')).toBe('Huvudnavigering');
  });
});
