import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { CurrentUser } from './api-types';

const anonymous: CurrentUser = { isAuthenticated: false, userName: null, roles: [] };

/**
 * The signed-in user. The session itself is an HttpOnly cookie the app cannot read; this service
 * mirrors what the API reports. Antiforgery: the API sets an XSRF-TOKEN cookie that HttpClient
 * copies into the X-XSRF-TOKEN header on mutating requests.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly state = signal<CurrentUser>(anonymous);

  readonly user = this.state.asReadonly();
  readonly isAuthenticated = computed(() => this.state().isAuthenticated);
  readonly isSupervisor = computed(() => this.state().roles.includes('Supervisor'));

  /** Runs once at startup, before the first route is resolved. */
  async init(): Promise<void> {
    try {
      await firstValueFrom(this.http.get('/api/v1/auth/antiforgery'));
      this.state.set(await firstValueFrom(this.http.get<CurrentUser>('/api/v1/auth/me')));
    } catch {
      // The API is unreachable. The app still renders; the status page explains the problem.
      this.state.set(anonymous);
    }
  }

  async login(email: string, password: string): Promise<CurrentUser> {
    const user = await firstValueFrom(
      this.http.post<CurrentUser>('/api/v1/auth/login', { email, password }),
    );
    this.state.set(user);
    return user;
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post('/api/v1/auth/logout', null));
    } finally {
      this.state.set(anonymous);
    }
  }

  /** The API answered 401: the session expired or was ended elsewhere. */
  clear(): void {
    this.state.set(anonymous);
  }
}
