import {
  ImageSurface,
  JPEG_QUALITY,
  MAX_UPLOAD_WIDTH,
  PREPARED_CONTENT_TYPE,
  prepareImage,
  sha256Hex,
  targetSize,
} from './image-preparation';

const SHA256_OF_ABC = 'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad';

function bitmap(width: number, height: number): ImageBitmap & { closed: number } {
  return {
    width,
    height,
    closed: 0,
    close(): void {
      (this as { closed: number }).closed += 1;
    },
  } as ImageBitmap & { closed: number };
}

function surface(
  source: { width: number; height: number } | Error,
  encoded: Blob | Error = new Blob(['abc'], { type: PREPARED_CONTENT_TYPE }),
): ImageSurface & {
  readonly asked: { width: number; height: number }[];
  readonly decoded: () => ImageBitmap & { closed: number };
} {
  const asked: { width: number; height: number }[] = [];

  let decoded: (ImageBitmap & { closed: number }) | undefined;

  return {
    asked,
    decoded: () => decoded as ImageBitmap & { closed: number },

    async decode(): Promise<ImageBitmap> {
      if (source instanceof Error) {
        throw source;
      }

      decoded = bitmap(source.width, source.height);

      return decoded;
    },

    async encode(_: ImageBitmap, width: number, height: number): Promise<Blob> {
      asked.push({ width, height });

      if (encoded instanceof Error) {
        throw encoded;
      }

      return encoded;
    },
  };
}

describe('the size a photograph is drawn at', () => {
  it('is the spec §9.1 pair', () => {
    expect(MAX_UPLOAD_WIDTH).toBe(2000);
    expect(JPEG_QUALITY).toBe(0.85);
  });

  it('leaves a narrower photograph alone rather than enlarging it', () => {
    expect(targetSize(1024, 768)).toEqual({ width: 1024, height: 768 });
    expect(targetSize(256, 144)).toEqual({ width: 256, height: 144 });
  });

  it('leaves one that is exactly the limit alone', () => {
    expect(targetSize(2000, 3000)).toEqual({ width: 2000, height: 3000 });
  });

  it('bounds the width of a portrait photograph, keeping the height it implies', () => {
    expect(targetSize(3000, 4000)).toEqual({ width: 2000, height: 2667 });
  });

  it('bounds a landscape one the same way', () => {
    expect(targetSize(3992, 2992)).toEqual({ width: 2000, height: 1499 });
  });

  it('never rounds a very wide photograph down to no height at all', () => {
    expect(targetSize(100000, 3)).toEqual({ width: 2000, height: 1 });
  });
});

describe('hashing what will be uploaded', () => {
  it('is a lowercase hexadecimal SHA-256', async () => {
    expect(await sha256Hex(new Blob(['abc']))).toBe(SHA256_OF_ABC);
  });

  it('is the length the API parses', async () => {
    const hash = await sha256Hex(new Blob([new Uint8Array(4096)]));

    expect(hash).toMatch(/^[0-9a-f]{64}$/);
  });

  it('answers no hash rather than throwing where the browser has no WebCrypto', async () => {
    const crypto = globalThis.crypto;

    Object.defineProperty(globalThis, 'crypto', { configurable: true, value: undefined });

    try {
      expect(await sha256Hex(new Blob(['abc']))).toBeNull();
    } finally {
      Object.defineProperty(globalThis, 'crypto', { configurable: true, value: crypto });
    }
  });
});

describe('preparing a photograph', () => {
  it('downscales to the width the spec names and reports what came out', async () => {
    const canvas = surface({ width: 4000, height: 3000 });

    const prepared = await prepareImage(new Blob(['original']), canvas);

    expect(canvas.asked).toEqual([{ width: 2000, height: 1500 }]);
    expect(prepared.reEncoded).toBe(true);
    expect(prepared.width).toBe(2000);
    expect(prepared.height).toBe(1500);
  });

  it('hashes the bytes that came out, not the ones that went in', async () => {
    const prepared = await prepareImage(
      new Blob(['not this']),
      surface({ width: 800, height: 600 }),
    );

    expect(prepared.sha256).toBe(SHA256_OF_ABC);
    expect(await prepared.blob.text()).toBe('abc');
  });

  it('re-encodes a photograph that is already small enough to send', async () => {
    const canvas = surface({ width: 900, height: 1200 });
    const original = new Blob(['original']);

    const prepared = await prepareImage(original, canvas);

    expect(canvas.asked).toEqual([{ width: 900, height: 1200 }]);
    expect(prepared.reEncoded).toBe(true);
    expect(prepared.blob).not.toBe(original);
  });

  it('sends the original bytes where the browser cannot decode them', async () => {
    const heic = new Blob(['abc'], { type: 'image/heic' });

    const prepared = await prepareImage(heic, surface(new Error('unsupported format')));

    expect(prepared.blob).toBe(heic);
    expect(prepared.reEncoded).toBe(false);
    expect(prepared.width).toBeNull();
    expect(prepared.height).toBeNull();
    expect(prepared.sha256).toBe(SHA256_OF_ABC);
  });

  it('sends the original bytes where the encode fails too', async () => {
    const original = new Blob(['abc']);

    const prepared = await prepareImage(
      original,
      surface({ width: 4000, height: 3000 }, new Error('no 2d context')),
    );

    expect(prepared.blob).toBe(original);
    expect(prepared.reEncoded).toBe(false);
    expect(prepared.sha256).toBe(SHA256_OF_ABC);
  });

  it('closes the bitmap, including when the encode threw', async () => {
    const ok = surface({ width: 4000, height: 3000 });
    const failed = surface({ width: 4000, height: 3000 }, new Error('no 2d context'));

    await prepareImage(new Blob(['a']), ok);
    await prepareImage(new Blob(['a']), failed);

    expect(ok.decoded().closed).toBe(1);
    expect(failed.decoded().closed).toBe(1);
  });
});
