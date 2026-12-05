import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiService, Role, User } from './api';

/** Session state. The auth cookie is HttpOnly, so the SPA only keeps the public user profile in memory. */
@Injectable({ providedIn: 'root' })
export class AuthStore {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  readonly user = signal<User | null>(null);
  readonly ready = signal(false);
  readonly isProfessional = computed(() => this.user()?.role === 'Professional');

  /** Restores the session from the cookie (called once at startup). */
  async restore(): Promise<void> {
    try {
      this.user.set(await firstValueFrom(this.api.me()));
    } catch {
      this.user.set(null);
    } finally {
      this.ready.set(true);
    }
  }

  async login(email: string, password: string): Promise<void> {
    this.user.set(await firstValueFrom(this.api.login(email, password)));
  }

  async register(email: string, password: string, fullName: string, role: Role): Promise<void> {
    this.user.set(await firstValueFrom(this.api.register(email, password, fullName, role)));
  }

  async logout(): Promise<void> {
    await firstValueFrom(this.api.logout()).catch(() => undefined);
    this.user.set(null);
    await this.router.navigateByUrl('/login');
  }
}

/** Requires a signed-in user. */
export const authGuard: CanActivateFn = async () => {
  const auth = inject(AuthStore);
  const router = inject(Router);
  if (!auth.ready()) {
    await auth.restore();
  }
  return auth.user() ? true : router.parseUrl('/login');
};

/** Requires a signed-in user with the given role; otherwise redirects home. */
export const roleGuard = (role: Role): CanActivateFn => async () => {
  const auth = inject(AuthStore);
  const router = inject(Router);
  if (!auth.ready()) {
    await auth.restore();
  }
  const user = auth.user();
  if (!user) {
    return router.parseUrl('/login');
  }
  return user.role === role ? true : router.parseUrl(user.role === 'Professional' ? '/dashboard' : '/');
};

/** Redirects already signed-in users away from login/register. */
export const guestGuard: CanActivateFn = async () => {
  const auth = inject(AuthStore);
  const router = inject(Router);
  if (!auth.ready()) {
    await auth.restore();
  }
  const u = auth.user();
  return u ? router.parseUrl(u.role === 'Professional' ? '/dashboard' : '/') : true;
};
