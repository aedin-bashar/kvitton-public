import { CHART_CATEGORICAL, CHART_COLOUR, CHART_HEAT_RAMP } from './chart-tokens';
import { kvittonChartTheme, KVITTON_CHART_THEME } from './chart-theme';
import { echarts } from './echarts';

describe('the Kvitton chart theme', () => {
  it('is registered under the name every chart passes to [theme]', () => {
    expect(KVITTON_CHART_THEME).toBe('kvitton');
  });

  it('draws single-series charts in the brand colour, from the token', () => {
    expect(CHART_COLOUR.brand).toBe('#087858');
    expect((kvittonChartTheme['color'] as string[])[0]).toBe(CHART_COLOUR.brand);
  });

  it('uses the token greys for text and lines, not ECharts defaults', () => {
    expect(CHART_COLOUR.ink).toBe('#172a27');
    expect(CHART_COLOUR.muted).toBe('#566966');
    expect(CHART_COLOUR.faint).toBe('#627371');
    expect(CHART_COLOUR.line).toBe('#e3eae7');

    expect((kvittonChartTheme['textStyle'] as { color: string }).color).toBe(CHART_COLOUR.ink);

    const valueAxis = kvittonChartTheme['valueAxis'] as {
      axisLabel: { color: string };
      splitLine: { lineStyle: { color: string } };
    };
    expect(valueAxis.axisLabel.color).toBe(CHART_COLOUR.faint);
    expect(valueAxis.splitLine.lineStyle.color).toBe(CHART_COLOUR.grid);
    expect(CHART_COLOUR.grid).toBe('#f1f5f9');
  });

  it('has a transparent background — the card behind the chart is the surface', () => {
    expect(kvittonChartTheme['backgroundColor']).toBe('transparent');
  });

  it('takes its categorical scale from the docs/ui/insights.html donut, in order', () => {
    expect(CHART_CATEGORICAL.slice(0, 4)).toEqual(['#087858', '#f59e0b', '#6366f1', '#ec4899']);
    expect(kvittonChartTheme['color']).toEqual([...CHART_CATEGORICAL]);
  });

  it('keeps the "Övrigt" grey out of the cycling palette', () => {
    expect(CHART_COLOUR.rest).toBe('#cbd5e1');
    expect(CHART_CATEGORICAL).not.toContain(CHART_COLOUR.rest);
  });

  it('ramps the heatmap from teal-100 up to the brand-dark token', () => {
    expect(CHART_HEAT_RAMP[0]).toBe('#ccfbf1');
    expect(CHART_HEAT_RAMP.at(-1)).toBe(CHART_COLOUR.brandDark);
    expect(CHART_COLOUR.brandDark).toBe('#06523f');
  });

  it.each([9, 87, 431, 1099, 2380, 5200, 48_000])(
    'keeps the value labels apart in a 7rem chart that reaches %d',
    (highest) => {
      const chart = echarts.init(null, KVITTON_CHART_THEME, {
        renderer: 'svg',
        ssr: true,
        width: 640,
        height: 112,
      });
      chart.setOption({
        xAxis: { type: 'category', data: ['jan', 'feb'] },
        yAxis: { type: 'value' },
        series: [{ type: 'bar', data: [highest / 3, highest] }],
      });

      const labels = [
        ...chart
          .renderToSVGString()
          .matchAll(/text-anchor="end"[^>]*transform="translate\(\S+ ([\d.]+)\)"/g),
      ]
        .map((match) => Number(match[1]))
        .sort((a, b) => a - b);
      chart.dispose();

      expect(labels.length).toBeGreaterThanOrEqual(2);
      labels.slice(1).forEach((position, index) => {
        expect(position - labels[index]).toBeGreaterThanOrEqual(12);
      });
    },
  );

  it('draws bars with the mockup’s 3px top radius and no axis ticks', () => {
    expect(
      (kvittonChartTheme['bar'] as { itemStyle: { borderRadius: number[] } }).itemStyle
        .borderRadius,
    ).toEqual([3, 3, 0, 0]);
    expect(
      (kvittonChartTheme['categoryAxis'] as { axisTick: { show: boolean } }).axisTick.show,
    ).toBe(false);
  });
});
