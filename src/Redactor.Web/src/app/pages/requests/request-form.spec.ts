import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, computed, input, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import {
  DeadlinePreview,
  RecordsRequest,
  RequestDeadline,
  RequestDeadlinePreview,
} from '../../core/api-types';
import { AuthService } from '../../core/auth.service';
import { RequestDocuments } from './request-documents';
import { RequestForm } from './request-form';

/** Stands in for the documents section, which has its own spec. */
@Component({ selector: 'app-request-documents', template: '' })
class RequestDocumentsStub {
  readonly requestId = input.required<number>();
}

const deadline: RequestDeadline = {
  ruleCode: 'CPRA-AB1821',
  dayType: 'Business',
  citation: 'Gov. Code §7922.535, as amended by AB 1821 (2026)',
  determinationDueDate: '2027-02-01',
  extendedDueDate: null,
  extensionReason: null,
  extendedOn: null,
  dueDate: '2027-02-01',
  daysRemaining: 12,
};

const existing: RecordsRequest = {
  id: 7,
  requestNumber: 'R-2027-00007',
  description: 'Emails about Elm Street.',
  receivedDate: '2026-12-15',
  status: 'Open',
  createdByUserId: 'u1',
  createdByUserName: 'staff@demo.test',
  createdAtUtc: '2027-01-15T17:00:00Z',
  updatedAtUtc: '2027-01-15T17:00:00Z',
  rowVersion: 'AAAAAAAAB9E=',
  deadline,
};

const calculation: DeadlinePreview = {
  rule: {
    id: 2,
    code: 'CPRA-AB1821',
    effectiveFrom: '2027-01-01',
    initialDays: 10,
    extensionDays: 14,
    dayType: 'Business',
    citation: 'Gov. Code §7922.535, as amended by AB 1821 (2026)',
    notes: null,
  },
  receivedDate: '2027-01-15',
  determinationDueDate: '2027-02-01',
  dueIfExtended: '2027-02-23',
  holidaysSkipped: [
    { date: '2027-01-18', name: 'Martin Luther King Jr. Day' },
    { date: '2027-02-12', name: 'Lincoln Day' },
  ],
};

const extendable: RequestDeadlinePreview = {
  requestId: 7,
  calculation,
  determinationDueDate: '2027-02-01',
  extendedDueDate: null,
  canExtend: true,
  cannotExtendReason: null,
};

