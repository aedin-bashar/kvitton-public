import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';

export interface CameraSession {
  readonly stream: MediaStream;

  readonly torchSupported: boolean;

  setTorch(on: boolean): Promise<void>;

  stop(): void;
}

@Injectable({ providedIn: 'root' })
export class Camera {
  private readonly document = inject(DOCUMENT);

  supported(): boolean {
    return this.document.defaultView?.navigator.mediaDevices?.getUserMedia !== undefined;
  }

  async open(): Promise<CameraSession> {
    const media = this.document.defaultView?.navigator.mediaDevices;

    if (media === undefined) {
      throw new Error('This browser cannot open a camera.');
    }

    const stream = await media.getUserMedia({
      video: {
        facingMode: { ideal: 'environment' },
        width: { ideal: 2560 },
        height: { ideal: 1440 },
      },
      audio: false,
    });

    return session(stream);
  }

  async grab(video: HTMLVideoElement): Promise<Blob> {
    if (video.videoWidth === 0 || video.videoHeight === 0) {
      throw new Error('The camera has no frame to photograph yet.');
    }

    const canvas = this.document.createElement('canvas');

    canvas.width = video.videoWidth;
    canvas.height = video.videoHeight;

    const context = canvas.getContext('2d');

    if (context === null) {
      throw new Error('This browser cannot encode a frame.');
    }

    context.drawImage(video, 0, 0, canvas.width, canvas.height);

    return new Promise<Blob>((resolve, reject) => {
      canvas.toBlob(
        (blob) =>
          blob === null ? reject(new Error('The frame could not be encoded.')) : resolve(blob),
        'image/jpeg',
      );
    });
  }
}

function session(stream: MediaStream): CameraSession {
  const [track] = stream.getVideoTracks();
  const capabilities = track?.getCapabilities?.() as { torch?: boolean } | undefined;

  return {
    stream,
    torchSupported: capabilities?.torch === true,

    async setTorch(on: boolean): Promise<void> {
      await track.applyConstraints({
        advanced: [{ torch: on }] as unknown as MediaTrackConstraintSet[],
      });
    },

    stop(): void {
      for (const open of stream.getTracks()) {
        open.stop();
      }
    },
  };
}
