import { TestBed } from '@angular/core/testing';
import { AccessTokenStore } from './access-token-store';
import { AuthSessionResponse } from './auth.models';

const session: AuthSessionResponse = {
  accessToken: 'header.payload.signature',
  expiresAtUtc: '2026-07-31T10:15:00+00:00',
  userId: '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
  email: 'user@example.com',
  roles: ['User'],
};

describe('AccessTokenStore', () => {
  let store: AccessTokenStore;

  beforeEach(() => {
    TestBed.configureTestingModule({});
    store = TestBed.inject(AccessTokenStore);
    localStorage.clear();
    sessionStorage.clear();
  });

  it('starts with no session', () => {
    expect(store.isAuthenticated()).toBe(false);
    expect(store.accessToken()).toBeNull();
    expect(store.expiresAtUtc()).toBeNull();
    expect(store.user()).toBeNull();
    expect(store.isAdmin()).toBe(false);
  });

  it('accepts a session and exposes the token, its expiry, and the user', () => {
    const user = store.accept(session);

    expect(user).toEqual({
      userId: session.userId,
      email: session.email,
      roles: ['User'],
    });
    expect(store.isAuthenticated()).toBe(true);
    expect(store.accessToken()).toBe(session.accessToken);
    expect(store.expiresAtUtc()?.toISOString()).toBe('2026-07-31T10:15:00.000Z');
    expect(store.user()).toEqual(user);
  });

  it('persists nothing — not in localStorage, sessionStorage, or a cookie', () => {
    store.accept(session);

    expect(localStorage.length).toBe(0);
    expect(sessionStorage.length).toBe(0);
    expect(document.cookie).not.toContain(session.accessToken);
  });

  it('reads roles for rendering, and does not invent one', () => {
    store.accept({ ...session, roles: ['User', 'Admin'] });

    expect(store.hasRole('Admin')).toBe(true);
    expect(store.hasRole('User')).toBe(true);
    expect(store.isAdmin()).toBe(true);
    expect(store.hasRole('Auditor')).toBe(false);
  });

  it('does not treat an ordinary user as an admin', () => {
    store.accept(session);

    expect(store.isAdmin()).toBe(false);
  });

  it('copies the role list rather than aliasing the response', () => {
    const roles = ['User'];
    store.accept({ ...session, roles });

    roles.push('Admin');

    expect(store.isAdmin()).toBe(false);
  });

  it('forgets everything when cleared', () => {
    store.accept(session);

    store.clear();

    expect(store.isAuthenticated()).toBe(false);
    expect(store.accessToken()).toBeNull();
    expect(store.user()).toBeNull();
  });

  it('still reports a session when the token has expired', () => {
    store.accept({ ...session, expiresAtUtc: '2000-01-01T00:00:00+00:00' });

    expect(store.isAuthenticated()).toBe(true);
    expect(store.accessToken()).toBe(session.accessToken);
  });
});
