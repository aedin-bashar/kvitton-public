export interface DocumentPoint {
  readonly x: number;
  readonly y: number;
}
export type DocumentCorners = readonly [DocumentPoint, DocumentPoint, DocumentPoint, DocumentPoint];
export interface DocumentPixels {
  readonly width: number;
  readonly height: number;
  readonly data: Uint8ClampedArray;
}
export const FULL_DOCUMENT: DocumentCorners = [
  { x: 0, y: 0 },
  { x: 1, y: 0 },
  { x: 1, y: 1 },
  { x: 0, y: 1 },
];
export const MAX_DOCUMENT_PIXELS = 8_000_000;
export const MAX_DOCUMENT_EDGE = 6000;

export function validDocumentCorners(corners: DocumentCorners): boolean {
  if (
    corners.some(
      (p) =>
        !Number.isFinite(p.x) || !Number.isFinite(p.y) || p.x < 0 || p.x > 1 || p.y < 0 || p.y > 1,
    )
  )
    return false;
  for (let i = 0; i < 4; i++) {
    const a = corners[i],
      b = corners[(i + 1) % 4],
      c = corners[(i + 2) % 4];
    if ((b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x) <= 0.00001) return false;
  }
  return polygonArea(corners) >= 0.0001;
}

function polygonArea(points: DocumentCorners): number {
  return (
    Math.abs(
      points.reduce(
        (sum, p, i) => sum + p.x * points[(i + 1) % 4].y - p.y * points[(i + 1) % 4].x,
        0,
      ),
    ) / 2
  );
}

export function documentOutputSize(
  width: number,
  height: number,
  corners: DocumentCorners,
): { width: number; height: number } {
  if (
    !validDocumentCorners(corners) ||
    !Number.isFinite(width) ||
    !Number.isFinite(height) ||
    width < 1 ||
    height < 1
  )
    throw new Error('Invalid document corners');
  const distance = (a: DocumentPoint, b: DocumentPoint) =>
    Math.hypot((a.x - b.x) * width, (a.y - b.y) * height);
  const w = (distance(corners[0], corners[1]) + distance(corners[3], corners[2])) / 2;
  const h = (distance(corners[0], corners[3]) + distance(corners[1], corners[2])) / 2;
  const scale = Math.min(
    1,
    MAX_DOCUMENT_EDGE / Math.max(w, h),
    Math.sqrt(MAX_DOCUMENT_PIXELS / (w * h)),
  );
  const size = {
    width: Math.max(2, Math.round(w * scale)),
    height: Math.max(2, Math.round(h * scale)),
  };
  while (size.width * size.height > MAX_DOCUMENT_PIXELS) {
    if (size.width >= size.height) size.width--;
    else size.height--;
  }
  return size;
}

export function documentTransform(
  corners: DocumentCorners,
): (x: number, y: number) => DocumentPoint {
  if (!validDocumentCorners(corners)) throw new Error('Invalid document corners');
  const square = FULL_DOCUMENT;
  const rows: number[][] = [];
  for (let i = 0; i < 4; i++) {
    const { x: u, y: v } = square[i],
      { x, y } = corners[i];
    rows.push([u, v, 1, 0, 0, 0, -x * u, -x * v, x], [0, 0, 0, u, v, 1, -y * u, -y * v, y]);
  }
  for (let col = 0; col < 8; col++) {
    let pivot = col;
    for (let i = col + 1; i < 8; i++)
      if (Math.abs(rows[i][col]) > Math.abs(rows[pivot][col])) pivot = i;
    [rows[col], rows[pivot]] = [rows[pivot], rows[col]];
    const divisor = rows[col][col];
    if (Math.abs(divisor) < 1e-10) throw new Error('Degenerate document');
    for (let j = col; j < 9; j++) rows[col][j] /= divisor;
    for (let i = 0; i < 8; i++)
      if (i !== col) {
        const multiple = rows[i][col];
        for (let j = col; j < 9; j++) rows[i][j] -= multiple * rows[col][j];
      }
  }
  const h = rows.map((row) => row[8]);
  return (x, y) => {
    const d = h[6] * x + h[7] * y + 1;
    return { x: (h[0] * x + h[1] * y + h[2]) / d, y: (h[3] * x + h[4] * y + h[5]) / d };
  };
}

