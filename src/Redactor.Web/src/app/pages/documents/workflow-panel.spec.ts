import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { DocumentStatus, ExportDetail, WorkflowState } from '../../core/api-types';
import { WorkflowPanel } from './workflow-panel';

const workflowUrl = '/api/v1/documents/7/workflow';

function state(overrides: Partial<WorkflowState> = {}): WorkflowState {
  return {
    documentId: 7,
    status: 'InReview',
    submittedByUserName: null,
    submittedAtUtc: null,
    pending: 0,
    canSubmit: true,
    canDecide: false,
    cannotApproveReason: null,
    canReturn: false,
    canExport: false,
    approvals: [],
    exports: [],
    ...overrides,
  };
}

function exportDetail(overrides: Partial<ExportDetail> = {}): ExportDetail {
  return {
    id: 31,
    documentId: 7,
    requestId: 3,
    verificationPassed: true,
    canDownload: true,
    redactionCount: 4,
    sizeBytes: 20480,
    sha256: 'ab'.repeat(32),
    engine: 'iText pdfSweep 5.0.8 on iText Core 9.8.2',
    createdByUserName: 'supervisor@demo.test',
    createdAtUtc: '2027-01-20T18:00:00Z',
    report: {
      passed: true,
      checks: [
        {
          id: 'text.pdfpig',
          name: 'No redacted value in the text PdfPig extracts',
          passed: true,
          detail: 'Checked 3 distinct values; none found.',
          suggestionIds: null,
        },
        {
          id: 'raw.bytes',
          name: "No redacted value in the file's bytes",
          passed: true,
          detail: 'Searched 12 decoded streams and strings for 5 values and words.',
          suggestionIds: null,
        },
      ],
    },
    ...overrides,
  };
}

