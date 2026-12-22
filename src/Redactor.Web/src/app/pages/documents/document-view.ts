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
import { catchError, EMPTY, filter, Observable, Subscription, switchMap, timer } from 'rxjs';
import {
  DocumentSummary,
  DocumentText,
  SuggestionDecision,
  SuggestionList,
  SuggestionStatus,
} from '../../core/api-types';
import { AuthService } from '../../core/auth.service';
import { toProblem } from '../../core/problem';
import {
  documentStatusLabel,
  DocumentsService,
  formatBytes,
  isProcessing,
} from './documents.service';
import { PageFraction, PageGeometry, PdfHandle, PdfRenderer } from './pdf-renderer';
import {
  applyUpdates,
  categoryStyle,
  CategoryStyle,
  nextPendingIndex,
  pendingText,
  progressText,
  ReviewRow,
  reviewRows,
  statusMeanings,
  statusSymbols,
  statusWords,
  textPages,
} from './review-model';
import { ReviewAction, SuggestionListbox } from './suggestion-listbox';

const pollMs = 2000;
const maxPageWidth = 900;

type View = 'text' | 'pages';
type LoadState = 'idle' | 'loading' | 'ready' | 'error';
type Decision = ReviewAction | 'acceptAll';

const decisionStatus: Record<ReviewAction, SuggestionStatus> = {
  accept: 'Accepted',
  reject: 'Rejected',
  undo: 'Pending',
};

/** A suggestion's rectangles on the page shown, as percentages of the page. */
interface OverlayMark {
  id: number;
  number: number;
  status: SuggestionStatus;
  selected: boolean;
  style: CategoryStyle;
  boxes: PageFraction[];
}

/**
 * One document and its review: the suggestion list with Accept, Reject and Accept all occurrences, the
 * extracted text (the accessible view, and the source of truth for detection) and the page images
 * rendered by pdf.js with the suggestions drawn over them. Selecting a suggestion in any of the three
 * selects it in the others.
 */