export async function rectifyDocument(
  source: DocumentPixels,
  corners: DocumentCorners,
): Promise<DocumentPixels> {
  const size = documentOutputSize(source.width, source.height, corners);
  if (source.data.length !== source.width * source.height * 4)
    throw new Error('Invalid source pixels');
  const map = documentTransform(corners),
    data = new Uint8ClampedArray(size.width * size.height * 4);
  for (let y = 0; y < size.height; y++) {
    for (let x = 0; x < size.width; x++) {
      const p = map(x / (size.width - 1), y / (size.height - 1));
      const sx = Math.max(0, Math.min(source.width - 1, p.x * (source.width - 1)));
      const sy = Math.max(0, Math.min(source.height - 1, p.y * (source.height - 1)));
      const x0 = Math.floor(sx),
        y0 = Math.floor(sy),
        x1 = Math.min(source.width - 1, x0 + 1),
        y1 = Math.min(source.height - 1, y0 + 1);
      const dx = sx - x0,
        dy = sy - y0,
        out = (y * size.width + x) * 4;
      for (let c = 0; c < 3; c++)
        data[out + c] =
          source.data[(y0 * source.width + x0) * 4 + c] * (1 - dx) * (1 - dy) +
          source.data[(y0 * source.width + x1) * 4 + c] * dx * (1 - dy) +
          source.data[(y1 * source.width + x0) * 4 + c] * (1 - dx) * dy +
          source.data[(y1 * source.width + x1) * 4 + c] * dx * dy;
      data[out + 3] = 255;
    }
    if (y % 64 === 63) await new Promise<void>((resolve) => setTimeout(resolve, 0));
  }
  return { ...size, data };
}

export function detectDocument(source: DocumentPixels): DocumentCorners | null {
  const { width, height, data } = source,
    count = width * height;
  if (width < 16 || height < 16 || count > 500_000 || data.length !== count * 4) return null;
  const gray = new Uint8Array(count),
    hist = new Uint32Array(256);
  for (let i = 0; i < count; i++) {
    gray[i] = Math.round(data[i * 4] * 0.299 + data[i * 4 + 1] * 0.587 + data[i * 4 + 2] * 0.114);
    hist[gray[i]]++;
  }
  let sum = 0;
  for (let i = 0; i < 256; i++) sum += i * hist[i];
  let n = 0,
    s = 0,
    best = 0,
    threshold = 0;
  for (let i = 0; i < 255; i++) {
    n += hist[i];
    s += i * hist[i];
    if (!n || n === count) continue;
    const score = n * (count - n) * (s / n - (sum - s) / (count - n)) ** 2;
    if (score > best) {
      best = score;
      threshold = i;
    }
  }
  const mean = sum / count,
    variance = gray.reduce((v, x) => v + (x - mean) ** 2, 0) / count;
  if (variance < 36) return null;
  const candidates: { corners: DocumentCorners; area: number }[] = [];
  for (const light of [true, false]) {
    const seen = new Uint8Array(count),
      queue = new Int32Array(count);
    for (let seed = 0; seed < count; seed++) {
      if (seen[seed] || gray[seed] > threshold !== light) continue;
      let head = 0,
        tail = 1,
        touches = false;
      queue[0] = seed;
      seen[seed] = 1;
      const extremes = [seed, seed, seed, seed];
      let minSum = Infinity,
        maxSum = -Infinity,
        minDiff = Infinity,
        maxDiff = -Infinity;
      while (head < tail) {
        const at = queue[head++],
          x = at % width,
          y = Math.floor(at / width);
        if (x === 0 || y === 0 || x === width - 1 || y === height - 1) touches = true;
        if (x + y < minSum) {
          minSum = x + y;
          extremes[0] = at;
        }
        if (x - y > maxDiff) {
          maxDiff = x - y;
          extremes[1] = at;
        }
        if (x + y > maxSum) {
          maxSum = x + y;
          extremes[2] = at;
        }
        if (x - y < minDiff) {
          minDiff = x - y;
          extremes[3] = at;
        }
        for (const next of [
          x > 0 ? at - 1 : -1,
          x < width - 1 ? at + 1 : -1,
          y > 0 ? at - width : -1,
          y < height - 1 ? at + width : -1,
        ]) {
          if (next >= 0 && !seen[next] && gray[next] > threshold === light) {
            seen[next] = 1;
            queue[tail++] = next;
          }
        }
      }
      if (touches || tail < count * 0.025 || tail > count * 0.9) continue;
      const corners = extremes.map((at) => ({
        x: (at % width) / (width - 1),
        y: Math.floor(at / width) / (height - 1),
      })) as unknown as DocumentCorners;
      const area = polygonArea(corners);
      if (validDocumentCorners(corners) && area > 0.03 && tail / (count * area) > 0.65)
        candidates.push({ corners, area });
    }
  }
  candidates.sort((a, b) => b.area - a.area);
  if (
    !candidates.length ||
    (candidates.length > 1 && candidates[1].area > candidates[0].area * 0.5)
  )
    return null;
  const corners = candidates[0].corners,
    center = {
      x: corners.reduce((s, p) => s + p.x, 0) / 4,
      y: corners.reduce((s, p) => s + p.y, 0) / 4,
    };
  return corners.map((p) => ({
    x: Math.max(0, Math.min(1, center.x + (p.x - center.x) * 1.025)),
    y: Math.max(0, Math.min(1, center.y + (p.y - center.y) * 1.025)),
  })) as unknown as DocumentCorners;
}