describe('Approval and export panel', () => {
  let fixture: ComponentFixture<WorkflowPanel>;
  let http: HttpTestingController;
  let emitted: DocumentStatus[];

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [WorkflowPanel],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(WorkflowPanel);
    fixture.componentRef.setInput('documentId', 7);
    emitted = [];
    fixture.componentInstance.statusChanged.subscribe((s) => emitted.push(s));
    document.body.appendChild(fixture.nativeElement);
    await fixture.whenStable();
  });

  afterEach(() => {
    (fixture.nativeElement as HTMLElement).remove();
    http.verify();
  });

  const el = () => fixture.nativeElement as HTMLElement;
  const status = () => el().querySelector('.confirmation')!.textContent!.trim();
  const button = (label: string) =>
    Array.from(el().querySelectorAll('button')).find((b) => b.textContent!.includes(label));

  async function loaded(s: WorkflowState): Promise<void> {
    http.expectOne(workflowUrl).flush(s);
    await fixture.whenStable();
  }

  async function type(value: string): Promise<void> {
    const box = el().querySelector<HTMLTextAreaElement>('#workflow-comment')!;
    box.value = value;
    box.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  }

  it('says how many suggestions are pending and offers no submit until they are decided', async () => {
    await loaded(state({ pending: 3, canSubmit: false }));

    expect(el().textContent).toContain('3 suggestions are still pending.');
    expect(button('Submit for approval')).toBeUndefined();
  });

  it('submits a decided review, announces it, tells the review screen and moves focus', async () => {
    await loaded(state());

    button('Submit for approval')!.click();
    await fixture.whenStable();
    http
      .expectOne({ method: 'POST', url: '/api/v1/documents/7/submit' })
      .flush(
        state({ status: 'Submitted', canSubmit: false, submittedByUserName: 'staff@demo.test' }),
      );
    await fixture.whenStable();

    expect(status()).toBe('Submitted for approval.');
    expect(emitted).toEqual(['Submitted']);
    expect(el().textContent).toContain('Submitted for approval by staff@demo.test');
    expect(document.activeElement?.id).toBe('workflow-heading');
  });

  it('requires a comment to return, without calling the API', async () => {
    await loaded(
      state({ status: 'Submitted', canSubmit: false, canDecide: true, canReturn: true }),
    );

    button('Return for more review')!.click();
    await fixture.whenStable();

    const box = el().querySelector<HTMLTextAreaElement>('#workflow-comment')!;
    expect(el().querySelector('#workflow-comment-error')!.textContent).toContain(
      'Say what the reviewer should change.',
    );
    expect(box.getAttribute('aria-invalid')).toBe('true');
    expect(box.getAttribute('aria-describedby')).toBe('workflow-comment-error');
    expect(document.activeElement).toBe(box);
  });

  it('returns with the comment and shows it in the history', async () => {
    await loaded(
      state({ status: 'Submitted', canSubmit: false, canDecide: true, canReturn: true }),
    );
    await type('  Check page 2.  ');

    button('Return for more review')!.click();
    await fixture.whenStable();
    const req = http.expectOne({ method: 'POST', url: '/api/v1/documents/7/return' });
    expect(req.request.body).toEqual({ comment: 'Check page 2.' });
    req.flush(
      state({
        status: 'Returned',
        approvals: [
          {
            id: 1,
            decision: 'Returned',
            comment: 'Check page 2.',
            decidedByUserName: 'supervisor@demo.test',
            decidedAtUtc: '2027-01-20T18:00:00Z',
          },
        ],
      }),
    );
    await fixture.whenStable();

    expect(emitted).toEqual(['Returned']);
    expect(el().textContent).toContain('Returned by supervisor@demo.test');
    expect(el().querySelector('.workflow-history')!.textContent).toContain('Check page 2.');
  });

  it('explains why the submitter cannot approve but can still return', async () => {
    await loaded(
      state({
        status: 'Submitted',
        canSubmit: false,
        canReturn: true,
        cannotApproveReason: 'You submitted this review, so another supervisor must approve it.',
      }),
    );

    expect(button('Approve')).toBeUndefined();
    expect(button('Return for more review')).toBeDefined();
    expect(el().textContent).toContain('another supervisor must approve it');
  });

  it('approves without a comment', async () => {
    await loaded(
      state({ status: 'Submitted', canSubmit: false, canDecide: true, canReturn: true }),
    );

    button('Approve')!.click();
    await fixture.whenStable();
    const req = http.expectOne({ method: 'POST', url: '/api/v1/documents/7/approve' });
    expect(req.request.body).toEqual({ comment: null });
    req.flush(state({ status: 'Approved', canSubmit: false, canExport: true, canReturn: true }));
    await fixture.whenStable();

    expect(status()).toBe('Approved. The document can now be exported.');
    expect(button('Export the redacted PDF')).toBeDefined();
  });

  it('exports, shows each check in words and offers the download', async () => {
    await loaded(state({ status: 'Approved', canSubmit: false, canExport: true, canReturn: true }));

    button('Export the redacted PDF')!.click();
    await fixture.whenStable();
    expect(status()).toContain('Redacting and checking the export');
    http.expectOne({ method: 'POST', url: '/api/v1/documents/7/exports' }).flush(exportDetail());
    await fixture.whenStable();
    http
      .expectOne(workflowUrl)
      .flush(state({ status: 'Exported', canSubmit: false, canExport: true, canReturn: true }));
    await fixture.whenStable();

    expect(status()).toBe('Export ready. Every check passed; the redacted PDF can be downloaded.');
    expect(emitted).toEqual(['Exported']);
    const link = el().querySelector<HTMLAnchorElement>('a[download]')!;
    expect(link.getAttribute('href')).toBe('/api/v1/exports/31/file');
    expect(link.textContent!.replace(/\s+/g, ' ').trim()).toBe('Download the redacted PDF (20 KB)');
    const results = Array.from(el().querySelectorAll('.export-report tbody tr td:nth-child(2)'));
    expect(results.map((c) => c.textContent!.trim())).toEqual(['✓ Passed', '✓ Passed']);
    expect(document.activeElement?.id).toBe('export-report-heading');
  });

  it('shows a failed export without a download and names the failed check', async () => {
    await loaded(state({ status: 'Approved', canSubmit: false, canExport: true, canReturn: true }));
    const failed = exportDetail({
      verificationPassed: false,
      canDownload: false,
      sizeBytes: null,
      sha256: null,
      report: {
        passed: false,
        checks: [
          {
            id: 'text.itext',
            name: 'No redacted value in the text iText extracts',
            passed: false,
            detail: '1 of 3 distinct values can still be extracted.',
            suggestionIds: [12],
          },
        ],
      },
    });

    button('Export the redacted PDF')!.click();
    await fixture.whenStable();
    http.expectOne({ method: 'POST', url: '/api/v1/documents/7/exports' }).flush(failed);
    await fixture.whenStable();
    http
      .expectOne(workflowUrl)
      .flush(state({ status: 'Approved', canSubmit: false, canExport: true }));
    await fixture.whenStable();

    expect(status()).toContain('failed 1 of 1 checks and cannot be downloaded');
    expect(emitted).toEqual([]);
    expect(el().querySelector('a[download]')).toBeNull();
    const row = el().querySelector('.export-report tbody tr')!;
    expect(row.textContent).toContain('✗ Failed');
    expect(row.textContent).toContain('Suggestions: 12.');
  });

  it('loads the latest export report when the document already has one', async () => {
    await loaded(
      state({
        status: 'Exported',
        canSubmit: false,
        exports: [
          {
            id: 31,
            verificationPassed: true,
            canDownload: false,
            redactionCount: 4,
            sizeBytes: 20480,
            sha256: 'ab'.repeat(32),
            createdByUserName: 'supervisor@demo.test',
            createdAtUtc: '2027-01-20T18:00:00Z',
          },
        ],
      }),
    );
    http.expectOne('/api/v1/exports/31').flush(exportDetail({ canDownload: false }));
    await fixture.whenStable();

    expect(el().querySelector('a[download]')).toBeNull();
    expect(el().textContent).toContain('can no longer be downloaded');
    expect(el().querySelector('.workflow-history')!.textContent).toContain(
      'no longer downloadable',
    );
  });

  it('shows the API refusal and reloads the state', async () => {
    await loaded(state());

    button('Submit for approval')!.click();
    await fixture.whenStable();
    http
      .expectOne({ method: 'POST', url: '/api/v1/documents/7/submit' })
      .flush(
        { title: 'This step is not possible now', detail: '1 suggestion is still pending.' },
        { status: 409, statusText: 'Conflict' },
      );
    await fixture.whenStable();
    http.expectOne(workflowUrl).flush(state({ pending: 1, canSubmit: false }));
    await fixture.whenStable();

    expect(el().querySelector('[role="alert"]')!.textContent).toContain(
      'This step is not possible now. 1 suggestion is still pending.',
    );
    expect(button('Submit for approval')).toBeUndefined();
  });
});
