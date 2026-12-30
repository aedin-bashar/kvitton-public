import ngswConfig from '../../ngsw-config.json';

describe('ngsw-config.json — the app-shell strategy', () => {
  const shell = ngswConfig.assetGroups.find((group) => group.name === 'shell');
  const lazyChunks = ngswConfig.assetGroups.find((group) => group.name === 'lazy-chunks');

  it('prefetches only the shell — no hashed chunk lives in an eager group', () => {
    expect(shell).toBeDefined();
    expect(shell?.installMode).toBe('prefetch');

    const files = shell?.resources.files ?? [];

    expect(files).toContain('/index.html');
    expect(files.some((file) => file.includes('chunk'))).toBe(false);
  });

  it('caches every other chunk lazily instead of prefetching it', () => {
    expect(lazyChunks).toBeDefined();
    expect(lazyChunks?.installMode).toBe('lazy');
    expect(lazyChunks?.resources.files).toContain('/chunk-*.js');
  });

  it('never declares a data group, so no API response can be cached as data', () => {
    expect(ngswConfig.dataGroups ?? []).toEqual([]);
  });
});
