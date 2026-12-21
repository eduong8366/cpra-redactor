import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RecordsRequest } from '../../core/api-types';
import { RequestForm } from './request-form';

const existing: RecordsRequest = {
  id: 7,
  requestNumber: 'R-2026-00007',
  description: 'Emails about Elm Street.',
  receivedDate: '2026-12-01',
  status: 'Open',
  createdByUserId: 'u1',
  createdByUserName: 'staff@demo.test',
  createdAtUtc: '2026-12-01T17:00:00Z',
  updatedAtUtc: '2026-12-01T17:00:00Z',
  rowVersion: 'AAAAAAAAB9E=',
};

describe('Request form', () => {
  let fixture: ComponentFixture<RequestForm>;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [RequestForm],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(RequestForm);
    document.body.appendChild(fixture.nativeElement);
  });

  afterEach(() => {
    (fixture.nativeElement as HTMLElement).remove();
    http.verify();
  });

  const el = () => fixture.nativeElement as HTMLElement;

  function type(id: string, value: string): void {
    const input = el().querySelector<HTMLInputElement | HTMLTextAreaElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  async function submit(): Promise<void> {
    el().querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  }

  async function openExisting(): Promise<void> {
    fixture.componentRef.setInput('id', '7');
    await fixture.whenStable();
    http.expectOne('/api/v1/requests/7').flush(existing);
    await fixture.whenStable();
  }

  it('creates a request and opens it', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    await fixture.whenStable();
    type('description', '  Budget memos.  ');
    type('receivedDate', '2026-12-01');
    await submit();

    const req = http.expectOne('/api/v1/requests');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      description: '  Budget memos.  ',
      receivedDate: '2026-12-01',
    });
    req.flush({ ...existing, id: 9, requestNumber: 'R-2026-00009' });
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith(['/requests', 9], {
      state: { created: 'R-2026-00009' },
    });
  });

  it('checks required fields before sending anything', async () => {
    await fixture.whenStable();
    type('description', '   ');
    await submit();

    expect(el().querySelector('.error-summary')?.textContent).toContain('Enter a description');
    expect(el().querySelector('#description')?.getAttribute('aria-invalid')).toBe('true');
    http.expectNone('/api/v1/requests');
  });

  it('links the hint, counter and error to the description', async () => {
    await fixture.whenStable();
    type('description', '');
    await submit();

    const describedBy = el().querySelector('#description')?.getAttribute('aria-describedby');
    expect(describedBy).toBe('description-hint description-count description-error');
  });

  it('shows the server field errors next to the right fields', async () => {
    await fixture.whenStable();
    type('description', 'Records');
    await submit();

    http.expectOne('/api/v1/requests').flush(
      {
        title: 'Invalid',
        errors: { receivedDate: ['The received date cannot be in the future.'] },
      },
      { status: 400, statusText: 'Bad Request' },
    );
    await fixture.whenStable();

    expect(el().querySelector('#receivedDate-error')?.textContent).toContain(
      'cannot be in the future',
    );
  });

  it('sends the row version with an edit and confirms the save in a live region', async () => {
    await openExisting();
    expect(el().querySelector('h1')?.textContent).toContain('R-2026-00007');

    type('description', 'Narrowed scope.');
    await submit();

    const req = http.expectOne('/api/v1/requests/7');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body.rowVersion).toBe('AAAAAAAAB9E=');
    req.flush({ ...existing, description: 'Narrowed scope.', rowVersion: 'AAAAAAAAB9I=' });
    await fixture.whenStable();

    const status = el().querySelector('.confirmation')!;
    expect(status.getAttribute('role')).toBe('status');
    expect(status.textContent).toContain('Changes to R-2026-00007 saved.');
  });

  it('explains a conflicting edit and reloads the latest version on request', async () => {
    await openExisting();
    type('description', 'My edit');
    await submit();

    http
      .expectOne('/api/v1/requests/7')
      .flush({ title: 'Conflict' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(el().querySelector('.error-summary')?.textContent).toContain('Someone else changed');
    const reload = Array.from(el().querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Load the latest version'),
    )!;
    reload.click();
    await fixture.whenStable();

    http
      .expectOne('/api/v1/requests/7')
      .flush({ ...existing, description: 'Their edit', rowVersion: 'AAAAAAAAB9M=' });
    await fixture.whenStable();

    expect(el().querySelector<HTMLTextAreaElement>('#description')!.value).toBe('Their edit');
    expect(el().querySelector('.error-summary')).toBeNull();
  });

  it('says so when the request does not exist', async () => {
    fixture.componentRef.setInput('id', '404');
    await fixture.whenStable();
    http
      .expectOne('/api/v1/requests/404')
      .flush({ title: 'Not found' }, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();

    expect(el().querySelector('[role="alert"]')?.textContent).toContain('does not exist');
  });
});
