import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { computed, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import {
  DocumentSummary,
  DocumentText,
  ReviewProgress,
  Suggestion,
  SuggestionDecision,
  SuggestionList,
  WorkflowState,
} from '../../core/api-types';
import { AuthService } from '../../core/auth.service';
import { DocumentView } from './document-view';
import { PageGeometry, PdfHandle, PdfRenderer } from './pdf-renderer';

/** A 612 x 792 point page, unrotated: y is flipped and every value becomes a fraction. */
function geometry(pageNumber: number): PageGeometry {
  return {
    pageNumber,
    toFraction: (x0, y0, x1, y1) => ({
      left: x0 / 612,
      top: (792 - y1) / 792,
      width: (x1 - x0) / 612,
      height: (y1 - y0) / 792,
    }),
    toPoints: (f) => ({
      x0: f.left * 612,
      y0: 792 - (f.top + f.height) * 792,
      x1: (f.left + f.width) * 612,
      y1: 792 - f.top * 792,
    }),
  };
}

const categories = [
  { code: 'PERSON_NAME', displayName: 'Name of a private person' },
  { code: 'MEDICAL', displayName: 'Medical information' },
];

const workflowState: WorkflowState = {
  documentId: 11,
  status: 'InReview',
  submittedByUserName: null,
  submittedAtUtc: null,
  pending: 1,
  canSubmit: false,
  canDecide: false,
  cannotApproveReason: null,
  canReturn: false,
  canExport: false,
  approvals: [],
  exports: [],
};

function summary(overrides: Partial<DocumentSummary> = {}): DocumentSummary {
  return {
    id: 11,
    requestId: 7,
    fileName: 'permit letter.pdf',
    sizeBytes: 48_000,
    pageCount: 3,
    status: 'ReadyForReview',
    failureReason: null,
    aiIncomplete: false,
    sha256: 'a'.repeat(64),
    uploadedByUserId: 'u1',
    uploadedByUserName: 'staff@demo.test',
    uploadedAtUtc: '2027-01-20T17:00:00Z',
    processedAtUtc: '2027-01-20T17:00:05Z',
    purgeAfterUtc: '2027-01-27T17:00:00Z',
    ...overrides,
  };
}

const text: DocumentText = {
  documentId: 11,
  text: 'Dear resident,\nYour permit is approved.\f\fPage three',
  pages: [
    { pageNumber: 1, width: 612, height: 792, rotation: 0, charStart: 0, charEnd: 39 },
    { pageNumber: 2, width: 612, height: 792, rotation: 0, charStart: 40, charEnd: 40 },
    { pageNumber: 3, width: 612, height: 792, rotation: 0, charStart: 41, charEnd: 51 },
  ],
  words: Array.from({ length: 8 }, (_, i) => ({
    pageNumber: 1,
    lineIndex: 0,
    charStart: i,
    charEnd: i + 1,
    x0: 0,
    y0: 0,
    x1: 1,
    y1: 1,
  })),
};

function suggestion(overrides: Partial<Suggestion> = {}): Suggestion {
  return {
    id: 1,
    category: 'PHONE',
    categoryName: 'Personal phone number',
    source: 'Rule',
    detectorId: 'rule:phone',
    charStart: 20,
    charEnd: 26,
    segments: [{ start: 20, end: 26 }],
    reason: 'Phone number format.',
    confidence: 0.8,
    status: 'Pending',
    decidedByUserName: null,
    decidedAtUtc: null,
    occurrenceGroupId: overrides.id ?? 1,
    occurrenceCount: 1,
    rowVersion: 'AAAAAAAAB9E=',
    regions: [{ pageNumber: 1, x0: 10, y0: 10, x1: 40, y1: 20 }],
    ...overrides,
  };
}

function progressOf(suggestions: Suggestion[]): ReviewProgress {
  const count = (status: Suggestion['status']) =>
    suggestions.filter((s) => s.status === status).length;
  return {
    total: suggestions.length,
    pending: count('Pending'),
    accepted: count('Accepted'),
    rejected: count('Rejected'),
  };
}

function suggestionList(
  suggestions: Suggestion[] = [],
  overrides: Partial<SuggestionList> = {},
): SuggestionList {
  const run = {
    id: 1,
    kind: 'Rules' as const,
    version: 'rules-1',
    startedAtUtc: '2027-01-20T17:00:04Z',
    completedAtUtc: '2027-01-20T17:00:05Z',
    suggestionCount: suggestions.length,
  };
  return {
    documentId: 11,
    documentStatus: 'ReadyForReview',
    canReview: true,
    progress: progressOf(suggestions),
    runs: [run],
    suggestions,
    ...overrides,
  };
}

describe('Document view', () => {
  let fixture: ComponentFixture<DocumentView>;
  let http: HttpTestingController;
  const supervisor = signal(false);
  const render = vi.fn<PdfHandle['render']>();
  const open = vi.fn<PdfRenderer['open']>();

  beforeEach(() => {
    localStorage.clear();
    supervisor.set(false);
    render.mockReset().mockImplementation((page) => Promise.resolve(geometry(page)));
    open.mockReset().mockResolvedValue({ pageCount: 3, render, destroy: () => Promise.resolve() });
    TestBed.configureTestingModule({
      imports: [DocumentView],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: { isSupervisor: computed(() => supervisor()) } },
        { provide: PdfRenderer, useValue: { open } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(DocumentView);
    document.body.appendChild(fixture.nativeElement);
  });

  afterEach(() => {
    (fixture.nativeElement as HTMLElement).remove();
    vi.useRealTimers();
    // Loaded whenever a document is open for review; most tests do not care about it.
    for (const request of http.match('/api/v1/categories')) {
      request.flush(categories);
    }
    // The approval panel loads its state once the suggestions are shown; it has its own tests.
    for (const request of http.match((r) => r.url.endsWith('/workflow'))) {
      request.flush(workflowState);
    }
    http.verify();
  });

  const el = () => fixture.nativeElement as HTMLElement;
  const status = () => el().querySelector('.confirmation')!.textContent!.trim();
  const fakeIntervals = () => vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });

  function button(label: string): HTMLButtonElement {
    return Array.from(el().querySelectorAll('button')).find((b) => b.textContent?.includes(label))!;
  }

  async function openDocument(doc: DocumentSummary = summary()): Promise<void> {
    fixture.componentRef.setInput('id', String(doc.id));
    await fixture.whenStable();
    http.expectOne(`/api/v1/documents/${doc.id}`).flush(doc);
    await fixture.whenStable();
  }

  async function openReady(list: SuggestionList = suggestionList()): Promise<void> {
    await openDocument();
    http.expectOne('/api/v1/documents/11/text').flush(text);
    http.expectOne('/api/v1/documents/11/suggestions').flush(list);
    await fixture.whenStable();
    for (const request of http.match('/api/v1/categories')) {
      request.flush(categories);
    }
    await fixture.whenStable();
  }

  it('shows the extracted text first, one section per page and one line per paragraph', async () => {
    await openReady();

    expect(el().querySelector('h1')!.textContent).toContain('permit letter.pdf');
    const pages = el().querySelectorAll('.text-page');
    expect(pages.length).toBe(3);
    expect(pages[0].querySelector('h3')!.textContent).toBe('Page 1');
    expect(
      Array.from(pages[0].querySelectorAll('.text-lines p')).map((p) => p.textContent),
    ).toEqual(['Dear resident,', 'Your permit is approved.']);
    expect(pages[1].textContent).toContain('This page has no text.');
    expect(el().textContent).toContain('8 words on 3 pages');
  });

  it('states the status in words and when the document will be deleted', async () => {
    await openReady();

    const meta = el().querySelector('.meta')!.textContent!;
    expect(meta).toContain('Ready for review');
    expect(meta).toContain('Deleted after');
    expect(meta).toContain('Jan 27, 2027');
  });

  it('renders page images with pdf.js only when asked, with page navigation', async () => {
    await openReady();
    expect(open).not.toHaveBeenCalled();

    const pagesRadio = el().querySelector<HTMLInputElement>('input[value="pages"]')!;
    pagesRadio.click();
    await fixture.whenStable();
    http.expectOne('/api/v1/documents/11/file').flush(new ArrayBuffer(8));
    await fixture.whenStable();
    await Promise.resolve();
    await fixture.whenStable();

    expect(open).toHaveBeenCalledOnce();
    expect(render).toHaveBeenLastCalledWith(1, expect.any(HTMLCanvasElement), expect.any(Number));
    const canvas = el().querySelector('canvas')!;
    expect(canvas.getAttribute('role')).toBe('img');
    expect(canvas.getAttribute('aria-label')).toContain('Page 1 of 3 of permit letter.pdf');
    expect(button('Previous page').getAttribute('aria-disabled')).toBe('true');

    button('Next page').click();
    await fixture.whenStable();

    expect(render).toHaveBeenLastCalledWith(2, expect.any(HTMLCanvasElement), expect.any(Number));
    expect(canvas.getAttribute('aria-label')).toContain('Page 2 of 3');
  });

  it('keeps the text available when the page images cannot be shown', async () => {
    open.mockRejectedValue(new Error('bad pdf'));
    await openReady();

    el().querySelector<HTMLInputElement>('input[value="pages"]')!.click();
    await fixture.whenStable();
    http.expectOne('/api/v1/documents/11/file').flush(new ArrayBuffer(8));
    await fixture.whenStable();
    await Promise.resolve();
    await fixture.whenStable();

    expect(el().querySelector('[role="alert"]')!.textContent).toContain(
      'The extracted text is still available.',
    );
  });

  it('waits for processing, then loads the text and announces it', async () => {
    fakeIntervals();
    await openDocument(summary({ status: 'Processing' }));
    http.expectNone('/api/v1/documents/11/text');
    expect(el().textContent).toContain('The text is being extracted.');

    await vi.advanceTimersByTimeAsync(2000);
    http.expectOne('/api/v1/documents/11').flush(summary());
    await fixture.whenStable();

    expect(status()).toBe('Text extracted: 3 pages.');
    http.expectOne('/api/v1/documents/11/text').flush(text);
    http.expectOne('/api/v1/documents/11/suggestions').flush(suggestionList());
    await fixture.whenStable();
    expect(el().querySelectorAll('.text-page').length).toBe(3);
  });

  it('explains a failure and lets the user process the document again', async () => {
    fakeIntervals();
    await openDocument(
      summary({ status: 'Failed', failureReason: 'The PDF could not be read. It may be damaged.' }),
    );
    http.expectNone('/api/v1/documents/11/suggestions');
    http.expectNone('/api/v1/documents/11/text');
    expect(el().textContent).toContain('The PDF could not be read. It may be damaged.');

    button('Process again').click();
    await fixture.whenStable();
    http
      .expectOne({ method: 'POST', url: '/api/v1/documents/11/reprocess' })
      .flush(summary({ status: 'Uploaded' }));
    await fixture.whenStable();

    expect(status()).toBe('permit letter.pdf queued for processing again.');
    expect(el().querySelector('.meta')!.textContent).toContain('Waiting to be processed');
    fixture.destroy();
  });

  // "permit" and "three" hold the same value as far as the server is concerned (one occurrence group).
  const permit = suggestion({ occurrenceCount: 2 });
  const approved = suggestion({
    id: 2,
    category: 'EMAIL',
    categoryName: 'Personal email address',
    charStart: 30,
    charEnd: 38,
    segments: [{ start: 30, end: 38 }],
    reason: 'Email address format.',
    confidence: 0.9,
    regions: [{ pageNumber: 1, x0: 100, y0: 700, x1: 160, y1: 712 }],
  });
  const three = suggestion({
    id: 3,
    occurrenceGroupId: 1,
    occurrenceCount: 2,
    charStart: 46,
    charEnd: 51,
    segments: [{ start: 46, end: 51 }],
    regions: [{ pageNumber: 3, x0: 50, y0: 600, x1: 90, y1: 612 }],
  });
  const review = () => suggestionList([permit, approved, three]);

  const options = () => Array.from(el().querySelectorAll<HTMLElement>('[role="option"]'));
  const optionText = (i: number) => options()[i].textContent!.replace(/\s+/g, ' ').trim();

  async function focusOption(i: number): Promise<void> {
    options()[i].focus();
    await fixture.whenStable();
  }

  async function press(key: string): Promise<void> {
    (document.activeElement as HTMLElement).dispatchEvent(
      new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }),
    );
    await fixture.whenStable();
  }

  function decision(
    updated: Suggestion[],
    progress: ReviewProgress,
    skipped = 0,
  ): SuggestionDecision {
    return { updated, skipped, documentStatus: 'InReview', progress };
  }

  async function showPages(): Promise<void> {
    el().querySelector<HTMLInputElement>('input[value="pages"]')!.click();
    await fixture.whenStable();
    http.expectOne('/api/v1/documents/11/file').flush(new ArrayBuffer(8));
    await settle();
  }

  async function settle(): Promise<void> {
    for (let i = 0; i < 3; i++) {
      await fixture.whenStable();
      await Promise.resolve();
    }
    await fixture.whenStable();
  }

  it('lists the suggestions with progress, and details of the selected one', async () => {
    await openReady(review());

    const panel = el().querySelector('.review-panel')!;
    expect(panel.querySelector('h2')!.textContent).toBe('Review suggestions');
    expect(panel.textContent).toContain('(rules-1)');
    expect(panel.querySelector('#review-progress-text')!.textContent).toBe(
      '0 of 3 decided: 0 accepted, 0 rejected.',
    );
    const progress = panel.querySelector('progress')!;
    expect([progress.max, progress.value]).toEqual([3, 0]);
    expect(options().length).toBe(3);
    expect(optionText(0)).toContain('permit');
    expect(optionText(0)).toContain('Page 1');
    expect(optionText(0)).toContain('Pending');
    expect(panel.textContent).toContain('Select a suggestion');

    await focusOption(0);

    const detail = el().querySelector('.review-detail')!;
    expect(detail.querySelector('h3')!.textContent!.trim()).toBe('Item 1: Personal phone number');
    expect(detail.textContent).toContain('Phone number format.');
    expect(detail.textContent).toContain('80%');
    expect(detail.textContent).toContain('Not decided yet.');
    expect(button('Accept all 2 occurrences')).toBeDefined();
    expect(button('Undo decision')).toBeUndefined();
  });

  it('accepts from the keyboard, announces progress and moves on to the next pending item', async () => {
    await openReady(review());
    await focusOption(0);

    await press('a');
    const req = http.expectOne({ method: 'PATCH', url: '/api/v1/suggestions/1' });
    expect(req.request.body).toEqual({ status: 'Accepted', rowVersion: 'AAAAAAAAB9E=' });
    req.flush(
      decision([{ ...permit, status: 'Accepted', decidedByUserName: 'staff@demo.test' }], {
        total: 3,
        pending: 2,
        accepted: 1,
        rejected: 0,
      }),
    );
    await fixture.whenStable();

    expect(status()).toBe('Accepted item 1. 2 of 3 pending. Now on item 2.');
    expect(document.activeElement).toBe(options()[1]);
    expect(optionText(0)).toContain('Accepted');
    expect(el().querySelector('#review-progress-text')!.textContent).toBe(
      '1 of 3 decided: 1 accepted, 0 rejected.',
    );
    expect(el().querySelector('.meta')!.textContent).toContain('In review');
  });

  it('rejects and undoes with the buttons', async () => {
    await openReady(review());
    await focusOption(1);

    button('Reject').click();
    await fixture.whenStable();
    http.expectOne({ method: 'PATCH', url: '/api/v1/suggestions/2' }).flush(
      decision([{ ...approved, status: 'Rejected' }], {
        total: 3,
        pending: 2,
        accepted: 0,
        rejected: 1,
      }),
    );
    await fixture.whenStable();
    expect(status()).toBe('Rejected item 2. 2 of 3 pending. Now on item 3.');

    await focusOption(1);
    expect(el().querySelector('.review-detail')!.textContent).toContain('Will be released.');
    button('Undo decision').click();
    await fixture.whenStable();
    const req = http.expectOne({ method: 'PATCH', url: '/api/v1/suggestions/2' });
    expect(req.request.body.status).toBe('Pending');
    req.flush(decision([approved], { total: 3, pending: 3, accepted: 0, rejected: 0 }));
    await fixture.whenStable();

    expect(status()).toBe('Item 2 is pending again. 3 of 3 pending.');
  });

  it('accepts all occurrences and says which rejections were kept', async () => {
    await openReady(review());
    await focusOption(0);

    button('Accept all 2 occurrences').click();
    await fixture.whenStable();
    const req = http.expectOne({
      method: 'POST',
      url: '/api/v1/suggestions/1/accept-all-occurrences',
    });
    expect(req.request.body).toEqual({ rowVersion: 'AAAAAAAAB9E=' });
    req.flush(
      decision(
        [
          { ...permit, status: 'Accepted' },
          { ...three, status: 'Rejected' },
        ],
        { total: 3, pending: 1, accepted: 1, rejected: 1 },
        1,
      ),
    );
    await fixture.whenStable();

    expect(status()).toBe(
      'Accepted 1 of 2 occurrences of item 1; 1 rejected occurrence was left as it was. 1 of 3 pending. Now on item 2.',
    );
  });

  it('says when every suggestion is decided', async () => {
    await openReady(suggestionList([permit]));
    await focusOption(0);

    await press('r');
    http.expectOne({ method: 'PATCH', url: '/api/v1/suggestions/1' }).flush(
      decision([{ ...permit, status: 'Rejected' }], {
        total: 1,
        pending: 0,
        accepted: 0,
        rejected: 1,
      }),
    );
    await fixture.whenStable();

    expect(status()).toBe('Rejected item 1. All 1 suggestions are decided.');
  });

  it('reloads the suggestions after a conflict and says why', async () => {
    await openReady(review());
    await focusOption(0);

    await press('r');
    http.expectOne({ method: 'PATCH', url: '/api/v1/suggestions/1' }).flush(
      {
        title: 'This item was changed by someone else',
        detail: 'Reload to see the latest version, then make your change again.',
        status: 409,
      },
      { status: 409, statusText: 'Conflict' },
    );
    await fixture.whenStable();

    expect(el().querySelector('.review-panel [role="alert"]')!.textContent).toContain(
      'This item was changed by someone else. Reload to see the latest version',
    );
    http
      .expectOne('/api/v1/documents/11/suggestions')
      .flush(suggestionList([{ ...permit, status: 'Accepted' }, approved, three]));
    await fixture.whenStable();

    expect(optionText(0)).toContain('Accepted');
    expect(options()[0].getAttribute('aria-selected')).toBe('true');
  });

  it('is read-only once the document is submitted', async () => {
    await openDocument(summary({ status: 'Submitted' }));
    http.expectOne('/api/v1/documents/11/text').flush(text);
    http
      .expectOne('/api/v1/documents/11/suggestions')
      .flush(suggestionList([permit], { canReview: false, documentStatus: 'Submitted' }));
    await fixture.whenStable();
    await focusOption(0);

    await press('a');

    http.expectNone({ method: 'PATCH' });
    expect(el().querySelector('.review-panel')!.textContent).toContain(
      'This document is submitted, so its decisions can no longer be changed.',
    );
    expect(button('Accept')).toBeUndefined();
  });

  it('marks the suggestions in the text and selects one from its tag', async () => {
    await openReady(review());

    const marks = Array.from(el().querySelectorAll('.text-mark'));
    expect(marks.map((m) => m.textContent)).toEqual(['permit', 'approved', 'three']);
    expect(marks[0].id).toBe('mark-1');
    expect(marks[0].classList).toContain('text-mark--Pending');
    expect(el().querySelectorAll('.text-lines p')[1].textContent).toContain(
      'Your permit1?Suggestion 1, Pending: select it in the list is approved',
    );

    el().querySelectorAll<HTMLButtonElement>('.mark-tag')[1].click();
    await fixture.whenStable();

    expect(options()[1].getAttribute('aria-selected')).toBe('true');
    expect(document.activeElement).toBe(options()[1]);
    expect(el().querySelectorAll('.text-mark')[1].classList).toContain('text-mark--selected');
  });

  it('draws the suggestions over the page image and follows the selection to its page', async () => {
    await openReady(review());
    await showPages();

    const boxes = () => Array.from(el().querySelectorAll<HTMLElement>('.overlay-box'));
    expect(boxes().map((b) => b.dataset['suggestion'])).toEqual(['1', '2']);
    expect(boxes()[1].style.left).toBe(`${(100 / 612) * 100}%`);
    expect(boxes()[1].classList).toContain('pattern-dots');
    expect(boxes()[1].classList).toContain('overlay-box--Pending');
    expect(el().querySelector('.page-overlay')!.getAttribute('aria-hidden')).toBe('true');
    expect(el().querySelector('.overlay-label')!.textContent!.trim()).toBe('1 Phone ?');
    expect(el().querySelector('canvas')!.getAttribute('aria-label')).toContain(
      '2 suggestions are marked on this page',
    );
    expect(el().querySelector('.overlay-legend')!.textContent).toContain(
      'Email: Personal email address (dots)',
    );

    boxes()[1].click();
    await fixture.whenStable();
    expect(document.activeElement).toBe(options()[1]);

    await press('ArrowDown');
    await settle();

    expect(render).toHaveBeenLastCalledWith(3, expect.any(HTMLCanvasElement), expect.any(Number));
    expect(boxes().map((b) => b.dataset['suggestion'])).toEqual(['3']);
    expect(boxes()[0].classList).toContain('overlay-box--selected');
  });

  it('offers to check a document processed before the rules existed', async () => {
    await openReady(suggestionList([], { runs: [] }));

    expect(el().querySelector('.review-panel')!.textContent).toContain(
      'processed before the pattern rules were added',
    );
    button('Check it with the rules').click();
    await fixture.whenStable();
    http
      .expectOne({ method: 'POST', url: '/api/v1/documents/11/reprocess' })
      .flush(summary({ status: 'Uploaded' }));
    await fixture.whenStable();

    expect(status()).toBe('permit letter.pdf queued for processing again.');
    fixture.destroy();
  });

  it('says when the rules found nothing, and that names are not checked', async () => {
    await openReady();

    const panel = el().querySelector('.review-panel')!;
    expect(panel.textContent).toContain('The rules found nothing in this document.');
    expect(panel.textContent).toContain('do not find names');
    expect(panel.querySelector('[role="listbox"]')).toBeNull();
  });

  it('reports a failure to load the suggestions', async () => {
    await openDocument();
    http.expectOne('/api/v1/documents/11/text').flush(text);
    http
      .expectOne('/api/v1/documents/11/suggestions')
      .flush({ title: 'Error', status: 500 }, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();

    expect(el().querySelector('.review-panel [role="alert"]')!.textContent).toContain(
      'The suggestions could not be loaded.',
    );
  });

  it('does not offer deletion to staff', async () => {
    await openReady();

    expect(button('Delete document')).toBeUndefined();
  });

  it('asks a supervisor to confirm before deleting, then returns to the request', async () => {
    supervisor.set(true);
    await openReady();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    button('Delete document').click();
    await fixture.whenStable();
    http.expectNone({ method: 'DELETE' });
    const confirm = button('Yes, delete permanently');
    expect(document.activeElement).toBe(confirm);
    expect(confirm.getAttribute('aria-describedby')).toBe('delete-warning');

    confirm.click();
    await fixture.whenStable();
    http.expectOne({ method: 'DELETE', url: '/api/v1/documents/11' }).flush(null, {
      status: 204,
      statusText: 'No Content',
    });
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith(['/requests', 7], {
      state: { documentDeleted: 'permit letter.pdf' },
    });
  });

  it('returns focus to the delete button when deletion is cancelled', async () => {
    supervisor.set(true);
    await openReady();

    button('Delete document').click();
    await fixture.whenStable();
    button('Cancel').click();
    await fixture.whenStable();

    expect(document.activeElement).toBe(button('Delete document'));
  });

  it('says so when the document does not exist', async () => {
    fixture.componentRef.setInput('id', '404');
    await fixture.whenStable();
    http
      .expectOne('/api/v1/documents/404')
      .flush({ title: 'Not found', status: 404 }, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();

    expect(el().querySelector('[role="alert"]')!.textContent).toContain(
      'This document does not exist.',
    );
  });

  // --- Manual redactions and shortcuts (S8) ---

  const manual = suggestion({
    id: 40,
    category: 'PERSON_NAME',
    categoryName: 'Name of a private person',
    source: 'Manual',
    detectorId: 'manual:text',
    charStart: 5,
    charEnd: 13,
    segments: [{ start: 5, end: 13 }],
    reason: 'Selected in the text by a reviewer.',
    confidence: null,
    status: 'Accepted',
    decidedByUserName: 'staff@demo.test',
    decidedAtUtc: '2027-01-20T18:00:00Z',
    rowVersion: 'AAAAAAAAC9E=',
  });

  async function type(selector: string, value: string): Promise<void> {
    const input = el().querySelector<HTMLInputElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  }

  async function choose(selector: string, value: string): Promise<void> {
    const select = el().querySelector<HTMLSelectElement>(selector)!;
    select.value = value;
    select.dispatchEvent(new Event('change'));
    await fixture.whenStable();
  }

  it('finds text the rules missed and adds it as an accepted redaction', async () => {
    await openReady(review());

    await type('#manual-query', 'RESIDENT');
    const boxes = el().querySelectorAll<HTMLInputElement>('.manual-match-list input');
    expect(boxes.length).toBe(1);
    expect(boxes[0].checked).toBe(true);
    expect(el().querySelector('.manual-match-list')!.textContent).toContain('Page 1');
    await choose('#manual-category', 'PERSON_NAME');

    el().querySelector<HTMLFormElement>('.manual-form')!.requestSubmit();
    await fixture.whenStable();
    const req = http.expectOne({ method: 'POST', url: '/api/v1/documents/11/suggestions' });
    expect(req.request.body).toEqual({ category: 'PERSON_NAME', ranges: [{ start: 5, end: 13 }] });
    req.flush(decision([manual], { total: 4, pending: 3, accepted: 1, rejected: 0 }));
    await fixture.whenStable();

    expect(status()).toBe(
      'Added a redaction as Name of a private person, accepted. It is item 1 in the list.',
    );
    expect(options().length).toBe(4);
    expect(optionText(0)).toContain('resident');
    expect(options()[0].getAttribute('aria-selected')).toBe('true');
    expect(el().querySelector('.review-detail')!.textContent).toContain('How it was added');
    expect(el().querySelector<HTMLInputElement>('#manual-query')!.value).toBe('');
  });

  it('says what is missing before adding a redaction', async () => {
    await openReady(review());

    el().querySelector<HTMLFormElement>('.manual-form')!.requestSubmit();
    await fixture.whenStable();

    const summaryBox = el().querySelector('.manual-panel .error-summary')!;
    expect(summaryBox.textContent).toContain('Enter the text to redact.');
    expect(summaryBox.textContent).toContain('Choose a category.');
    expect(document.activeElement).toBe(summaryBox);

    await type('#manual-query', 'nowhere in the text');
    el().querySelector<HTMLFormElement>('.manual-form')!.requestSubmit();
    await fixture.whenStable();
    expect(el().querySelector('.manual-panel .error-summary')!.textContent).toContain(
      'The text was not found.',
    );
    http.expectNone({ method: 'POST', url: '/api/v1/documents/11/suggestions' });
  });

  it('shows the reason when the text is already marked', async () => {
    await openReady(review());
    await type('#manual-query', 'resident');
    await choose('#manual-category', 'PERSON_NAME');

    el().querySelector<HTMLFormElement>('.manual-form')!.requestSubmit();
    await fixture.whenStable();
    http
      .expectOne({ method: 'POST', url: '/api/v1/documents/11/suggestions' })
      .flush(
        { title: 'Already marked', detail: 'That text is already a suggestion in this category.' },
        { status: 409, statusText: 'Conflict' },
      );
    await fixture.whenStable();

    expect(el().querySelector('.review-panel [role="alert"]')!.textContent).toContain(
      'Already marked. That text is already a suggestion in this category.',
    );
  });

  it('removes a manual redaction and moves to the next item', async () => {
    await openReady(suggestionList([manual, permit]));
    await focusOption(0);

    expect(button('Remove this redaction')).toBeTruthy();
    button('Remove this redaction').click();
    await fixture.whenStable();
    const req = http.expectOne((r) => r.method === 'DELETE' && r.url === '/api/v1/suggestions/40');
    expect(req.request.params.get('rowVersion')).toBe('AAAAAAAAC9E=');
    req.flush({
      updated: [],
      skipped: 0,
      documentStatus: 'InReview',
      progress: { total: 1, pending: 1, accepted: 0, rejected: 0 },
    });
    await settle();

    expect(options().length).toBe(1);
    expect(status()).toBe('Removed item 1, the redaction you added. Now on item 1.');
    expect(document.activeElement).toBe(options()[0]);
  });

  it('offers no remove button for a rule suggestion', async () => {
    await openReady(review());
    await focusOption(0);

    expect(button('Remove this redaction')).toBeUndefined();
  });

  it('lets the reviewer turn single-key shortcuts off', async () => {
    await openReady(review());
    el().querySelector<HTMLInputElement>('#keys-enabled')!.click();
    await fixture.whenStable();
    el().querySelector<HTMLFormElement>('.key-settings form')!.requestSubmit();
    await fixture.whenStable();

    expect(el().querySelector('#review-keys')!.textContent).toContain(
      'Single-key shortcuts are off',
    );
    await focusOption(0);
    await press('a');
    http.expectNone({ method: 'PATCH', url: '/api/v1/suggestions/1' });
    expect(JSON.parse(localStorage.getItem('redactor.review-keys.v1')!).enabled).toBe(false);
  });

  it('lets the reviewer remap the shortcuts and refuses clashing keys', async () => {
    await openReady(review());
    await type('#key-accept', 'r');
    el().querySelector<HTMLFormElement>('.key-settings form')!.requestSubmit();
    await fixture.whenStable();
    expect(el().querySelector('.key-settings .error-summary')!.textContent).toContain(
      'Reject and Accept need different keys.',
    );

    await type('#key-accept', 'k');
    el().querySelector<HTMLFormElement>('.key-settings form')!.requestSubmit();
    await fixture.whenStable();
    expect(el().querySelector('#review-keys')!.textContent).toContain('Press K to accept');

    await focusOption(0);
    await press('a');
    http.expectNone({ method: 'PATCH', url: '/api/v1/suggestions/1' });
    await press('k');
    const req = http.expectOne({ method: 'PATCH', url: '/api/v1/suggestions/1' });
    expect(req.request.body.status).toBe('Accepted');
    req.flush(decision([{ ...permit, status: 'Accepted' }], progressOf([permit])));
    await fixture.whenStable();
  });

  it('draws a redaction box with the keyboard and sends it in PDF points', async () => {
    await openReady(review());
    await showPages();

    button('Draw a redaction box').click();
    await settle();
    const box = el().querySelector<HTMLElement>('#draft-box')!;
    expect(document.activeElement).toBe(box);
    expect(box.getAttribute('role')).toBe('application');
    expect(el().querySelector('#draft-position')!.textContent).toBe(
      'Box on page 1: 35% from the left, 45% from the top, 30% wide and 5% high.',
    );

    await press('ArrowRight');
    await press('ArrowDown');
    box.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'ArrowDown', shiftKey: true, bubbles: true }),
    );
    await fixture.whenStable();
    expect(el().querySelector('#draft-position')!.textContent).toBe(
      'Box on page 1: 36% from the left, 46% from the top, 30% wide and 6% high.',
    );

    // Enter without a category says so and moves focus to the category.
    await press('Enter');
    await settle();
    expect(el().querySelector('.draw-form')!.textContent).toContain('Choose a category');
    expect(document.activeElement!.id).toBe('draw-category');

    await choose('#draw-category', 'MEDICAL');
    box.focus();
    await press('Enter');
    const req = http.expectOne({ method: 'POST', url: '/api/v1/documents/11/suggestions' });
    const area = req.request.body.area;
    expect(req.request.body.category).toBe('MEDICAL');
    expect(area.pageNumber).toBe(1);
    expect(area.x0).toBeCloseTo(0.36 * 612);
    expect(area.x1).toBeCloseTo(0.66 * 612);
    expect(area.y1).toBeCloseTo(792 - 0.46 * 792);
    expect(area.y0).toBeCloseTo(792 - 0.52 * 792);
    req.flush(
      decision(
        [
          {
            ...manual,
            id: 41,
            category: 'MEDICAL',
            categoryName: 'Medical information',
            detectorId: 'manual:area',
            segments: [],
            charStart: 0,
            charEnd: 0,
            regions: [{ pageNumber: 1, ...area }],
          },
        ],
        { total: 4, pending: 3, accepted: 1, rejected: 0 },
      ),
    );
    await settle();

    expect(el().querySelector('#draft-box')).toBeNull();
    expect(document.activeElement!.id).toBe('draw-toggle');
    expect(status()).toContain('Added a redaction as Medical information, accepted.');
    expect(optionText(0)).toContain('Box with no text');
  });

  it('cancels drawing with Escape and returns focus to the draw button', async () => {
    await openReady(review());
    await showPages();
    button('Draw a redaction box').click();
    await settle();

    await press('Escape');
    await settle();
    expect(el().querySelector('#draft-box')).toBeNull();
    expect(document.activeElement!.id).toBe('draw-toggle');
  });
});
