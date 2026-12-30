import { CHART_CATEGORICAL, CHART_COLOUR, CHART_FONT_FAMILY } from './chart-tokens';

export const KVITTON_CHART_THEME = 'kvitton';

export const kvittonChartTheme: Record<string, unknown> = {
  color: [...CHART_CATEGORICAL],

  backgroundColor: 'transparent',

  textStyle: {
    fontFamily: CHART_FONT_FAMILY,
    color: CHART_COLOUR.ink,
  },

  title: {
    textStyle: { color: CHART_COLOUR.ink, fontWeight: 600 },
    subtextStyle: { color: CHART_COLOUR.muted },
  },

  line: {
    lineStyle: { width: 2 },
    symbolSize: 6,
    symbol: 'circle',
    smooth: false,
  },

  bar: {
    itemStyle: { borderRadius: [3, 3, 0, 0] },
    barMaxWidth: 24,
  },

  pie: {
    itemStyle: { borderColor: '#ffffff', borderWidth: 2 },
    label: { color: CHART_COLOUR.ink },
    labelLine: { lineStyle: { color: CHART_COLOUR.faint } },
  },

  categoryAxis: {
    axisLine: { show: true, lineStyle: { color: CHART_COLOUR.line } },
    axisTick: { show: false },
    axisLabel: { color: CHART_COLOUR.faint, fontSize: 11 },
    splitLine: { show: false },
  },

  valueAxis: {
    // The charts are about 7rem high, which has room for a handful of labels.
    splitNumber: 3,
    axisLine: { show: false },
    axisTick: { show: false },
    axisLabel: { color: CHART_COLOUR.faint, fontSize: 11, hideOverlap: true },
    splitLine: { show: true, lineStyle: { color: CHART_COLOUR.grid } },
  },

  legend: {
    textStyle: { color: CHART_COLOUR.muted, fontSize: 12 },
    icon: 'roundRect',
    itemWidth: 10,
    itemHeight: 10,
  },

  tooltip: {
    backgroundColor: '#ffffff',
    borderColor: CHART_COLOUR.line,
    borderWidth: 1,
    padding: [8, 12],
    textStyle: { color: CHART_COLOUR.ink, fontSize: 12 },
    extraCssText: 'border-radius:12px;box-shadow:0 4px 14px rgb(15 23 42 / 0.08);',
    axisPointer: {
      lineStyle: { color: CHART_COLOUR.line },
      crossStyle: { color: CHART_COLOUR.line },
    },
  },

  grid: {
    left: 8,
    right: 12,
    top: 16,
    bottom: 8,
    containLabel: true,
  },

  visualMap: {
    textStyle: { color: CHART_COLOUR.muted },
  },
};
