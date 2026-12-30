import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import { DocumentCorners, detectDocument, rectifyDocument } from './document-geometry';

export interface DocumentSource {
  readonly width: number;
  readonly height: number;
  readonly image: CanvasImageSource;
  close(): void;
}

@Injectable({ providedIn: 'root' })
export class DocumentImage {
  private readonly document = inject(DOCUMENT);

  async open(blob: Blob): Promise<DocumentSource> {
    if (blob.size > 20_000_000) throw new Error('large');
    let source: DocumentSource;
    if (typeof createImageBitmap === 'function') {
      try {
        const bitmap = await createImageBitmap(blob, { imageOrientation: 'from-image' });
        source = {
          image: bitmap,
          width: bitmap.width,
          height: bitmap.height,
          close: () => bitmap.close(),
        };
      } catch {
        source = await this.openImage(blob);
      }
    } else source = await this.openImage(blob);
    if (source.width * source.height > 20_000_000 || source.width < 2 || source.height < 2) {
      source.close();
      throw new Error('large');
    }
    return source;
  }

  oriented(source: DocumentSource, turns: number): HTMLCanvasElement {
    const odd = turns % 2 !== 0;
    const canvas = this.canvas(
      odd ? source.height : source.width,
      odd ? source.width : source.height,
    );
    const context = canvas.getContext('2d')!;
    context.fillStyle = '#fff';
    context.fillRect(0, 0, canvas.width, canvas.height);
    context.translate(canvas.width / 2, canvas.height / 2);
    context.rotate((turns * Math.PI) / 2);
    context.drawImage(source.image, -source.width / 2, -source.height / 2);
    return canvas;
  }

  detect(canvas: HTMLCanvasElement): DocumentCorners | null {
    const scale = Math.min(1, 480 / Math.max(canvas.width, canvas.height));
    const small = this.canvas(
      Math.max(16, Math.round(canvas.width * scale)),
      Math.max(16, Math.round(canvas.height * scale)),
    );
    const context = small.getContext('2d', { willReadFrequently: true })!;
    context.drawImage(canvas, 0, 0, small.width, small.height);
    return detectDocument(context.getImageData(0, 0, small.width, small.height));
  }

  async render(canvas: HTMLCanvasElement, corners: DocumentCorners): Promise<Blob> {
    const source = canvas
      .getContext('2d', { willReadFrequently: true })!
      .getImageData(0, 0, canvas.width, canvas.height);
    const result = await rectifyDocument(source, corners);
    const output = this.canvas(result.width, result.height);
    const context = output.getContext('2d')!;
    const pixels = context.createImageData(result.width, result.height);
    pixels.data.set(result.data);
    context.putImageData(pixels, 0, 0);
    return this.blob(output);
  }

  preview(canvas: HTMLCanvasElement): Promise<Blob> {
    const scale = Math.min(1, 1600 / Math.max(canvas.width, canvas.height));
    const small = this.canvas(Math.round(canvas.width * scale), Math.round(canvas.height * scale));
    small.getContext('2d')!.drawImage(canvas, 0, 0, small.width, small.height);
    return this.blob(small);
  }

  blob(canvas: HTMLCanvasElement): Promise<Blob> {
    return new Promise((resolve, reject) =>
      canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error('encode'))), 'image/png'),
    );
  }

  private canvas(width: number, height: number): HTMLCanvasElement {
    const canvas = this.document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    return canvas;
  }

  private async openImage(blob: Blob): Promise<DocumentSource> {
    const url = URL.createObjectURL(blob);
    const image = this.document.createElement('img');
    try {
      await new Promise<void>((resolve, reject) => {
        image.onload = () => resolve();
        image.onerror = () => reject(new Error('decode'));
        image.src = url;
      });
      return {
        image,
        width: image.naturalWidth,
        height: image.naturalHeight,
        close: () => URL.revokeObjectURL(url),
      };
    } catch (error) {
      URL.revokeObjectURL(url);
      throw error;
    }
  }
}
