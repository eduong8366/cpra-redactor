import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { RecordsRequest, RequestStatus } from '../../core/api-types';
import { toProblem } from '../../core/problem';
import { ErrorSummary, SummaryItem } from '../../shared/error-summary';
import { requestStatuses, statusLabel, todayIso } from './request-labels';
import { RequestsService } from './requests.service';

const descriptionMax = 2000;

type Field = 'description' | 'receivedDate' | 'status';

/** Creates a request (no id) or edits one (route parameter id). */
@Component({
  selector: 'app-request-form',
  imports: [ReactiveFormsModule, RouterLink, ErrorSummary, DatePipe],
  templateUrl: './request-form.html',
})
export class RequestForm {
  private readonly requests = inject(RequestsService);
  private readonly router = inject(Router);

  /** Route parameter; absent on /requests/new. */
  readonly id = input<string>();

  protected readonly statuses = requestStatuses;
  protected readonly statusLabel = statusLabel;
  protected readonly descriptionMax = descriptionMax;
  protected readonly today = todayIso();

  protected readonly form = inject(FormBuilder).nonNullable.group({
    description: '',
    receivedDate: todayIso(),
    status: 'Open' as RequestStatus,
  });

  protected readonly request = signal<RecordsRequest | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly errors = signal<SummaryItem[]>([]);
  protected readonly conflict = signal(false);
  protected readonly busy = signal(false);
  /** Confirmation text for the live region. */
  protected readonly saved = signal('');

  protected readonly isEdit = computed(() => this.id() !== undefined);
  protected readonly descriptionLength = toSignal(this.form.controls.description.valueChanges, {
    initialValue: '',
  });

  constructor() {
    effect(() => {
      const id = this.id();
      if (id !== undefined) {
        untracked(() => this.load(Number(id)));
      }
    });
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
      error: (e: unknown) => {
        this.busy.set(false);
        const problem = toProblem(e);
        if (problem.status === 409) {
          this.conflict.set(true);
          this.errors.set([
            {
              field: 'description',
              message:
                'Someone else changed this request after you opened it. Load the latest version, then make your change again.',
            },
          ]);
          return;
        }
        const fieldErrors = Object.entries(problem.fieldErrors).flatMap(([field, messages]) =>
          messages.map((message) => ({ field, message })),
        );
        this.errors.set(
          fieldErrors.length > 0
            ? fieldErrors
            : [{ field: 'description', message: problem.detail ?? problem.title }],
        );
      },
    });
  }

  private show(r: RecordsRequest): void {
    this.request.set(r);
    this.form.setValue({
      description: r.description,
      receivedDate: r.receivedDate,
      status: r.status,
    });
    const created = (history.state as { created?: string } | null)?.created;
    if (created && created === r.requestNumber && !this.saved()) {
      this.saved.set(`Request ${created} created.`);
    }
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
