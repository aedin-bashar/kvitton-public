import {
  DocumentCorners,
  DocumentPixels,
  FULL_DOCUMENT,
  detectDocument,
  documentOutputSize,
  documentTransform,
  rectifyDocument,
  validDocumentCorners,
} from './document-geometry';

function fixture(background = 30, paper = 235, second = false, texture = false): DocumentPixels {
  const width = 120,
    height = 180,
    data = new Uint8ClampedArray(width * height * 4);
  for (let y = 0; y < height; y++)
    for (let x = 0; x < width; x++) {
      const onPaper = x >= 25 && x <= 65 && y >= 15 && y <= 165;
      const onSecond = second && x >= 78 && x <= 115 && y >= 15 && y <= 165;
      const value =
        onPaper || onSecond ? paper - (texture ? (y % 17 < 3 ? 65 : (x % 5) * 5) : 0) : background;
      const at = (y * width + x) * 4;
      data.set([value, value, value, 255], at);
    }
  return { width, height, data };
}

describe('document geometry', () => {
  it('preserves every original pixel with a full selection', async () => {
    const source = fixture();
    const result = await rectifyDocument(source, FULL_DOCUMENT);
    expect(result.width).toBe(source.width);
    expect(result.height).toBe(source.height);
    expect(result.data).toEqual(source.data);
  });

  it('maps all trapezoid corners exactly and preserves a long document ratio', async () => {
    const corners: DocumentCorners = [
      { x: 0.2, y: 0.05 },
      { x: 0.7, y: 0.1 },
      { x: 0.65, y: 0.95 },
      { x: 0.25, y: 0.9 },
    ];
    const map = documentTransform(corners);
    FULL_DOCUMENT.forEach((p, i) => {
      expect(map(p.x, p.y).x).toBeCloseTo(corners[i].x);
      expect(map(p.x, p.y).y).toBeCloseTo(corners[i].y);
    });
    const size = documentOutputSize(120, 180, corners);
    expect(size.height / size.width).toBeGreaterThan(2.7);
    const result = await rectifyDocument(fixture(), corners);
    expect([...result.data].every(Number.isFinite)).toBe(true);
    expect(result.data[3]).toBe(255);
  });

  it('rejects crossed, reversed, flat, nonfinite and out-of-image corners', () => {
    const invalid: DocumentCorners[] = [
      [FULL_DOCUMENT[0], FULL_DOCUMENT[2], FULL_DOCUMENT[1], FULL_DOCUMENT[3]],
      [...FULL_DOCUMENT].reverse() as unknown as DocumentCorners,
      [
        { x: 0, y: 0 },
        { x: 1, y: 0 },
        { x: 1, y: 0 },
        { x: 0, y: 0 },
      ],
      [{ x: NaN, y: 0 }, FULL_DOCUMENT[1], FULL_DOCUMENT[2], FULL_DOCUMENT[3]],
      [{ x: -0.1, y: 0 }, FULL_DOCUMENT[1], FULL_DOCUMENT[2], FULL_DOCUMENT[3]],
    ];
    invalid.forEach((corners) => {
      expect(validDocumentCorners(corners)).toBe(false);
      expect(() => documentTransform(corners)).toThrow();
    });
  });

  it('bounds output allocation for high-resolution portrait and landscape images', () => {
    for (const [w, h] of [
      [12000, 8000],
      [8000, 12000],
      [100, 300],
    ]) {
      const size = documentOutputSize(w, h, FULL_DOCUMENT);
      expect(size.width * size.height).toBeLessThanOrEqual(8_000_000);
      expect(Math.max(size.width, size.height)).toBeLessThanOrEqual(6000);
      expect(size.width / size.height).toBeCloseTo(w / h, 2);
    }
  });

  it.each([
    [30, 235, false],
    [195, 235, false],
    [30, 235, true],
  ])(
    'proposes whole paper on background %s with shadows/wrinkles %s',
    (background, paper, texture) => {
      const corners = detectDocument(fixture(background, paper, false, texture));
      expect(corners).not.toBeNull();
      expect(corners![0].x).toBeLessThanOrEqual(25 / 119);
      expect(corners![0].y).toBeLessThanOrEqual(15 / 179);
      expect(corners![2].y).toBeGreaterThanOrEqual(165 / 179);
    },
  );

  it('falls back when there are multiple similar documents or no contrast', () => {
    expect(detectDocument(fixture(30, 235, true))).toBeNull();
    expect(detectDocument(fixture(235, 235))).toBeNull();
    expect(detectDocument({ width: 1, height: 1, data: new Uint8ClampedArray(4) })).toBeNull();
  });
});
