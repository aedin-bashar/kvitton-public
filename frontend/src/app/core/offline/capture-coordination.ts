import { Injectable, signal } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class CaptureCoordination {
  private readonly held = new Map<string, Set<symbol>>();
  private readonly defaultOwner = Symbol('capture');
  private readonly sending = signal<ReadonlySet<string>>(new Set());
  isSending(id: string): boolean {
    return this.sending().has(id);
  }
  hold(id: string, owner = this.defaultOwner): boolean {
    if (this.isSending(id)) return false;
    const owners = this.held.get(id) ?? new Set<symbol>();
    owners.add(owner);
    this.held.set(id, owners);
    return true;
  }
  release(id: string, owner = this.defaultOwner): void {
    const owners = this.held.get(id);
    owners?.delete(owner);
    if (!owners?.size) this.held.delete(id);
  }
  claim(id: string): boolean {
    if (this.held.has(id) || this.isSending(id)) return false;
    this.sending.update((current) => new Set([...current, id]));
    return true;
  }
  finish(id: string): void {
    this.sending.update((current) => new Set([...current].filter((value) => value !== id)));
  }
}
