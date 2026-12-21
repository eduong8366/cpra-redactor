import { DatePipe, formatDate } from '@angular/common';
import {
  Component,
  computed,
  effect,
  inject,
  input,
  LOCALE_ID,
  signal,
  untracked,
} from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import {
  DeadlinePreview,
  ExtensionReason,
  Holiday,
  RecordsRequest,
  RequestDeadlinePreview,
  RequestStatus,
} from '../../core/api-types';
import { AuthService } from '../../core/auth.service';
import { toProblem } from '../../core/problem';
import { DeadlineBadge } from '../../shared/deadline-badge';
import { ErrorSummary, SummaryItem } from '../../shared/error-summary';
import { dayTypeLabel, extensionReasonLabel, extensionReasons } from './deadline-labels';
import { requestStatuses, statusLabel, todayIso } from './request-labels';
import { RequestDocuments } from './request-documents';
import { RequestsService } from './requests.service';

const descriptionMax = 2000;
const isoDate = /^\d{4}-\d{2}-\d{2}$/;

type Field = 'description' | 'receivedDate' | 'status' | 'extensionReason';

type PreviewState =
  | { kind: 'none' }
  | { kind: 'loading' }
  | { kind: 'ready'; preview: DeadlinePreview }
  | { kind: 'error' };

/** Creates a request (no id) or edits one (route parameter id). */
@Component({
  selector: 'app-request-form',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    ErrorSummary,
    DatePipe,
    DeadlineBadge,
    RequestDocuments,
  ],
  templateUrl: './request-form.html',
})
export class RequestForm {
  private readonly requests = inject(RequestsService);
  private readonly router = inject(Router);
  private readonly locale = inject(LOCALE_ID);
  protected readonly auth = inject(AuthService);

  /** Route parameter; absent on /requests/new. */
  readonly id = input<string>();

  protected readonly statuses = requestStatuses;
  protected readonly statusLabel = statusLabel;
  protected readonly descriptionMax = descriptionMax;
  protected readonly today = todayIso();
  protected readonly extensionReasons = extensionReasons;
  protected readonly extensionReasonLabel = extensionReasonLabel;
  protected readonly dayTypeLabel = dayTypeLabel;

  protected readonly form = inject(FormBuilder).nonNullable.group({
    description: '',
    receivedDate: todayIso(),
    status: 'Open' as RequestStatus,
  });

  protected readonly extensionForm = inject(FormBuilder).nonNullable.group({
    reason: '' as ExtensionReason | '',
  });

  protected readonly request = signal<RecordsRequest | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly errors = signal<SummaryItem[]>([]);
  protected readonly conflict = signal(false);
  protected readonly busy = signal(false);
  /** Confirmation text for the live region. */
  protected readonly saved = signal('');

  /** Edit page: the extension preview for the saved request. */
  protected readonly requestDeadline = signal<RequestDeadlinePreview | null>(null);

  protected readonly isEdit = computed(() => this.id() !== undefined);

  protected readonly previewKind = computed(() => this.preview().kind);
  protected readonly previewReady = computed(() => {
    const state = this.preview();
    return state.kind === 'ready' ? state.preview : null;
  });
  protected readonly descriptionLength = toSignal(this.form.controls.description.valueChanges, {
    initialValue: '',
  });

  /** New-request page: the deadline the chosen received date would get, recalculated as it changes. */
  private readonly receivedDate = toSignal(this.form.controls.receivedDate.valueChanges, {
    initialValue: this.form.controls.receivedDate.value,
  });

  // Read through a signal so the id input is known before the first preview is requested.
  private readonly previewDate = computed(() => (this.isEdit() ? null : this.receivedDate()));

  private readonly preview = toSignal(
    toObservable(this.previewDate).pipe(
      switchMap((date) => {
        if (date === null || !isoDate.test(date) || date > this.today) {
          return of<PreviewState>({ kind: 'none' });
        }
        return this.requests.previewDeadline(date).pipe(
          map((preview): PreviewState => ({ kind: 'ready', preview })),
          catchError(() => of<PreviewState>({ kind: 'error' })),
          startWith<PreviewState>({ kind: 'loading' }),
        );
      }),
    ),
    { initialValue: { kind: 'none' } as PreviewState },
  );

  constructor() {
    effect(() => {
      const id = this.id();
      if (id !== undefined) {
        untracked(() => this.load(Number(id)));
      }
    });
  }

  protected holidayList(holidays: Holiday[]): string {
    return holidays
      .map((h) => `${h.name} (${formatDate(h.date, 'MMM d', this.locale, 'UTC')})`)
      .join(', ');
  }

  protected receivedDateDescribedBy(): string | null {
    const ids = [
      this.fieldError('receivedDate') ? 'receivedDate-error' : null,
      this.isEdit() ? null : 'deadline-preview',
    ].filter((id) => id !== null);
    return ids.length > 0 ? ids.join(' ') : null;
  }

