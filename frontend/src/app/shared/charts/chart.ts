import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { NgxEchartsDirective } from 'ngx-echarts';
import type { EChartsCoreOption } from 'echarts/core';

import { KVITTON_CHART_THEME } from './chart-theme';

const INIT_OPTS = { renderer: 'svg' } as const;

function prefersReducedMotion(): boolean {
  return typeof window !== 'undefined' && typeof window.matchMedia === 'function'
    ? window.matchMedia('(prefers-reduced-motion: reduce)').matches
    : false;
}

@Component({
  selector: 'app-chart',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [NgxEchartsDirective],
  templateUrl: './chart.html',
})
export class Chart {
  readonly option = input.required<EChartsCoreOption>();

  readonly label = input.required<string>();

  readonly height = input('12rem');

  readonly empty = input(false);

  readonly loading = input(false);

  protected readonly theme = KVITTON_CHART_THEME;
  protected readonly initOpts = INIT_OPTS;

  protected readonly resolvedOption = computed<EChartsCoreOption>(() => ({
    ...this.option(),
    ...(prefersReducedMotion() ? { animation: false } : {}),
  }));
}
