import { computed, Injectable, signal } from '@angular/core';
import { AuthenticatedUser, AuthSessionResponse, KvittonRole } from './auth.models';

interface StoredSession {
  readonly accessToken: string;
  readonly expiresAtUtc: Date;
  readonly user: AuthenticatedUser;
}

@Injectable({ providedIn: 'root' })
export class AccessTokenStore {
  private readonly session = signal<StoredSession | null>(null);

  readonly accessToken = computed(() => this.session()?.accessToken ?? null);

  readonly expiresAtUtc = computed(() => this.session()?.expiresAtUtc ?? null);

  readonly user = computed<AuthenticatedUser | null>(() => this.session()?.user ?? null);

  readonly isAuthenticated = computed(() => this.session() !== null);

  readonly isAdmin = computed(() => this.hasRole(KvittonRole.Admin));

  hasRole(role: string): boolean {
    return this.session()?.user.roles.includes(role) ?? false;
  }

  accept(response: AuthSessionResponse): AuthenticatedUser {
    const user: AuthenticatedUser = {
      userId: response.userId,
      email: response.email,
      roles: [...response.roles],
    };

    this.session.set({
      accessToken: response.accessToken,
      expiresAtUtc: new Date(response.expiresAtUtc),
      user,
    });

    return user;
  }

  clear(): void {
    this.session.set(null);
  }
}
