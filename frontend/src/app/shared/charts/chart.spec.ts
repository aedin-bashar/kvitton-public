import { Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { EChartsCoreOption } from 'echarts/core';
import { provideEchartsCore } from 'ngx-echarts';
import { Chart } from './chart';
import { echarts } from './echarts';

const BAR_OPTION: EChartsCoreOption = {
  xAxis: { type: 'category', data: ['a', 'b', 'c'] },
  yAxis: { type: 'value' },
  series: [{ type: 'bar', data: [1, 2, 3] }],
};

@Component({
  imports: [Chart],
  template: `
    <app-chart [option]="option" [label]="label" [height]="height" [empty]="empty">
      <p chartEmpty>Inga utgifter den här månaden.</p>
      <table chartFallback>
        <tr>
          <td>a</td>
          <td>1</td>
        </tr>
      </table>
    </app-chart>
  `,
})
class Host {
  option: EChartsCoreOption = BAR_OPTION;
  label = 'Utgifter per månad';
  height = '200px';
  empty = false;
}

async function render(patch: Partial<Host> = {}): Promise<ComponentFixture<Host>> {
  const fixture = TestBed.createComponent(Host);
  Object.assign(fixture.componentInstance, patch);
  fixture.detectChanges();
  await fixture.whenStable();
  return fixture;
}

const tick = () => new Promise((resolve) => setTimeout(resolve, 50));

function el(fixture: ComponentFixture<Host>, selector: string): HTMLElement | null {
  return (fixture.nativeElement as HTMLElement).querySelector<HTMLElement>(selector);
}

describe('<app-chart>', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({ providers: [provideEchartsCore({ echarts })] }),
  );

  it('is a figure with role="img" and the label as its accessible name', async () => {
    const fixture = await render();
    const figure = el(fixture, 'figure.chart');

    expect(figure?.getAttribute('role')).toBe('img');
    expect(figure?.getAttribute('aria-label')).toBe('Utgifter per månad');
  });

  it('renders an SVG chart through the theme and the SVG renderer', async () => {
    const fixture = await render();
    await tick();

    const plot = el(fixture, '.chart-plot');
    expect(plot).not.toBeNull();
    expect(plot?.style.height).toBe('200px');
    expect(plot?.querySelector('svg')).not.toBeNull();
  });

  it('shows the projected empty block instead of a chart when empty', async () => {
    const fixture = await render({ empty: true });
    await tick();

    expect(el(fixture, '.chart-plot')).toBeNull();
    expect(el(fixture, '[echarts]')).toBeNull();
    expect(el(fixture, '.chart-empty')?.textContent).toContain('Inga utgifter');
  });

  it('keeps the text alternative in the DOM for a screen reader (binding rule 9)', async () => {
    const fixture = await render();
    const fallback = el(fixture, 'figcaption.chart-fallback');

    expect(fallback?.textContent).toContain('a');
    expect(fallback?.classList.contains('chart-fallback')).toBe(true);
  });

  it('turns animation off when the OS asks for reduced motion', async () => {
    const original = window.matchMedia;
    window.matchMedia = ((query: string) => ({
      matches: query.includes('reduce'),
      media: query,
      addEventListener: () => {},
      removeEventListener: () => {},
      addListener: () => {},
      removeListener: () => {},
      onchange: null,
      dispatchEvent: () => false,
    })) as unknown as typeof window.matchMedia;

    try {
      const fixture = TestBed.createComponent(Chart);
      fixture.componentRef.setInput('option', BAR_OPTION);
      fixture.componentRef.setInput('label', 'x');
      const resolved = (
        fixture.componentInstance as unknown as { resolvedOption: () => EChartsCoreOption }
      ).resolvedOption();

      expect(resolved.animation).toBe(false);
    } finally {
      window.matchMedia = original;
    }
  });

  it('leaves animation alone otherwise', async () => {
    const fixture = TestBed.createComponent(Chart);
    fixture.componentRef.setInput('option', BAR_OPTION);
    fixture.componentRef.setInput('label', 'x');
    const resolved = (
      fixture.componentInstance as unknown as { resolvedOption: () => EChartsCoreOption }
    ).resolvedOption();

    expect('animation' in resolved).toBe(false);
  });
});
