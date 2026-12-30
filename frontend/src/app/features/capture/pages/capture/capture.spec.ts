import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { Connectivity } from '../../../../core/offline/connectivity';
import { AutoUpload } from '../../auto-upload';
import { Camera } from '../../camera';
import { Capture } from './capture';

describe('the capture view', () => {
  const online = signal(true);
  const sent: Blob[] = [];

  beforeEach(() => {
    online.set(true);
    sent.length = 0;

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: Connectivity, useValue: { online } },
        { provide: Camera, useValue: { supported: () => false } },
        {
          provide: AutoUpload,
          useValue: {
            storageFailed: signal(false),
            waiting: signal(1),
            busy: signal(false).asReadonly(),
            add: async (blob: Blob) => void sent.push(blob),
            addFiles: (files: readonly File[]) => {
              files.forEach((file) => sent.push(file));
              return { accepted: files.length, rejected: 0 };
            },
          },
        },
      ],
    });
  });

  async function render(): Promise<ComponentFixture<Capture>> {
    const fixture = TestBed.createComponent(Capture);
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  it('offers the system camera and the photo library when there is no live camera', async () => {
    const fixture = await render();
    const inputs = (fixture.nativeElement as HTMLElement).querySelectorAll('input[type="file"]');

    expect(inputs.length).toBe(2);
  });

  it('returns immediately after selection without a Done step', async () => {
    const fixture = await render();
    const input = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(
      'input[multiple]',
    )!;
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    const file = new File([new Uint8Array(4)], 'kvitto.jpg', { type: 'image/jpeg' });

    Object.defineProperty(input, 'files', { value: [file] });
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();

    expect(sent).toEqual([file]);
    expect(navigate).toHaveBeenCalledWith('/receipts', { replaceUrl: true });
  });

  it('queues offline and opens receipts on reconnect without another tap', async () => {
    online.set(false);
    const fixture = await render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    const input = fixture.nativeElement.querySelector('input[multiple]');
    const file = new File(['image'], 'photo.jpg', { type: 'image/jpeg' });
    Object.defineProperty(input, 'files', { value: [file] });
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(sent).toEqual([file]);
    expect(navigate).not.toHaveBeenCalled();
    expect(fixture.nativeElement.textContent).toContain('Väntar på uppladdning (1)');
    online.set(true);
    fixture.detectChanges();
    expect(navigate).toHaveBeenCalledExactlyOnceWith('/receipts', { replaceUrl: true });
  });

  it('closes to the receipt list', async () => {
    const fixture = await render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);

    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('button')!.click();

    expect(navigate).toHaveBeenCalledWith('/receipts');
  });
});
