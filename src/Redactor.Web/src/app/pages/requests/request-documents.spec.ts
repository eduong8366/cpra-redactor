import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DocumentSummary } from '../../core/api-types';
import { RequestDocuments } from './request-documents';

const listUrl = '/api/v1/requests/7/documents';

function summary(overrides: Partial<DocumentSummary> = {}): DocumentSummary {
  return {
    id: 11,
    requestId: 7,
    fileName: 'permit letter.pdf',
    sizeBytes: 48_000,
    pageCount: 2,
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

describe('Request documents', () => {
  let fixture: ComponentFixture<RequestDocuments>;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [RequestDocuments],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(RequestDocuments);
    fixture.componentRef.setInput('requestId', 7);
    document.body.appendChild(fixture.nativeElement);
  });

  afterEach(() => {
    (fixture.nativeElement as HTMLElement).remove();
    vi.useRealTimers();
    http.verify();
  });

  const el = () => fixture.nativeElement as HTMLElement;
  const fileInput = () => el().querySelector<HTMLInputElement>('#file')!;

  async function open(items: DocumentSummary[]): Promise<void> {
    await fixture.whenStable();
    http.expectOne(listUrl).flush(items);
    await fixture.whenStable();
  }

  function choose(file: File | null): void {
    Object.defineProperty(fileInput(), 'files', { value: file ? [file] : [], configurable: true });
  }

  async function submit(): Promise<void> {
    el().querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  }

  /** rxjs timers run on setInterval; Angular's zoneless scheduler keeps real timeouts. */
  const fakeIntervals = () => vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });

  const pdf = (name = 'memo.pdf', size = 1000) =>
    new File([new Uint8Array(size)], name, { type: 'application/pdf' });

  it('lists the documents with their status in words and a link to each', async () => {
    await open([summary(), summary({ id: 12, fileName: 'scan.pdf', status: 'Failed' })]);

    const rows = el().querySelectorAll('tbody tr');
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('Ready for review');
    expect(rows[0].textContent).toContain('47 KB');
    expect(rows[1].textContent).toContain('Processing failed');
    expect(rows[0].querySelector('a')!.getAttribute('href')).toBe('/documents/11');
  });

  it('says when there are no documents', async () => {
    await open([]);

    expect(el().textContent).toContain('No documents yet.');
  });

  it('describes the upload limits next to the file field', async () => {
    await open([]);

    const hint = el().querySelector('#file-hint')!.textContent!;
    expect(hint).toContain('10.0 MB');
    expect(hint).toContain('30 pages');
    expect(hint).toContain('Scanned documents');
    expect(fileInput().getAttribute('aria-describedby')).toBe('file-hint');
  });

  it('asks for a file before uploading and moves focus to the field', async () => {
    await open([]);
    choose(null);

    await submit();

    expect(el().querySelector('#file-error')!.textContent).toContain(
      'Choose a PDF file to upload.',
    );
    expect(fileInput().getAttribute('aria-invalid')).toBe('true');
    expect(fileInput().getAttribute('aria-describedby')).toBe('file-hint file-error');
    expect(document.activeElement).toBe(fileInput());
  });

  it('rejects a file over the size cap without sending it', async () => {
    await open([]);
    choose(pdf('huge.pdf', 10 * 1024 * 1024 + 1));

    await submit();

    expect(el().querySelector('#file-error')!.textContent).toContain('larger than 10.0 MB');
  });

  it('uploads the file as form data, adds it to the list and announces it', async () => {
    await open([]);
    choose(pdf());

    await submit();
    const req = http.expectOne({ method: 'POST', url: listUrl });
    const body = req.request.body as FormData;
    expect((body.get('file') as File).name).toBe('memo.pdf');
    expect(el().querySelector('[role="status"]')!.textContent).toContain('Uploading memo.pdf');

    req.flush(summary({ fileName: 'memo.pdf', status: 'Uploaded' }));
    await fixture.whenStable();

    expect(el().querySelector('tbody')!.textContent).toContain('Waiting to be processed');
    expect(el().querySelector('[role="status"]')!.textContent).toContain(
      'memo.pdf uploaded. Extracting its text',
    );
    fixture.destroy();
  });

  it('shows why the server rejected a file next to the field', async () => {
    await open([]);
    choose(pdf('scan.pdf'));

    await submit();
    http.expectOne({ method: 'POST', url: listUrl }).flush(
      {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: { file: ['This PDF has no text layer: it looks like a scanned image.'] },
      },
      { status: 400, statusText: 'Bad Request' },
    );
    await fixture.whenStable();

    expect(el().querySelector('#file-error')!.textContent).toContain('no text layer');
    expect(document.activeElement).toBe(fileInput());
  });

  it('checks on documents being processed and announces when each is done', async () => {
    fakeIntervals();
    await open([summary({ status: 'Processing' })]);

    await vi.advanceTimersByTimeAsync(2000);
    http.expectOne(listUrl).flush([summary({ status: 'ReadyForReview', pageCount: 3 })]);
    await fixture.whenStable();

    expect(el().querySelector('[role="status"]')!.textContent).toContain(
      'Text extracted from permit letter.pdf (3 pages).',
    );

    // Nothing is processing any more, so polling stops.
    await vi.advanceTimersByTimeAsync(6000);
    http.expectNone(listUrl);
  });

  it('announces a processing failure with its reason', async () => {
    fakeIntervals();
    await open([summary({ status: 'Uploaded' })]);

    await vi.advanceTimersByTimeAsync(2000);
    http
      .expectOne(listUrl)
      .flush([summary({ status: 'Failed', failureReason: 'The PDF could not be read.' })]);
    await fixture.whenStable();

    expect(el().querySelector('[role="status"]')!.textContent).toContain(
      'Processing permit letter.pdf failed: The PDF could not be read.',
    );
  });
});