  protected fieldError(field: Field): string | null {
    return this.errors().find((e) => e.field === field)?.message ?? null;
  }

  protected load(id: number): void {
    this.loadError.set(null);
    this.requests.get(id).subscribe({
      next: (r) => this.show(r),
      error: (e: unknown) => {
        const problem = toProblem(e);
        this.loadError.set(
          problem.status === 404 ? 'This request does not exist.' : `${problem.title}.`,
        );
      },
    });
  }

  /** Discards local edits after a conflict and shows the version someone else saved. */
  protected reloadLatest(): void {
    this.conflict.set(false);
    this.errors.set([]);
    this.saved.set('');
    this.load(Number(this.id()));
  }

  protected submit(): void {
    if (this.busy()) {
      return;
    }

    const value = this.form.getRawValue();
    const problems = this.validate(value.description, value.receivedDate);
    this.errors.set(problems);
    this.saved.set('');
    if (problems.length > 0) {
      return;
    }

    this.busy.set(true);
    const current = this.request();
    const save$ = current
      ? this.requests.update(current.id, { ...value, rowVersion: current.rowVersion })
      : this.requests.create({ description: value.description, receivedDate: value.receivedDate });

    save$.subscribe({
      next: (r) => {
        this.busy.set(false);
        if (current) {
          this.show(r);
          this.saved.set(`Changes to ${r.requestNumber} saved.`);
        } else {
          void this.router.navigate(['/requests', r.id], {
            state: { created: r.requestNumber },
          });
        }
      },
      error: (e: unknown) => this.fail(e, 'description'),
    });
  }

  protected extend(): void {
    const current = this.request();
    if (this.busy() || !current) {
      return;
    }

    const reason = this.extensionForm.getRawValue().reason;
    this.saved.set('');
    if (!reason) {
      this.errors.set([
        {
          field: 'extensionReason',
          message: 'Choose the unusual circumstance that requires more time',
        },
      ]);
      return;
    }

    this.errors.set([]);
    this.busy.set(true);
    this.requests.extend(current.id, reason, current.rowVersion).subscribe({
      next: (r) => {
        this.busy.set(false);
        this.show(r);
        this.extensionForm.reset();
        this.saved.set(
          `Deadline for ${r.requestNumber} extended to ${formatDate(r.deadline.dueDate, 'fullDate', this.locale, 'UTC')}.`,
        );
      },
      error: (e: unknown) => this.fail(e, 'extensionReason'),
    });
  }

  private fail(e: unknown, fallbackField: Field): void {
    this.busy.set(false);
    const problem = toProblem(e);
    if (problem.status === 409) {
      this.conflict.set(true);
      this.errors.set([
        {
          field: fallbackField,
          message:
            'Someone else changed this request after you opened it. Load the latest version, then make your change again.',
        },
      ]);
      return;
    }
    const fieldErrors = Object.entries(problem.fieldErrors).flatMap(([field, messages]) =>
      messages.map((message) => ({
        // The API reports extension problems under "extension"; show them by the reason field.
        field: field === 'extension' ? 'extensionReason' : field,
        message,
      })),
    );
    this.errors.set(
      fieldErrors.length > 0
        ? fieldErrors
        : [{ field: fallbackField, message: problem.detail ?? problem.title }],
    );
  }

  private show(r: RecordsRequest): void {
    this.request.set(r);
    this.form.setValue({
      description: r.description,
      receivedDate: r.receivedDate,
      status: r.status,
    });
    const state = history.state as { created?: string; documentDeleted?: string } | null;
    const created = state?.created;
    if (created && created === r.requestNumber && !this.saved()) {
      this.saved.set(`Request ${created} created.`);
    }
    if (state?.documentDeleted && !this.saved()) {
      this.saved.set(`Document ${state.documentDeleted} deleted.`);
    }
    this.loadRequestDeadline(r.id);
  }

  private loadRequestDeadline(id: number): void {
    this.requests.requestDeadline(id).subscribe({
      next: (p) => this.requestDeadline.set(p),
      // The deadline itself is on the request; only the extension preview is missing.
      error: () => this.requestDeadline.set(null),
    });
  }

  private validate(description: string, receivedDate: string): SummaryItem[] {
    const problems: SummaryItem[] = [];
    const trimmed = description.trim();
    if (!trimmed) {
      problems.push({
        field: 'description',
        message: 'Enter a description of the records requested',
      });
    } else if (trimmed.length > descriptionMax) {
      problems.push({
        field: 'description',
        message: `The description must be ${descriptionMax} characters or fewer`,
      });
    }
    if (!receivedDate) {
      problems.push({ field: 'receivedDate', message: 'Enter the date the request was received' });
    } else if (receivedDate > this.today) {
      problems.push({
        field: 'receivedDate',
        message: 'The received date cannot be in the future',
      });
    }
    return problems;
  }
}
