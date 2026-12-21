import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { Login } from './login';

describe('Login page', () => {
  let fixture: ComponentFixture<Login>;
  let http: HttpTestingController;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [Login],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    fixture = TestBed.createComponent(Login);
    document.body.appendChild(fixture.nativeElement);
    await fixture.whenStable();
  });

  afterEach(() => {
    (fixture.nativeElement as HTMLElement).remove();
    http.verify();
  });

  const el = () => fixture.nativeElement as HTMLElement;

  function type(id: string, value: string): void {
    const input = el().querySelector<HTMLInputElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  /** Lets the async submit handler finish after a response is flushed. */
  async function settle(): Promise<void> {
    await new Promise((resolve) => setTimeout(resolve, 0));
    await fixture.whenStable();
  }

  async function submit(): Promise<void> {
    el().querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  }

  it('labels both fields and sets autocomplete for password managers', () => {
    expect(el().querySelector('label[for="email"]')).toBeTruthy();
    expect(el().querySelector('label[for="password"]')).toBeTruthy();
    expect(el().querySelector('#email')?.getAttribute('autocomplete')).toBe('username');
    expect(el().querySelector('#password')?.getAttribute('autocomplete')).toBe('current-password');
  });

  it('lists missing fields in a focused error summary and marks the fields', async () => {
    await submit();

    const summary = el().querySelector<HTMLElement>('.error-summary')!;
    expect(summary.getAttribute('role')).toBe('alert');
    expect(summary.textContent).toContain('Enter your email address');
    expect(summary.textContent).toContain('Enter your password');
    expect(document.activeElement).toBe(summary);

    const email = el().querySelector('#email')!;
    expect(email.getAttribute('aria-invalid')).toBe('true');
    expect(email.getAttribute('aria-describedby')).toBe('email-error');
    expect(el().querySelector('#email-error')?.textContent).toContain('Error:');
  });

  it('moves focus to the field when a summary link is followed', async () => {
    await submit();

    el().querySelector<HTMLAnchorElement>('.error-summary a[href="#password"]')!.click();

    expect(document.activeElement?.id).toBe('password');
  });

  it('shows the server message and clears the password after a failed sign-in', async () => {
    type('email', 'staff@demo.test');
    type('password', 'wrong');
    await submit();

    http
      .expectOne('/api/v1/auth/login')
      .flush(
        { title: 'Sign-in failed', detail: 'The email or password is incorrect.' },
        { status: 401, statusText: 'Unauthorized' },
      );
    await settle();

    expect(el().querySelector('.error-summary')?.textContent).toContain(
      'The email or password is incorrect.',
    );
    expect(el().querySelector<HTMLInputElement>('#password')!.value).toBe('');
    expect(navigate).not.toHaveBeenCalled();
  });

  it('returns to the requested page after signing in', async () => {
    fixture.componentRef.setInput('returnUrl', '/requests/7');
    type('email', 'staff@demo.test');
    type('password', 'correct-password');
    await submit();

    const req = http.expectOne('/api/v1/auth/login');
    expect(req.request.body).toEqual({ email: 'staff@demo.test', password: 'correct-password' });
    req.flush({ isAuthenticated: true, userName: 'staff@demo.test', roles: ['Staff'] });
    await settle();

    expect(navigate).toHaveBeenCalledWith('/requests/7');
  });

  it('ignores a return address on another site', async () => {
    fixture.componentRef.setInput('returnUrl', 'https://evil.example/');
    type('email', 'staff@demo.test');
    type('password', 'correct-password');
    await submit();

    http
      .expectOne('/api/v1/auth/login')
      .flush({ isAuthenticated: true, userName: 'staff@demo.test', roles: ['Staff'] });
    await settle();

    expect(navigate).toHaveBeenCalledWith('/requests');
  });
});
