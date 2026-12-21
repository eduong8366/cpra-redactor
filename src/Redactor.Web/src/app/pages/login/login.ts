import { Component, computed, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { safeReturnUrl, toProblem } from '../../core/problem';
import { ErrorSummary, SummaryItem } from '../../shared/error-summary';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, ErrorSummary],
  templateUrl: './login.html',
})
export class Login {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /** Query parameters, bound by the router. */
  readonly returnUrl = input<string>();
  readonly expired = input<string>();

  protected readonly form = inject(FormBuilder).nonNullable.group({ email: '', password: '' });
  protected readonly errors = signal<SummaryItem[]>([]);
  protected readonly busy = signal(false);
  protected readonly sessionExpired = computed(() => this.expired() === '1');

  protected fieldError(field: 'email' | 'password'): string | null {
    return this.errors().find((e) => e.field === field)?.message ?? null;
  }

  protected async submit(): Promise<void> {
    if (this.busy()) {
      return;
    }

    const { email, password } = this.form.getRawValue();
    const missing: SummaryItem[] = [];
    if (!email.trim()) {
      missing.push({ field: 'email', message: 'Enter your email address' });
    }
    if (!password) {
      missing.push({ field: 'password', message: 'Enter your password' });
    }
    if (missing.length > 0) {
      this.errors.set(missing);
      return;
    }

    this.busy.set(true);
    try {
      await this.auth.login(email.trim(), password);
      await this.router.navigateByUrl(safeReturnUrl(this.returnUrl()));
    } catch (error) {
      const problem = toProblem(error);
      this.form.controls.password.reset();
      this.errors.set([{ field: 'email', message: problem.detail ?? problem.title }]);
    } finally {
      this.busy.set(false);
    }
  }
}
