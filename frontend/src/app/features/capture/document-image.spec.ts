import { TestBed } from '@angular/core/testing';
import { DocumentImage } from './document-image';

describe('document source safeguards', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('uses camera orientation during decoding and releases the decoded source', async () => {
    const close = vi.fn();
    const decode = vi.fn(async () => ({ width: 1200, height: 3600, close }));
    vi.stubGlobal('createImageBitmap', decode);
    const blob = new Blob(['image']);
    const source = await TestBed.inject(DocumentImage).open(blob);
    expect(decode).toHaveBeenCalledWith(blob, { imageOrientation: 'from-image' });
    expect(source.width).toBe(1200);
    source.close();
    expect(close).toHaveBeenCalledOnce();
  });

  it.each([
    [8000, 6000],
    [1, 10],
    [10, 1],
  ])('rejects unsupported source dimensions %s × %s and releases memory', async (width, height) => {
    const close = vi.fn();
    vi.stubGlobal(
      'createImageBitmap',
      vi.fn(async () => ({ width, height, close })),
    );
    await expect(TestBed.inject(DocumentImage).open(new Blob(['image']))).rejects.toThrow('large');
    expect(close).toHaveBeenCalledOnce();
  });

  it('rejects oversized files before invoking a decoder', async () => {
    const decode = vi.fn();
    vi.stubGlobal('createImageBitmap', decode);
    await expect(
      TestBed.inject(DocumentImage).open(new Blob([new Uint8Array(20_000_001)])),
    ).rejects.toThrow('large');
    expect(decode).not.toHaveBeenCalled();
  });
});
