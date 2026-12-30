import angularJson from '../../angular.json';

describe('production bundle budgets', () => {
  const budgets =
    angularJson.projects.frontend.architect.build.configurations.production.budgets ?? [];

  const bytes = (value: string): number => {
    const match = /^([\d.]+)\s*(b|kb|mb)$/i.exec(value.trim());
    if (!match) throw new Error(`unrecognised budget size: ${value}`);
    const scale = { b: 1, kb: 1024, mb: 1024 * 1024 }[match[2].toLowerCase() as 'b' | 'kb' | 'mb'];
    return Number(match[1]) * scale;
  };

  const budgetFor = (type: string, name?: string) =>
    budgets.find(
      (b) => b.type === type && (name === undefined || (b as { name?: string }).name === name),
    );

  it('caps the initial bundle close to its real size, not at the scaffold default', () => {
    const initial = budgetFor('initial');
    expect(initial).toBeDefined();
    expect(bytes(initial!.maximumError!)).toBeLessThanOrEqual(bytes('450kB'));
    expect(bytes(initial!.maximumWarning!)).toBeLessThanOrEqual(bytes('400kB'));
  });

  it('guards the two heavy vendor chunks so a version bump forces a look', () => {
    const echarts = budgetFor('bundle', 'echarts');
    expect(echarts).toBeDefined();
    expect(bytes(echarts!.maximumError!)).toBeLessThanOrEqual(bytes('900kB'));

    const leaflet = budgetFor('bundle', 'leaflet-src');
    expect(leaflet).toBeDefined();
    expect(bytes(leaflet!.maximumError!)).toBeLessThanOrEqual(bytes('250kB'));
  });

  it('caps the whole app, so a gross new dependency anywhere is caught', () => {
    const all = budgetFor('all');
    expect(all).toBeDefined();
    expect(bytes(all!.maximumError!)).toBeLessThanOrEqual(bytes('2.5mb'));
  });

  it('keeps the per-component style ceiling', () => {
    const componentStyle = budgetFor('anyComponentStyle');
    expect(componentStyle).toBeDefined();
    expect(bytes(componentStyle!.maximumError!)).toBeLessThanOrEqual(bytes('8kB'));
  });
});
