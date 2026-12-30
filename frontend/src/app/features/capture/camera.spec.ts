import { TestBed } from '@angular/core/testing';
import { Camera } from './camera';

function track(capabilities: { torch?: boolean } | undefined): MediaStreamTrack & {
  applied: MediaTrackConstraints[];
  stopped: number;
} {
  const applied: MediaTrackConstraints[] = [];

  return {
    applied,
    stopped: 0,
    getCapabilities: capabilities === undefined ? undefined : () => capabilities,
    applyConstraints(constraints: MediaTrackConstraints) {
      applied.push(constraints);
      return Promise.resolve();
    },
    stop(): void {
      (this as unknown as { stopped: number }).stopped += 1;
    },
  } as unknown as MediaStreamTrack & { applied: MediaTrackConstraints[]; stopped: number };
}

function stream(video: MediaStreamTrack): MediaStream {
  return {
    getVideoTracks: () => [video],
    getTracks: () => [video],
  } as unknown as MediaStream;
}

function installMediaDevices(getUserMedia: MediaDevices['getUserMedia'] | null): void {
  if (getUserMedia === null) {
    delete (navigator as unknown as Record<string, unknown>)['mediaDevices'];
    return;
  }

  Object.defineProperty(navigator, 'mediaDevices', {
    configurable: true,
    value: { getUserMedia },
  });
}

describe('the camera', () => {
  let camera: Camera;

  beforeEach(() => {
    TestBed.configureTestingModule({});
    camera = TestBed.inject(Camera);
  });

  afterEach(() => installMediaDevices(null));

  it('reports no camera where the browser has no `getUserMedia`', () => {
    expect(camera.supported()).toBe(false);
  });

  it('refuses to open one rather than throwing an undefined', async () => {
    await expect(camera.open()).rejects.toThrow('This browser cannot open a camera.');
  });

  it('asks for the rear camera without demanding one', async () => {
    let asked: MediaStreamConstraints | undefined;

    installMediaDevices((constraints) => {
      asked = constraints;
      return Promise.resolve(stream(track(undefined)));
    });

    await camera.open();

    const video = asked?.video as MediaTrackConstraints;

    expect(camera.supported()).toBe(true);
    expect(video.facingMode).toEqual({ ideal: 'environment' });
    expect(asked?.audio).toBe(false);
  });

  it('reports no lamp when the camera does not offer one', async () => {
    installMediaDevices(() => Promise.resolve(stream(track({}))));

    expect((await camera.open()).torchSupported).toBe(false);
  });

  it('reports a lamp when it does, and switches it through the track', async () => {
    const video = track({ torch: true });

    installMediaDevices(() => Promise.resolve(stream(video)));

    const session = await camera.open();
    await session.setTorch(true);

    expect(session.torchSupported).toBe(true);
    expect(video.applied).toEqual([{ advanced: [{ torch: true }] }]);
  });

  it('stops every track when the session ends', async () => {
    const video = track(undefined);

    installMediaDevices(() => Promise.resolve(stream(video)));

    (await camera.open()).stop();

    expect(video.stopped).toBe(1);
  });

  it('will not photograph a video that has no frame yet', async () => {
    await expect(
      camera.grab({ videoWidth: 0, videoHeight: 0 } as HTMLVideoElement),
    ).rejects.toThrow('The camera has no frame to photograph yet.');
  });
});
