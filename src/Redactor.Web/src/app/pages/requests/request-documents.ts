import { DatePipe } from '@angular/common';
import {
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  input,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, EMPTY, filter, Subscription, switchMap, timer } from 'rxjs';
import { DocumentSummary } from '../../core/api-types';
import { toProblem } from '../../core/problem';
import {
  documentStatusLabel,
  DocumentsService,
  formatBytes,
  isProcessing,
  maxFileBytes,
  maxPages,
} from '../documents/documents.service';

const pollMs = 2000;

/** The documents of one request: upload, processing status and links to each document. */
@Component({
  selector: 'app-request-documents',
  imports: [DatePipe, RouterLink],
  templateUrl: './request-documents.html',
})
export class RequestDocuments {
  private readonly documents = inject(DocumentsService);
  private readonly destroyRef = inject(DestroyRef);

  readonly requestId = input.required<number>();

  protected readonly statusLabel = documentStatusLabel;
  protected readonly formatBytes = formatBytes;
  protected readonly isProcessing = isProcessing;
  protected readonly maxSize = formatBytes(maxFileBytes);
  protected readonly maxPages = maxPages;

  protected readonly items = signal<DocumentSummary[] | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly fileError = signal<string | null>(null);
  protected readonly uploading = signal(false);
  /** Announced politely: upload progress and processing results. */
  protected readonly announcement = signal('');

  protected readonly anyProcessing = computed(
    () => this.items()?.some((d) => isProcessing(d.status)) ?? false,
  );

  private readonly fileInput = viewChild.required<ElementRef<HTMLInputElement>>('fileInput');
  private poll: Subscription | null = null;

  constructor() {
    effect(() => {
      const id = this.requestId();
      untracked(() => this.load(id));
    });

    // Poll while the worker is busy with any document, and announce each one it finishes.
    effect(() => {
      if (this.anyProcessing()) {
        untracked(() => this.startPolling());
      } else {
        this.poll?.unsubscribe();
        this.poll = null;
      }
    });
  }

  protected upload(event: Event): void {
    event.preventDefault();
    if (this.uploading()) {
      return;
    }

    const file = this.fileInput().nativeElement.files?.[0];
    const problem = this.check(file);
    this.fileError.set(problem);
    if (problem || !file) {
      this.fileInput().nativeElement.focus();
      return;
    }

    this.uploading.set(true);
    this.announcement.set(`Uploading ${file.name}…`);
    this.documents.upload(this.requestId(), file).subscribe({
      next: (d) => {
        this.uploading.set(false);
        this.fileInput().nativeElement.value = '';
        this.items.update((items) => [d, ...(items ?? [])]);
        this.announcement.set(`${d.fileName} uploaded. Extracting its text…`);
      },
      error: (e: unknown) => {
        this.uploading.set(false);
        const p = toProblem(e);
        const message =
          p.fieldErrors['file']?.[0] ??
          (p.status === 413
            ? `The file is larger than ${this.maxSize}. Upload a smaller PDF or split it.`
            : (p.detail ?? p.title));
        this.fileError.set(message);
        this.announcement.set('');
        this.fileInput().nativeElement.focus();
      },
    });
  }

  private check(file: File | undefined): string | null {
    if (!file) {
      return 'Choose a PDF file to upload.';
    }
    if (file.size === 0) {
      return 'The file is empty. Choose a PDF file.';
    }
    if (file.size > maxFileBytes) {
      return `The file is larger than ${this.maxSize}. Upload a smaller PDF or split it.`;
    }
    return null;
  }

  private load(id: number): void {
    this.loadError.set(null);
    this.documents.list(id).subscribe({
      next: (items) => this.items.set(items),
      error: () => this.loadError.set('The documents could not be loaded. Reload the page.'),
    });
  }

  private startPolling(): void {
    if (this.poll) {
      return;
    }
    this.poll = timer(pollMs, pollMs)
      .pipe(
        filter(() => !document.hidden),
        // A failed poll is skipped; the next tick tries again and the last list stays on screen.
        switchMap(() => this.documents.list(this.requestId()).pipe(catchError(() => EMPTY))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((fresh) => {
        const before = new Map((this.items() ?? []).map((d) => [d.id, d.status]));
        const finished = fresh.filter(
          (d) => !isProcessing(d.status) && isProcessing(before.get(d.id) ?? d.status),
        );
        this.items.set(fresh);
        if (finished.length > 0) {
          this.announcement.set(finished.map((d) => this.outcome(d)).join(' '));
        }
      });
  }

  private outcome(d: DocumentSummary): string {
    if (d.status === 'Failed') {
      return `Processing ${d.fileName} failed: ${d.failureReason ?? 'see the document for details.'}`;
    }
    const pages = d.pageCount === 1 ? '1 page' : `${d.pageCount} pages`;
    return `Text extracted from ${d.fileName} (${pages}).`;
  }
}
