import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ChartTable, ChartTableData } from './chart-table';

const DATA: ChartTableData = {
  caption: 'Utgifter per månad',
  columns: ['Period', 'Utgifter', 'Rullande 3-månaderssnitt'],
  rows: [
    ['jun', '3 821 kr', '3 600 kr'],
    ['jul', '4 280 kr', '—'],
  ],
};

async function render(data: ChartTableData = DATA): Promise<ComponentFixture<ChartTable>> {
  const fixture = TestBed.createComponent(ChartTable);
  fixture.componentRef.setInput('data', data);
  fixture.detectChanges();
  await fixture.whenStable();
  return fixture;
}

function table(fixture: ComponentFixture<ChartTable>): HTMLTableElement {
  return (fixture.nativeElement as HTMLElement).querySelector('table') as HTMLTableElement;
}

describe('<app-chart-table>', () => {
  it('names the table, renders the header row and one row per value', async () => {
    const fixture = await render();
    const el = table(fixture);

    expect(el.getAttribute('aria-label')).toBe('Utgifter per månad');
    expect([...el.querySelectorAll('thead th')].map((th) => th.textContent)).toEqual([
      'Period',
      'Utgifter',
      'Rullande 3-månaderssnitt',
    ]);
    expect(el.querySelectorAll('tbody tr').length).toBe(2);
  });

  it('puts every cell of a row in its own <td>, in order', async () => {
    const fixture = await render();

    const firstRow = [...table(fixture).querySelectorAll('tbody tr')][0];
    expect([...firstRow.querySelectorAll('td')].map((td) => td.textContent)).toEqual([
      'jun',
      '3 821 kr',
      '3 600 kr',
    ]);
  });

  it('gives header cells scope="col" so a screen reader reads the table by column', async () => {
    const fixture = await render();

    for (const th of table(fixture).querySelectorAll('thead th')) {
      expect(th.getAttribute('scope')).toBe('col');
    }
  });

  it('renders an empty body when there are no rows', async () => {
    const fixture = await render({ ...DATA, rows: [] });

    expect(table(fixture).querySelectorAll('tbody tr').length).toBe(0);
    expect(table(fixture).getAttribute('aria-label')).toBe('Utgifter per månad');
  });
});
