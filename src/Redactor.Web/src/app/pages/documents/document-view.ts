import { DatePipe } from '@angular/common';
import {
  afterNextRender,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  Injector,
  input,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { catchError, EMPTY, filter, Subscription, switchMap, timer } from 'rxjs';
import { DocumentSummary, DocumentText } from '../../core/api-types';
import { AuthService } from '../../core/auth.service';
import { toProblem } from '../../core/problem';
import {
  documentStatusLabel,
  DocumentsService,
  formatBytes,
  isProcessing,
} from './documents.service';
import { PdfHandle, PdfRenderer } from './pdf-renderer';

const pollMs = 2000;
const maxPageWidth = 900;

type View = 'text' | 'pages';
type LoadState = 'idle' | 'loading' | 'ready' | 'error';

interface TextPageView {
  pageNumber: number;
  lines: string[];
}

/**
 * One document: its status, the extracted text (the accessible view, and the source of truth for
 * detection) and the page images rendered by pdf.js.
 */
@Component({
  selector: 'app-document-view',
  imports: [DatePipe, RouterLink],
  templateUrl: './document-view.html',
})
export class DocumentView {
  private readonly documents = inject(DocumentsService);
  private readonly renderer = inject(PdfRenderer);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  protected readonly auth = inject(AuthService);

  /** Route parameter. */
  readonly id = input.required<string>();

  protected readonly statusLabel = documentStatusLabel;
  protected readonly formatBytes = formatBytes;

  protected readonly doc = signal<DocumentSummary | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);
  protected readonly announcement = signal('');
  protected readonly busy = signal(false);
  protected readonly confirmingDelete = signal(false);

  protected readonly view = signal<View>('text');

  protected readonly text = signal<DocumentText | null>(null);
  protected readonly textState = signal<LoadState>('idle');

  protected readonly pdf = signal<PdfHandle | null>(null);
  protected readonly pdfState = signal<LoadState>('idle');
  protected readonly page = signal(1);

  protected readonly processing = computed(() => {
    const d = this.doc();
    return d !== null && isProcessing(d.status);
  });

  protected readonly hasContent = computed(() => {
    const d = this.doc();
    return d !== null && !isProcessing(d.status) && d.status !== 'Failed';
  });

  protected readonly pageCount = computed(
    () => this.pdf()?.pageCount ?? this.doc()?.pageCount ?? 0,
  );

  protected readonly textPages = computed<TextPageView[]>(() => {
    const t = this.text();
    if (!t) {
      return [];
    }
    return t.pages.map((p) => {
      const pageText = t.text.slice(p.charStart, p.charEnd);
      return { pageNumber: p.pageNumber, lines: pageText.length > 0 ? pageText.split('\n') : [] };
    });
  });

  protected readonly wordCount = computed(() => this.text()?.words.length ?? 0);

  private readonly canvas = viewChild<ElementRef<HTMLCanvasElement>>('canvas');
  private readonly deleteButton = viewChild<ElementRef<HTMLButtonElement>>('deleteButton');
  private readonly confirmButton = viewChild<ElementRef<HTMLButtonElement>>('confirmButton');
  private poll: Subscription | null = null;

  constructor() {
    effect(() => {
      const id = Number(this.id());
      untracked(() => this.load(id));
    });

    // Text and page images load once processing has finished; until then the status is polled.
    effect(() => {
      const d = this.doc();
      if (!d) {
        return;
      }
      untracked(() => {
        if (isProcessing(d.status)) {
          this.startPolling(d.id);
        } else {
          this.stopPolling();
          if (this.hasContent() && this.textState() === 'idle') {
            this.loadText(d.id);
          }
        }
      });
    });

    // pdf.js is only downloaded when someone opens the page view.
    effect(() => {
      const d = this.doc();
      if (this.view() === 'pages' && d && this.hasContent()) {
        untracked(() => {
          if (this.pdfState() === 'idle') {
            this.loadPdf(d.id);
          }
        });
      }
    });

    effect(() => {
      const canvas = this.canvas()?.nativeElement;
      const pdf = this.pdf();
      const page = this.page();
      if (canvas && pdf) {
        const width = Math.min(canvas.parentElement?.clientWidth || maxPageWidth, maxPageWidth);
        pdf.render(page, canvas, width).catch(() => this.pdfState.set('error'));
      }
    });

    this.destroyRef.onDestroy(() => {
      this.stopPolling();
      void this.pdf()?.destroy();
    });
  }

  protected setView(view: View): void {
    this.view.set(view);
  }

  protected goToPage(page: number): void {
    const count = this.pageCount();
    if (page < 1 || page > count || page === this.page()) {
      return;
    }
    this.page.set(page);
  }

  protected onPageSelect(event: Event): void {
    this.goToPage(Number((event.target as HTMLSelectElement).value));
  }

  protected pageNumbers(): number[] {
    return Array.from({ length: this.pageCount() }, (_, i) => i + 1);
  }

  protected canvasLabel(): string {
    const d = this.doc();
    return `Page ${this.page()} of ${this.pageCount()} of ${d?.fileName ?? 'the document'}, as an image. The same text is in the extracted text view.`;
  }

  protected reprocess(): void {
    const d = this.doc();
    if (!d || this.busy()) {
      return;
    }
    this.busy.set(true);
    this.actionError.set(null);
    this.documents.reprocess(d.id).subscribe({
      next: (fresh) => {
        this.busy.set(false);
        this.textState.set('idle');
        this.doc.set(fresh);
        this.announcement.set(`${fresh.fileName} queued for processing again.`);
      },
      error: (e: unknown) => this.fail(e),
    });
  }

  protected askDelete(): void {
    this.confirmingDelete.set(true);
    afterNextRender(() => this.confirmButton()?.nativeElement.focus(), {
      injector: this.injector,
    });
  }

  protected cancelDelete(): void {
    this.confirmingDelete.set(false);
    afterNextRender(() => this.deleteButton()?.nativeElement.focus(), {
      injector: this.injector,
    });
  }

  protected confirmDelete(): void {
    const d = this.doc();
    if (!d || this.busy()) {
      return;
    }
    this.busy.set(true);
    this.actionError.set(null);
    this.documents.delete(d.id).subscribe({
      next: () => {
        this.busy.set(false);
        void this.router.navigate(['/requests', d.requestId], {
          state: { documentDeleted: d.fileName },
        });
      },
      error: (e: unknown) => this.fail(e),
    });
  }

  private fail(e: unknown): void {
    this.busy.set(false);
    const p = toProblem(e);
    const fieldMessage = Object.values(p.fieldErrors)[0]?.[0];
    this.actionError.set(fieldMessage ?? p.detail ?? p.title);
  }

  private load(id: number): void {
    this.loadError.set(null);
    this.documents.get(id).subscribe({
      next: (d) => this.doc.set(d),
      error: (e: unknown) => {
        const p = toProblem(e);
        this.loadError.set(p.status === 404 ? 'This document does not exist.' : `${p.title}.`);
      },
    });
  }

  private loadText(id: number): void {
    this.textState.set('loading');
    this.documents.text(id).subscribe({
      next: (t) => {
        this.text.set(t);
        this.textState.set('ready');
      },
      error: () => this.textState.set('error'),
    });
  }

  private loadPdf(id: number): void {
    this.pdfState.set('loading');
    this.documents.file(id).subscribe({
      next: (data) => {
        this.renderer.open(data).then(
          (handle) => {
            this.pdf.set(handle);
            this.pdfState.set('ready');
          },
          () => this.pdfState.set('error'),
        );
      },
      error: () => this.pdfState.set('error'),
    });
  }

  private startPolling(id: number): void {
    if (this.poll) {
      return;
    }
    this.poll = timer(pollMs, pollMs)
      .pipe(
        filter(() => !document.hidden),
        switchMap(() => this.documents.get(id).pipe(catchError(() => EMPTY))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((fresh) => {
        const was = this.doc()?.status;
        this.doc.set(fresh);
        if (was && isProcessing(was) && !isProcessing(fresh.status)) {
          this.announcement.set(
            fresh.status === 'Failed'
              ? `Processing failed. ${fresh.failureReason ?? ''}`.trim()
              : `Text extracted: ${fresh.pageCount} ${fresh.pageCount === 1 ? 'page' : 'pages'}.`,
          );
        }
      });
  }

  private stopPolling(): void {
    this.poll?.unsubscribe();
    this.poll = null;
  }
}
