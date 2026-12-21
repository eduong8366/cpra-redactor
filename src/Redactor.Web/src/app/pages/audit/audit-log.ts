import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuditEvent, ChainVerification, PagedResult } from '../../core/api-types';
import { toProblem } from '../../core/problem';
import { actionLabel, AuditFilter, AuditService } from './audit.service';

type LoadState = 'loading' | 'ready' | 'error';
type VerifyState = 'idle' | 'running' | 'done' | 'error';

@Component({
  selector: 'app-audit-log',
  imports: [ReactiveFormsModule, RouterLink, DatePipe],
  templateUrl: './audit-log.html',
  styleUrl: './audit-log.scss',
})
export class AuditLog {
  private readonly audit = inject(AuditService);
  private readonly router = inject(Router);

  /** Query parameters, bound by the router. */
  readonly requestId = input<string>();
  readonly from = input<string>();
  readonly to = input<string>();
  readonly page = input<string>();

  protected readonly actionLabel = actionLabel;
  protected readonly form = inject(FormBuilder).nonNullable.group({
    requestId: '',
    from: '',
    to: '',
  });

  protected readonly state = signal<LoadState>('loading');
  protected readonly result = signal<PagedResult<AuditEvent> | null>(null);
  protected readonly verifyState = signal<VerifyState>('idle');
  protected readonly verification = signal<ChainVerification | null>(null);
  protected readonly verifyError = signal('');

  private readonly filter = computed<AuditFilter>(() => {
    const id = Number(this.requestId());
    return {
      requestId: Number.isInteger(id) && id > 0 ? id : null,
      from: this.from() || null,
      to: this.to() || null,
      page: Math.max(1, Number(this.page()) || 1),
    };
  });

  protected readonly pageCount = computed(() => {
    const r = this.result();
    return r ? Math.max(1, Math.ceil(r.total / r.pageSize)) : 1;
  });

  protected readonly summary = computed(() => {
    const r = this.result();
    if (this.state() === 'loading') {
      return 'Loading audit events…';
    }
    if (this.state() === 'error' || !r) {
      return 'The audit log could not be loaded.';
    }
    if (r.total === 0) {
      return 'No audit events match these filters.';
    }
    const first = (r.page - 1) * r.pageSize + 1;
    return `Showing events ${first}–${first + r.items.length - 1} of ${r.total}, newest first.`;
  });

  constructor() {
    effect(() => {
      const filter = this.filter();
      untracked(() => {
        this.form.setValue({
          requestId: filter.requestId?.toString() ?? '',
          from: filter.from ?? '',
          to: filter.to ?? '',
        });
        this.load(filter);
      });
    });
  }

  protected load(filter: AuditFilter = this.filter()): void {
    this.state.set('loading');
    this.audit.query(filter).subscribe({
      next: (r) => {
        this.result.set(r);
        this.state.set('ready');
      },
      error: () => this.state.set('error'),
    });
  }

  protected applyFilters(): void {
    const { requestId, from, to } = this.form.getRawValue();
    void this.router.navigate([], {
      queryParams: { requestId: requestId || null, from: from || null, to: to || null, page: null },
    });
  }

  protected clearFilters(): void {
    void this.router.navigate([], { queryParams: {} });
  }

  protected goToPage(page: number): void {
    void this.router.navigate([], {
      queryParams: { page: page > 1 ? page : null },
      queryParamsHandling: 'merge',
    });
  }

  protected verify(): void {
    if (this.verifyState() === 'running') {
      return;
    }
    this.verifyState.set('running');
    this.audit.verifyChain().subscribe({
      next: (v) => {
        this.verification.set(v);
        this.verifyState.set('done');
      },
      error: (e: unknown) => {
        this.verifyError.set(toProblem(e).title);
        this.verifyState.set('error');
      },
    });
  }

  /** Details are stored as JSON of identifiers and field names; shown compactly. */
  protected details(json: string): string {
    try {
      const value = JSON.parse(json) as Record<string, unknown>;
      const parts = Object.entries(value)
        .filter(([, v]) => v !== null && v !== undefined)
        .map(([k, v]) => `${k}: ${Array.isArray(v) ? v.join(', ') : String(v)}`);
      return parts.join('; ');
    } catch {
      return json;
    }
  }
}
