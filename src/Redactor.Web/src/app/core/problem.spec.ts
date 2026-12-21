import { HttpErrorResponse } from '@angular/common/http';
import { safeReturnUrl, toProblem } from './problem';

describe('safeReturnUrl', () => {
  it.each([
    ['/requests/4', '/requests/4'],
    ['/audit?requestId=2', '/audit?requestId=2'],
    [undefined, '/requests'],
    ['', '/requests'],
    ['https://evil.example', '/requests'],
    ['//evil.example', '/requests'],
    ['/\\evil.example', '/requests'],
    ['javascript:alert(1)', '/requests'],
  ])('maps %s to %s', (input, expected) => {
    expect(safeReturnUrl(input)).toBe(expected);
  });
});

describe('toProblem', () => {
  it('reads title, detail and field errors from ProblemDetails', () => {
    const problem = toProblem(
      new HttpErrorResponse({
        status: 400,
        error: { title: 'Invalid', detail: 'Fix it', errors: { description: ['Required'] } },
      }),
    );
    expect(problem).toEqual({
      status: 400,
      title: 'Invalid',
      detail: 'Fix it',
      fieldErrors: { description: ['Required'] },
    });
  });

  it('explains a network failure', () => {
    expect(toProblem(new HttpErrorResponse({ status: 0 })).title).toContain('could not be reached');
  });
});
