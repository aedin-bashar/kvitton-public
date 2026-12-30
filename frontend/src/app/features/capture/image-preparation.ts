export const MAX_UPLOAD_WIDTH = 2000;

export const JPEG_QUALITY = 0.85;

export const PREPARED_CONTENT_TYPE = 'image/jpeg';

export interface PreparedImage {
  readonly blob: Blob;

  readonly sha256: string | null;

  readonly width: number | null;
  readonly height: number | null;

  readonly reEncoded: boolean;
}

export interface ImageSurface {
  decode(source: Blob): Promise<ImageBitmap>;

  encode(bitmap: ImageBitmap, width: number, height: number): Promise<Blob>;
}

export interface PrepareRequest {
  readonly id: number;
  readonly source: Blob;
}

export interface PrepareReply {
  readonly id: number;
  readonly prepared: PreparedImage;
}

export async function prepareImage(source: Blob, surface: ImageSurface): Promise<PreparedImage> {
  const reduced = await reEncode(source, surface);
  const blob = reduced?.blob ?? source;

  return {
    blob,
    sha256: await sha256Hex(blob),
    width: reduced?.width ?? null,
    height: reduced?.height ?? null,
    reEncoded: reduced !== null,
  };
}

export function targetSize(
  width: number,
  height: number,
): { readonly width: number; readonly height: number } {
  if (width <= MAX_UPLOAD_WIDTH) {
    return { width, height };
  }

  return {
    width: MAX_UPLOAD_WIDTH,
    height: Math.max(1, Math.round((height * MAX_UPLOAD_WIDTH) / width)),
  };
}

export async function sha256Hex(blob: Blob): Promise<string | null> {
  const subtle = globalThis.crypto?.subtle;

  if (subtle === undefined) {
    return null;
  }

  try {
    const digest = await subtle.digest('SHA-256', await blob.arrayBuffer());

    return [...new Uint8Array(digest)].map((byte) => byte.toString(16).padStart(2, '0')).join('');
  } catch {
    return null;
  }
}

export const offscreenSurface: ImageSurface = {
  decode: (source) => decode(source),

  async encode(bitmap, width, height) {
    const canvas = new OffscreenCanvas(width, height);

    draw(canvas.getContext('2d'), bitmap, width, height);

    return canvas.convertToBlob({ type: PREPARED_CONTENT_TYPE, quality: JPEG_QUALITY });
  },
};

export function canvasSurface(document: Document): ImageSurface {
  return {
    decode: (source) => decode(source),

    async encode(bitmap, width, height) {
      const canvas = document.createElement('canvas');

      canvas.width = width;
      canvas.height = height;

      draw(canvas.getContext('2d'), bitmap, width, height);

      return new Promise<Blob>((resolve, reject) => {
        canvas.toBlob(
          (blob) =>
            blob === null
              ? reject(new Error('This browser could not encode a JPEG.'))
              : resolve(blob),
          PREPARED_CONTENT_TYPE,
          JPEG_QUALITY,
        );
      });
    },
  };
}

function decode(source: Blob): Promise<ImageBitmap> {
  return createImageBitmap(source, { imageOrientation: 'from-image' });
}

function draw(
  context: OffscreenCanvasRenderingContext2D | CanvasRenderingContext2D | null,
  bitmap: ImageBitmap,
  width: number,
  height: number,
): void {
  if (context === null) {
    throw new Error('This browser has no 2d canvas context.');
  }

  context.drawImage(bitmap, 0, 0, width, height);
}

async function reEncode(
  source: Blob,
  surface: ImageSurface,
): Promise<{ blob: Blob; width: number; height: number } | null> {
  let bitmap: ImageBitmap;

  try {
    bitmap = await surface.decode(source);
  } catch {
    return null;
  }

  try {
    const { width, height } = targetSize(bitmap.width, bitmap.height);

    return { blob: await surface.encode(bitmap, width, height), width, height };
  } catch {
    return null;
  } finally {
    bitmap.close();
  }
}
