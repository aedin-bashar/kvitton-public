import { TestBed } from '@angular/core/testing';
import { CaptureCoordination } from './capture-coordination';

describe('capture upload coordination', () => {
  it('does not let delayed cleanup of a previous view release the new view', () => {
    const coordination = TestBed.inject(CaptureCoordination);
    const previous = Symbol('previous'),
      current = Symbol('current');
    coordination.hold('shot', previous);
    coordination.hold('shot', current);
    coordination.release('shot', previous);
    expect(coordination.claim('shot')).toBe(false);
    coordination.release('shot', current);
    expect(coordination.claim('shot')).toBe(true);
    expect(coordination.claim('shot')).toBe(false);
    expect(coordination.hold('shot', current)).toBe(false);
    coordination.finish('shot');
    expect(coordination.hold('shot', current)).toBe(true);
  });
});
