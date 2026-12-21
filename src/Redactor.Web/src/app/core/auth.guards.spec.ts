import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  provideRouter,
  Router,
  RouterStateSnapshot,
  UrlTree,
} from '@angular/router';
import { authGuard, supervisorGuard } from './auth.guards';
import { AuthService } from './auth.service';

describe('route guards', () => {
  const state = { url: '/audit?requestId=3' } as RouterStateSnapshot;
  const route = {} as ActivatedRouteSnapshot;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
  });

  async function signInAs(roles: string[]): Promise<void> {
    const http = TestBed.inject(HttpTestingController);
    const done = TestBed.inject(AuthService).init();
    http.expectOne('/api/v1/auth/antiforgery').flush(null);
    await Promise.resolve();
    http.expectOne('/api/v1/auth/me').flush({ isAuthenticated: true, userName: 'u', roles });
    await done;
  }

  function run(guard: typeof authGuard): string | true {
    const result = TestBed.runInInjectionContext(() => guard(route, state));
    return result instanceof UrlTree
      ? TestBed.inject(Router).serializeUrl(result)
      : (result as true);
  }

  it('sends anonymous users to sign in and back', () => {
    expect(run(authGuard)).toBe('/login?returnUrl=%2Faudit%3FrequestId%3D3');
    expect(run(supervisorGuard)).toBe('/login?returnUrl=%2Faudit%3FrequestId%3D3');
  });

  it('lets staff in to staff pages but not supervisor pages', async () => {
    await signInAs(['Staff']);
    expect(run(authGuard)).toBe(true);
    expect(run(supervisorGuard)).toBe('/forbidden');
  });

  it('lets supervisors in to supervisor pages', async () => {
    await signInAs(['Supervisor']);
    expect(run(supervisorGuard)).toBe(true);
  });
});
