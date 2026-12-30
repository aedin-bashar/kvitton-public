import { ChangeDetectionStrategy, Component, input } from '@angular/core';

export interface ChartTableData {
  readonly caption: string;

  readonly columns: readonly string[];

  readonly rows: readonly (readonly string[])[];
}

@Component({
  selector: 'app-chart-table',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './chart-table.html',
})
export class ChartTable {
  readonly data = input.required<ChartTableData>();
}
