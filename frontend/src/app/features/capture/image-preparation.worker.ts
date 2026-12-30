import { PrepareReply, PrepareRequest, offscreenSurface, prepareImage } from './image-preparation';

interface DedicatedWorker {
  addEventListener(type: 'message', listener: (event: MessageEvent<PrepareRequest>) => void): void;
  postMessage(reply: PrepareReply): void;
}

const worker = self as unknown as DedicatedWorker;

worker.addEventListener('message', (event: MessageEvent<PrepareRequest>) => {
  const { id, source } = event.data;

  void prepareImage(source, offscreenSurface).then((prepared) =>
    worker.postMessage({ id, prepared }),
  );
});
