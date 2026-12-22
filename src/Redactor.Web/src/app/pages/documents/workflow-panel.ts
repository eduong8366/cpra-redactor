import { DatePipe } from '@angular/common';
import {
  afterNextRender,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  Injector,
  input,
  output,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { DocumentStatus, ExportDetail, WorkflowState } from '../../core/api-types';
import { toProblem } from '../../core/problem';
import { documentStatusLabel, formatBytes } from './documents.service';
import { WorkflowService } from './workflow.service';

type Step = 'submit' | 'approve' | 'return' | 'export';

const commentMax = 1000;

/**
 * Approval and export for one document: the reviewer submits a fully decided review, a supervisor
 * approves it or returns it with a comment, and an approved document is exported. The export is
 * redacted, sanitized and verified on the server; the panel shows each check's result in words and
 * offers the download only when every check passed.
 */
@Component({
  selector: 'app-workflow-panel',
  imports: [DatePipe],
  templateUrl: './workflow-panel.html',
})
export class WorkflowPanel {
  private readonly service = inject(WorkflowService);
  private readonly injector = inject(Injector);

  readonly documentId = input.required<number>();
  /** Changes whenever the review changes, so the pending count and the actions are fetched again. */
  readonly reviewKey = input<unknown>(null);
  /** The document's status after a step, so the review screen can lock or reopen its decisions. */
  readonly statusChanged = output<DocumentStatus>();

  protected readonly commentMax = commentMax;
  protected readonly statusLabel = documentStatusLabel;
  protected readonly formatBytes = formatBytes;

  protected readonly state = signal<WorkflowState | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly working = signal<Step | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly announcement = signal('');
  protected readonly comment = signal('');
  protected readonly commentError = signal<string | null>(null);
  protected readonly latestExport = signal<ExportDetail | null>(null);

  protected readonly canAct = computed(() => {
    const s = this.state();
    return s !== null && (s.canSubmit || s.canDecide || s.canReturn || s.canExport);
  });

  /** The supervisor's decision form: shown while a decision (approve or return) is possible. */
  protected readonly showDecision = computed(() => {
    const s = this.state();
    return s !== null && (s.canDecide || s.canReturn);
  });

  protected readonly failedChecks = computed(
    () => this.latestExport()?.report.checks.filter((c) => !c.passed).length ?? 0,
  );

  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');
  private readonly commentBox = viewChild<ElementRef<HTMLTextAreaElement>>('commentBox');
  private readonly reportHeading = viewChild<ElementRef<HTMLElement>>('reportHeading');

  constructor() {
    effect(() => {
      const id = this.documentId();
      this.reviewKey();
      untracked(() => this.load(id));
    });
  }

  protected onComment(event: Event): void {
    this.comment.set((event.target as HTMLTextAreaElement).value);
    this.commentError.set(null);
  }

  protected submit(): void {
    this.run('submit', this.service.submit(this.documentId()), 'Submitted for approval.');
  }

  protected approve(): void {
    const comment = this.comment().trim();
    if (comment.length > commentMax) {
      this.showCommentError(`Keep the comment under ${commentMax} characters.`);
      return;
    }
    this.run(
      'approve',
      this.service.approve(this.documentId(), comment || null),
      'Approved. The document can now be exported.',
    );
  }

  protected returnForReview(): void {
    const comment = this.comment().trim();
    if (!comment) {
      this.showCommentError('Say what the reviewer should change.');
      return;
    }
    if (comment.length > commentMax) {
      this.showCommentError(`Keep the comment under ${commentMax} characters.`);
      return;
    }
    this.run(
      'return',
      this.service.return(this.documentId(), comment),
      'Returned to the reviewer. Decisions can be changed again.',
    );
  }

  protected export(): void {
    if (this.working()) {
      return;
    }
    this.working.set('export');
    this.error.set(null);
    this.announcement.set('Redacting and checking the export. This can take a few seconds.');
    this.service.createExport(this.documentId()).subscribe({
      next: (detail) => {
        this.working.set(null);
        this.latestExport.set(detail);
        this.announcement.set(
          detail.verificationPassed
            ? 'Export ready. Every check passed; the redacted PDF can be downloaded.'
            : `The export failed ${this.failedChecks()} of ${detail.report.checks.length} checks and cannot be downloaded. The report lists what failed.`,
        );
        this.refresh(detail.verificationPassed ? 'Exported' : null);
        afterNextRender(() => this.reportHeading()?.nativeElement.focus(), {
          injector: this.injector,
        });
      },
      error: (e: unknown) => this.fail(e),
    });
  }

  private run(step: Step, request: ReturnType<WorkflowService['submit']>, done: string): void {
    if (this.working()) {
      return;
    }
    this.working.set(step);
    this.error.set(null);
    request.subscribe({
      next: (state) => {
        this.working.set(null);
        this.comment.set('');
        this.apply(state);
        this.announcement.set(done);
        this.statusChanged.emit(state.status);
        // The button that was pressed is gone: focus moves to the panel's heading.
        afterNextRender(() => this.heading()?.nativeElement.focus(), { injector: this.injector });
      },
      error: (e: unknown) => this.fail(e),
    });
  }

  private fail(e: unknown): void {
    this.working.set(null);
    const p = toProblem(e);
    const field = p.fieldErrors['comment']?.[0];
    if (field) {
      this.showCommentError(field);
      return;
    }
    this.error.set(p.detail ? `${p.title}. ${p.detail}` : `${p.title}.`);
    this.load(this.documentId());
  }

  private showCommentError(message: string): void {
    this.commentError.set(message);
    afterNextRender(() => this.commentBox()?.nativeElement.focus(), { injector: this.injector });
  }

  private refresh(status: DocumentStatus | null): void {
    this.service.get(this.documentId()).subscribe({
      next: (state) => {
        this.state.set(state);
        if (status) {
          this.statusChanged.emit(state.status);
        }
      },
    });
  }

  private load(id: number): void {
    this.service.get(id).subscribe({
      next: (state) => {
        this.loadError.set(null);
        this.apply(state);
      },
      error: () => this.loadError.set('The approval status could not be loaded.'),
    });
  }

  /** Keeps the latest export's report on screen; fetches it when the document already has one. */
  private apply(state: WorkflowState): void {
    this.state.set(state);
    const latest = state.exports[0];
    if (!latest) {
      this.latestExport.set(null);
    } else if (
      this.latestExport()?.id !== latest.id ||
      this.latestExport()?.canDownload !== latest.canDownload
    ) {
      this.service.getExport(latest.id).subscribe({
        next: (detail) => this.latestExport.set(detail),
        error: () => this.latestExport.set(null),
      });
    }
  }

  protected fileUrl(id: number): string {
    return this.service.fileUrl(id);
  }
}
