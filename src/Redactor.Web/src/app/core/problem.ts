import { HttpErrorResponse } from '@angular/common/http';

/** A ProblemDetails response reduced to what the UI shows. */
export interface Problem {
  status: number;
  title: string;
  detail: string | null;
  /** Field errors keyed by camelCase field name. */
  fieldErrors: Record<string, string[]>;
}

export function toProblem(error: unknown): Problem {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) {
      return {
        status: 0,
        title: 'The server could not be reached',
        detail: 'Check your connection and try again.',
        fieldErrors: {},
      };
    }

    const body = (error.error ?? {}) as {
      title?: string;
      detail?: string;
      errors?: Record<string, string[]>;
    };
    return {
      status: error.status,
      title: body.title ?? 'Something went wrong',
      detail: body.detail ?? null,
      fieldErrors: body.errors ?? {},
    };
  }

  return { status: -1, title: 'Something went wrong', detail: null, fieldErrors: {} };
}

/** Accepts only same-site paths, so a crafted link cannot send the user to another site after sign-in. */
export function safeReturnUrl(value: string | null | undefined): string {
  if (!value || !value.startsWith('/') || value.startsWith('//') || value.startsWith('/\\')) {
    return '/requests';
  }
  return value;
}