describe('Request form', () => {
  let fixture: ComponentFixture<RequestForm>;
  let http: HttpTestingController;
  const supervisor = signal(false);

  beforeEach(() => {
    supervisor.set(false);
    TestBed.configureTestingModule({
      imports: [RequestForm],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: { isSupervisor: computed(() => supervisor()) } },
      ],
    });
    TestBed.overrideComponent(RequestForm, {
      remove: { imports: [RequestDocuments] },
      add: { imports: [RequestDocumentsStub] },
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
  const isPreview = (r: { url: string }) => r.url === '/api/v1/deadlines/preview';

  function type(id: string, value: string): void {
    const input = el().querySelector<HTMLInputElement | HTMLTextAreaElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  function choose(id: string, value: string): void {
    const select = el().querySelector<HTMLSelectElement>(`#${id}`)!;
    select.value = value;
    select.dispatchEvent(new Event('change'));
  }

  function button(text: string): HTMLButtonElement {
    return Array.from(el().querySelectorAll('button')).find((b) => b.textContent?.includes(text))!;
  }

  /** Answers every pending deadline preview (one per received date the form has shown). */
  async function flushPreviews(preview: DeadlinePreview = calculation): Promise<void> {
    await fixture.whenStable();
    for (const req of http.match(isPreview)) {
      if (!req.cancelled) {
        req.flush(preview);
      }
    }
    await fixture.whenStable();
  }

  async function submit(selector = 'form'): Promise<void> {
    el().querySelector(selector)!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  }

  async function openExisting(
    request: RecordsRequest = existing,
    preview: RequestDeadlinePreview = extendable,
  ): Promise<void> {
    fixture.componentRef.setInput('id', String(request.id));
    await fixture.whenStable();
    http.expectOne(`/api/v1/requests/${request.id}`).flush(request);
    await fixture.whenStable();
    http.expectOne(`/api/v1/requests/${request.id}/deadline-preview`).flush(preview);
    await fixture.whenStable();
  }

  it('creates a request and opens it', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    await flushPreviews();
    type('description', '  Budget memos.  ');
    type('receivedDate', '2026-12-01');
    await flushPreviews();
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

  it('previews the deadline for the received date in a live region', async () => {
    await flushPreviews();
    type('receivedDate', '2026-12-15');
    await fixture.whenStable();

    const req = http.match(isPreview).at(-1)!;
    expect(req.request.params.get('receivedDate')).toBe('2026-12-15');
    req.flush(calculation);
    await fixture.whenStable();

    const region = el().querySelector('#deadline-preview')!;
    expect(region.getAttribute('aria-live')).toBe('polite');
    expect(region.textContent).toContain('Determination due Monday, February 1, 2027');
    expect(region.textContent).toContain('10 business days');
    expect(region.textContent).toContain('Tuesday, February 23, 2027');
    expect(region.textContent).toContain(
      'Martin Luther King Jr. Day (Jan 18), Lincoln Day (Feb 12).',
    );
    expect(el().querySelector('#receivedDate')?.getAttribute('aria-describedby')).toBe(
      'deadline-preview',
    );
  });

  it('does not ask for a preview of a future or incomplete date', async () => {
    await flushPreviews();
    type('receivedDate', '');
    type('receivedDate', '2999-01-01');
    await fixture.whenStable();

    http.expectNone(isPreview);
    expect(el().querySelector('#deadline-preview')?.textContent?.trim()).toBe('');
  });

  it('checks required fields before sending anything', async () => {
    await flushPreviews();
    type('description', '   ');
    await submit();

    expect(el().querySelector('.error-summary')?.textContent).toContain('Enter a description');
    expect(el().querySelector('#description')?.getAttribute('aria-invalid')).toBe('true');
    http.expectNone('/api/v1/requests');
  });

  it('links the hint, counter and error to the description', async () => {
    await flushPreviews();
    type('description', '');
    await submit();

    const describedBy = el().querySelector('#description')?.getAttribute('aria-describedby');
    expect(describedBy).toBe('description-hint description-count description-error');
  });

  it('shows the server field errors next to the right fields', async () => {
    await flushPreviews();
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
    expect(el().querySelector('#receivedDate')?.getAttribute('aria-describedby')).toBe(
      'receivedDate-error deadline-preview',
    );
  });

  it('sends the row version with an edit and confirms the save in a live region', async () => {
    await openExisting();
    expect(el().querySelector('h1')?.textContent).toContain('R-2027-00007');

    type('description', 'Narrowed scope.');
    await submit('form.form:not(.extension-form)');

    const req = http.expectOne('/api/v1/requests/7');
    expect(req.request.method).toBe('PUT');
    expect(req.request.body.rowVersion).toBe('AAAAAAAAB9E=');
    req.flush({ ...existing, description: 'Narrowed scope.', rowVersion: 'AAAAAAAAB9I=' });
    await fixture.whenStable();
    http.expectOne('/api/v1/requests/7/deadline-preview').flush(extendable);
    await fixture.whenStable();

    const status = el().querySelector('.confirmation')!;
    expect(status.getAttribute('role')).toBe('status');
    expect(status.textContent).toContain('Changes to R-2027-00007 saved.');
    http.expectNone(isPreview);
  });

  it('explains a conflicting edit and reloads the latest version on request', async () => {
    await openExisting();
    type('description', 'My edit');
    await submit('form.form:not(.extension-form)');

    http
      .expectOne('/api/v1/requests/7')
      .flush({ title: 'Conflict' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(el().querySelector('.error-summary')?.textContent).toContain('Someone else changed');
    button('Load the latest version').click();
    await fixture.whenStable();

    http
      .expectOne('/api/v1/requests/7')
      .flush({ ...existing, description: 'Their edit', rowVersion: 'AAAAAAAAB9M=' });
    await fixture.whenStable();
    http.expectOne('/api/v1/requests/7/deadline-preview').flush(extendable);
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

  it('shows the deadline with a text badge', async () => {
    await openExisting();

    const panel = el().querySelector('section.deadline-panel')!;
    expect(panel.querySelector('h2')?.textContent).toContain('Response deadline');
    expect(panel.textContent).toContain('Monday, February 1, 2027');
    expect(panel.textContent).toContain('12 days left');
    expect(panel.textContent).toContain('AB 1821');
  });

  it('tells staff that a supervisor can extend the deadline', async () => {
    await openExisting();

    expect(el().querySelector('.extension-form')).toBeNull();
    expect(el().querySelector('.deadline-panel')?.textContent).toContain(
      'a supervisor can extend this deadline to Tuesday, February 23, 2027',
    );
  });

  it('lets a supervisor extend the deadline and announces the new date', async () => {
    supervisor.set(true);
    await openExisting();

    const form = el().querySelector('.extension-form')!;
    expect(form.querySelector('legend')?.textContent).toContain('Extend the deadline');
    expect(form.textContent).toContain('Tuesday, February 23, 2027');

    choose('extensionReason', 'VoluminousRecords');
    await submit('.extension-form');

    const req = http.expectOne('/api/v1/requests/7/extension');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ reason: 'VoluminousRecords', rowVersion: 'AAAAAAAAB9E=' });
    req.flush({
      ...existing,
      rowVersion: 'AAAAAAAAB9J=',
      deadline: {
        ...deadline,
        extendedDueDate: '2027-02-23',
        extensionReason: 'VoluminousRecords',
        extendedOn: '2027-01-20',
        dueDate: '2027-02-23',
        daysRemaining: 34,
      },
    });
    await fixture.whenStable();
    http.expectOne('/api/v1/requests/7/deadline-preview').flush({
      ...extendable,
      extendedDueDate: '2027-02-23',
      canExtend: false,
      cannotExtendReason: 'This request has already been extended.',
    });
    await fixture.whenStable();

    expect(el().querySelector('.confirmation')?.textContent).toContain(
      'Deadline for R-2027-00007 extended to Tuesday, February 23, 2027.',
    );
    expect(el().querySelector('.extension-form')).toBeNull();
    const panel = el().querySelector('.deadline-panel')!;
    expect(panel.textContent).toContain('Extended to');
    expect(panel.textContent).toContain('A large number of separate records');
    expect(panel.textContent).not.toContain('already been extended');
  });

  it('asks for a reason before extending', async () => {
    supervisor.set(true);
    await openExisting();

    await submit('.extension-form');

    http.expectNone('/api/v1/requests/7/extension');
    expect(el().querySelector('.error-summary')?.textContent).toContain(
      'Choose the unusual circumstance',
    );
    expect(el().querySelector('#extensionReason')?.getAttribute('aria-describedby')).toBe(
      'extension-hint extensionReason-error',
    );
  });

  it('shows why the server refused an extension next to the reason', async () => {
    supervisor.set(true);
    await openExisting();
    choose('extensionReason', 'Consultation');
    await submit('.extension-form');

    http
      .expectOne('/api/v1/requests/7/extension')
      .flush(
        { title: 'Invalid', errors: { extension: ['The extension notice had to be sent by …'] } },
        { status: 400, statusText: 'Bad Request' },
      );
    await fixture.whenStable();

    expect(el().querySelector('#extensionReason-error')?.textContent).toContain(
      'had to be sent by',
    );
  });

  it('explains why a request can no longer be extended', async () => {
    supervisor.set(true);
    await openExisting(
      { ...existing, deadline: { ...deadline, daysRemaining: -3 } },
      {
        ...extendable,
        canExtend: false,
        cannotExtendReason: 'The extension notice had to be sent by the original deadline.',
      },
    );

    expect(el().querySelector('.extension-form')).toBeNull();
    const panel = el().querySelector('.deadline-panel')!;
    expect(panel.textContent).toContain('Overdue by 3 days');
    expect(panel.textContent).toContain('had to be sent by the original deadline');
  });
});