@Component({
  selector: 'app-document-view',
  imports: [DatePipe, RouterLink, SuggestionListbox],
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
  protected readonly statusWords = statusWords;
  protected readonly statusSymbols = statusSymbols;
  protected readonly statusMeanings = statusMeanings;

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
  private readonly geometry = signal<PageGeometry | null>(null);

  protected readonly suggestions = signal<SuggestionList | null>(null);
  protected readonly suggestionsState = signal<LoadState>('idle');
  protected readonly selectedId = signal<number | null>(null);
  protected readonly deciding = signal(false);
  protected readonly reviewError = signal<string | null>(null);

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

  protected readonly rows = computed<ReviewRow[]>(() => {
    const list = this.suggestions();
    const t = this.text();
    return list && t ? reviewRows(list.suggestions, t) : [];
  });

  protected readonly selectedRow = computed(
    () => this.rows().find((r) => r.id === this.selectedId()) ?? null,
  );

  protected readonly canReview = computed(() => this.suggestions()?.canReview ?? false);

  protected readonly progress = computed(() => this.suggestions()?.progress ?? null);

  protected readonly progressSummary = computed(() => {
    const p = this.progress();
    return p ? progressText(p) : '';
  });

  /** Documents extracted before rule detection existed have no detection run. */
  protected readonly neverChecked = computed(() => this.suggestions()?.runs.length === 0);

  protected readonly rulesVersion = computed(
    () => this.suggestions()?.runs.find((r) => r.kind === 'Rules')?.version ?? null,
  );

  protected readonly pages = computed(() => {
    const t = this.text();
    return t ? textPages(t, this.suggestions()?.suggestions ?? []) : [];
  });

  protected readonly wordCount = computed(() => this.text()?.words.length ?? 0);

  protected readonly rowById = computed(() => new Map(this.rows().map((r) => [r.id, r])));

  protected readonly overlayMarks = computed<OverlayMark[]>(() => {
    const g = this.geometry();
    const page = this.page();
    if (!g || g.pageNumber !== page) {
      return [];
    }
    const selected = this.selectedId();
    return this.rows()
      .map((row) => ({
        id: row.id,
        number: row.number,
        status: row.suggestion.status,
        selected: row.id === selected,
        style: row.style,
        boxes: row.suggestion.regions
          .filter((r) => r.pageNumber === page)
          .map((r) => g.toFraction(r.x0, r.y0, r.x1, r.y1)),
      }))
      .filter((m) => m.boxes.length > 0);
  });

  /** The categories marked on the page shown, for the legend. */
  protected readonly legend = computed(() => {
    const seen = new Map<string, CategoryStyle & { name: string }>();
    for (const mark of this.overlayMarks()) {
      const row = this.rowById().get(mark.id)!;
      seen.set(row.suggestion.category, {
        ...categoryStyle(row.suggestion.category),
        name: row.suggestion.categoryName,
      });
    }
    return [...seen.values()];
  });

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
          if (this.hasContent() && this.suggestionsState() === 'idle') {
            this.loadSuggestions(d.id);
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
        // Measured on the column, not the stage around the canvas, which shrinks to fit the canvas.
        const column = canvas.closest<HTMLElement>('.page-canvas')?.clientWidth;
        const width = Math.min(column || maxPageWidth, maxPageWidth);
        pdf.render(page, canvas, width).then(
          (geometry) => {
            if (geometry.pageNumber === this.page()) {
              this.geometry.set(geometry);
            }
          },
          () => this.pdfState.set('error'),
        );
      }
    });

    // The selection drives the views: the page view turns to the suggestion's page, the text view
    // scrolls its mark into view.
    effect(() => {
      const id = this.selectedId();
      const view = this.view();
      if (id === null) {
        return;
      }
      untracked(() => {
        const row = this.rowById().get(id);
        if (!row) {
          return;
        }
        if (view === 'pages') {
          if (row.pages.length > 0 && !row.pages.includes(this.page())) {
            this.page.set(row.pages[0]);
          }
        } else {
          afterNextRender(
            () => document.getElementById(`mark-${id}`)?.scrollIntoView?.({ block: 'nearest' }),
            { injector: this.injector },
          );
        }
      });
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
    const marks = this.overlayMarks().length;
    const marked =
      marks === 0
        ? 'No suggestions are marked on this page.'
        : `${marks} ${marks === 1 ? 'suggestion is' : 'suggestions are'} marked on this page; they are listed under Review suggestions.`;
    return `Page ${this.page()} of ${this.pageCount()} of ${d?.fileName ?? 'the document'}, as an image. ${marked} The same text is in the extracted text view.`;
  }

  protected percent(fraction: number): number {
    return fraction * 100;
  }

  /** A click on a mark in the text or on the page selects the suggestion and moves focus to the list. */
  protected selectFromView(id: number): void {
    this.selectedId.set(id);
    afterNextRender(() => document.getElementById(`suggestion-option-${id}`)?.focus(), {
      injector: this.injector,
    });
  }

  protected onListAction(event: { id: number; action: ReviewAction }): void {
    this.decide(event.id, event.action);
  }

  protected decide(id: number, decision: Decision): void {
    const row = this.rowById().get(id);
    if (!row || this.deciding() || !this.canReview()) {
      return;
    }
    const s = row.suggestion;
    if (decision !== 'acceptAll' && s.status === decisionStatus[decision]) {
      this.announcement.set(
        `Item ${row.number} is already ${statusWords[s.status].toLowerCase()}.`,
      );
      return;
    }

    this.deciding.set(true);
    this.reviewError.set(null);
    const call: Observable<SuggestionDecision> =
      decision === 'acceptAll'
        ? this.documents.acceptAllOccurrences(id, s.rowVersion)
        : this.documents.decide(id, decisionStatus[decision], s.rowVersion);

    call.subscribe({
      next: (result) => {
        this.deciding.set(false);
        this.applyDecision(result);
        this.announcement.set(this.decisionMessage(row, decision, result));
      },
      error: (e: unknown) => {
        this.deciding.set(false);
        const p = toProblem(e);
        if (p.status === 409) {
          this.reviewError.set(
            `${p.title}. ${p.detail ?? ''} The suggestions have been reloaded with the latest changes.`.replace(
              /\s+/g,
              ' ',
            ),
          );
          this.reloadSuggestions();
        } else {
          this.reviewError.set(p.detail ?? p.title);
        }
      },
    });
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
        this.suggestionsState.set('idle');
        this.suggestions.set(null);
        this.selectedId.set(null);
        this.geometry.set(null);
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

  private applyDecision(result: SuggestionDecision): void {
    this.suggestions.update(
      (list) =>
        list && {
          ...list,
          documentStatus: result.documentStatus,
          progress: result.progress,
          suggestions: applyUpdates(list.suggestions, result.updated),
        },
    );
    this.doc.update((d) =>
      d && d.status !== result.documentStatus ? { ...d, status: result.documentStatus } : d,
    );
  }

  /** Announces the result and, after an accept or reject, moves on to the next pending suggestion. */
  private decisionMessage(row: ReviewRow, decision: Decision, result: SuggestionDecision): string {
    let message: string;
    if (decision === 'acceptAll') {
      const total = result.updated.length;
      message =
        result.skipped === 0
          ? `Accepted all ${total} occurrences of item ${row.number}.`
          : `Accepted ${total - result.skipped} of ${total} occurrences of item ${row.number}; ${result.skipped} rejected ${result.skipped === 1 ? 'occurrence was' : 'occurrences were'} left as ${result.skipped === 1 ? 'it was' : 'they were'}.`;
    } else if (decision === 'undo') {
      message = `Item ${row.number} is pending again.`;
    } else {
      message = `${statusWords[decisionStatus[decision]]} item ${row.number}.`;
    }

    if (result.progress.pending === 0) {
      return `${message} All ${result.progress.total} suggestions are decided.`;
    }
    message += ` ${pendingText(result.progress)}.`;

    if (decision !== 'undo') {
      const rows = this.rows();
      const next = nextPendingIndex(
        rows,
        rows.findIndex((r) => r.id === row.id),
      );
      if (next !== null) {
        this.selectedId.set(rows[next].id);
        message += ` Now on item ${rows[next].number}.`;
      }
    }
    return message;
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

  private loadSuggestions(id: number): void {
    this.suggestionsState.set('loading');
    this.documents.suggestions(id).subscribe({
      next: (list) => {
        this.suggestions.set(list);
        this.suggestionsState.set('ready');
      },
      error: () => this.suggestionsState.set('error'),
    });
  }

  /** After a conflict: fetches the latest decisions and keeps the selection. */
  private reloadSuggestions(): void {
    const d = this.doc();
    if (!d) {
      return;
    }
    this.documents.suggestions(d.id).subscribe({
      next: (list) => {
        this.suggestions.set(list);
        this.doc.update((doc) =>
          doc && doc.status !== list.documentStatus ? { ...doc, status: list.documentStatus } : doc,
        );
      },
      error: () => this.suggestionsState.set('error'),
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
