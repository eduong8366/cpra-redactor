import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { AuthService } from './core/auth.service';

describe('App shell', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
  });

  function render(): HTMLElement {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  async function signIn(roles: string[]): Promise<void> {
    const auth = TestBed.inject(AuthService);
    const http = TestBed.inject(HttpTestingController);
    const done = auth.init();
    http.expectOne('/api/v1/auth/antiforgery').flush(null);
    await Promise.resolve();
    http
      .expectOne('/api/v1/auth/me')
      .flush({ isAuthenticated: true, userName: 'supervisor@demo.test', roles });
    await done;
  }

  it('provides a skip link as the first focusable element', () => {
    const el = render();
    const first = el.querySelector('a, button');
    expect(first?.textContent).toContain('Skip to main content');
    expect(first?.getAttribute('href')).toBe('#main-content');
  });

  it('has banner, navigation, main and contentinfo landmarks', () => {
    const el = render();
    expect(el.querySelector('header')).toBeTruthy();
    expect(el.querySelector('nav[aria-label="Primary"]')).toBeTruthy();
    expect(el.querySelector('main#main-content')).toBeTruthy();
    expect(el.querySelector('footer')).toBeTruthy();
  });

  it('moves focus to main when the skip link is activated', () => {
    const el = render();
    document.body.appendChild(el);
    (el.querySelector('.skip-link') as HTMLAnchorElement).click();
    expect(document.activeElement?.id).toBe('main-content');
    el.remove();
  });

  it('always shows the not-legal-advice notice', () => {
    expect(render().textContent).toContain('not legal advice');
  });

  it('offers sign-in and hides protected links when signed out', () => {
    const el = render();
    expect(el.querySelector('.account')?.textContent).toContain('Sign in');
    expect(el.textContent).not.toContain('Requests');
    expect(el.textContent).not.toContain('Audit log');
  });

  it('shows the user, role and audit link to a supervisor', async () => {
    await signIn(['Supervisor']);
    const el = render();
    expect(el.querySelector('.account')?.textContent).toContain('Signed in as');
    expect(el.querySelector('.account')?.textContent).toContain('Supervisor');
    expect(el.querySelector('nav')?.textContent).toContain('Audit log');
    expect(el.querySelector('.account button')?.textContent).toContain('Sign out');
  });

  it('hides the audit link from staff', async () => {
    await signIn(['Staff']);
    const el = render();
    expect(el.querySelector('nav')?.textContent).toContain('Requests');
    expect(el.querySelector('nav')?.textContent).not.toContain('Audit log');
  });
});
