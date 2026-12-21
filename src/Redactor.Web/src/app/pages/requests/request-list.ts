import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { PagedResult, RecordsRequest, RequestStatus } from '../../core/api-types';
import { toProblem } from '../../core/problem';
import { requestStatuses, statusLabel } from './request-labels';
import { RequestsService } from './requests.service';

type LoadState = 'loading' | 'ready' | 'error';

@Component({
  selector: 'app-request-list',
  imports: [RouterLink, DatePipe],
  templateUrl: './request-list.html',
})
export class RequestList {
  private readonly requests = inject(RequestsService);
  private readonly router = inject(Router);

  /** Query parameters, bound by the router so filters survive reloads and can be shared. */
  readonly status = input<string>();
  readonly page = input<string>();

  protected readonly statuses = requestStatuses;
  protected readonly statusLabel = statusLabel;

  protected readonly state = signal<LoadState>('loading');
  protected readonly result = signal<PagedResult<RecordsRequest> | null>(null);
  protected readonly errorMessage = signal('');

  protected readonly selectedStatus = computed<RequestStatus | null>(() => {
    const value = this.status();
    return requestStatuses.find((s) => s === value) ?? null;
  });

  protected readonly currentPage = computed(() => Math.max(1, Number(this.page()) || 1));

  protected readonly pageCount = computed(() => {
    const r = this.result();
    return r ? Math.max(1, Math.ceil(r.total / r.pageSize)) : 1;
  });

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
          return this.selectedStatus()
            ? `No ${statusLabel(this.selectedStatus()!).toLowerCase()} requests.`
            : 'No requests yet.';
        }
        const first = (r.page - 1) * r.pageSize + 1;
        const last = first + r.items.length - 1;
        return `Showing ${first}–${last} of ${r.total} requests.`;
      }
    }
  });

  constructor() {
    effect(() => {
      const status = this.selectedStatus();
      const page = this.currentPage();
      untracked(() => this.load(status, page));
    });
  }

  protected load(status: RequestStatus | null, page: number): void {
    this.state.set('loading');
    this.requests.list(status, page).subscribe({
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

  protected filter(event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    void this.router.navigate([], {
      queryParams: { status: value || null, page: null },
      queryParamsHandling: 'merge',
    });
  }

  protected goToPage(page: number): void {
    void this.router.navigate([], {
      queryParams: { page: page > 1 ? page : null },
      queryParamsHandling: 'merge',
    });
  }
}
