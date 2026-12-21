import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { DeadlineFilter, PagedResult, RecordsRequest, RequestStatus } from '../../core/api-types';
import { toProblem } from '../../core/problem';
import { DeadlineBadge } from '../../shared/deadline-badge';
import { deadlineFilterLabel, deadlineFilters } from './deadline-labels';
import { requestStatuses, statusLabel } from './request-labels';
import { ListFilters, RequestsService } from './requests.service';

type LoadState = 'loading' | 'ready' | 'error';

@Component({
  selector: 'app-request-list',
  imports: [RouterLink, DatePipe, DeadlineBadge],
  templateUrl: './request-list.html',
})
export class RequestList {
  private readonly requests = inject(RequestsService);
  private readonly router = inject(Router);

  /** Query parameters, bound by the router so filters survive reloads and can be shared. */
  readonly status = input<string>();
  readonly deadline = input<string>();
  readonly page = input<string>();

  protected readonly statuses = requestStatuses;
  protected readonly statusLabel = statusLabel;
  protected readonly deadlineFilters = deadlineFilters;
  protected readonly deadlineFilterLabel = deadlineFilterLabel;

  protected readonly state = signal<LoadState>('loading');
  protected readonly result = signal<PagedResult<RecordsRequest> | null>(null);
  protected readonly errorMessage = signal('');

  protected readonly selectedStatus = computed<RequestStatus | null>(() => {
    const value = this.status();
    return requestStatuses.find((s) => s === value) ?? null;
  });

  protected readonly selectedDeadline = computed<DeadlineFilter | null>(() => {
    const value = this.deadline();
    return deadlineFilters.find((d) => d === value) ?? null;
  });

  protected readonly filters = computed<ListFilters>(() => ({
    status: this.selectedStatus(),
    deadline: this.selectedDeadline(),
  }));

  protected readonly currentPage = computed(() => Math.max(1, Number(this.page()) || 1));

  protected readonly pageCount = computed(() => {
    const r = this.result();
    return r ? Math.max(1, Math.ceil(r.total / r.pageSize)) : 1;
  });

  protected readonly caption = computed(() =>
    this.selectedDeadline()
      ? 'Records requests, soonest deadline first'
      : 'Records requests, newest received first',
  );

  /** Read out after each load so screen-reader users know the table changed. */
  protected readonly summary = computed(() => {
    const r = this.result();
    switch (this.state()) {
      case 'loading':
        return 'Loading requests…';
      case 'error':
        return this.errorMessage();
      case 'ready': {
        if (!r || r.total === 0) {
          return this.emptyMessage();
        }
        const first = (r.page - 1) * r.pageSize + 1;
        const last = first + r.items.length - 1;
        return `Showing ${first}–${last} of ${r.total} requests.`;
      }
    }
  });

  constructor() {
    effect(() => {
      const filters = this.filters();
      const page = this.currentPage();
      untracked(() => this.load(filters, page));
    });
  }

  protected load(filters: ListFilters, page: number): void {
    this.state.set('loading');
    this.requests.list(filters, page).subscribe({
      next: (r) => {
        this.result.set(r);
        this.state.set('ready');
      },
      error: (e: unknown) => {
        this.errorMessage.set(`Requests could not be loaded. ${toProblem(e).title}.`);
        this.state.set('error');
      },
    });
  }

  protected filter(name: 'status' | 'deadline', event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    void this.router.navigate([], {
      queryParams: { [name]: value || null, page: null },
      queryParamsHandling: 'merge',
    });
  }

  protected goToPage(page: number): void {
    void this.router.navigate([], {
      queryParams: { page: page > 1 ? page : null },
      queryParamsHandling: 'merge',
    });
  }

  private emptyMessage(): string {
    const status = this.selectedStatus();
    const deadline = this.selectedDeadline();
    if (deadline === 'Overdue') {
      return status
        ? `No overdue ${statusLabel(status).toLowerCase()} requests.`
        : 'No overdue requests.';
    }
    if (deadline === 'DueSoon') {
      return status
        ? `No ${statusLabel(status).toLowerCase()} requests are due soon.`
        : 'No requests are due soon.';
    }
    return status ? `No ${statusLabel(status).toLowerCase()} requests.` : 'No requests yet.';
  }
}
