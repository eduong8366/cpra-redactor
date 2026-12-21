import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';

type CheckState = 'checking' | 'ok' | 'error';

@Component({
  selector: 'app-status',
  templateUrl: './status.html',
  styleUrl: './status.scss',
})
export class Status implements OnInit {
  private readonly http = inject(HttpClient);

  protected readonly api = signal<CheckState>('checking');

  ngOnInit(): void {
    this.check();
  }

  protected check(): void {
    this.api.set('checking');
    this.http.get<{ status: string }>('/api/v1/ping').subscribe({
      next: (r) => this.api.set(r.status === 'ok' ? 'ok' : 'error'),
      error: () => this.api.set('error'),
    });
  }

  protected label(state: CheckState): string {
    switch (state) {
      case 'checking':
        return 'Checking…';
      case 'ok':
        return 'Operational';
      case 'error':
        return 'Unavailable';
    }
  }
}
