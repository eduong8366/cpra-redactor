import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import {
  CategoryOption,
  DocumentStatus,
  ManualRedaction,
  DocumentSummary,
  DocumentText,
  SuggestionDecision,
  SuggestionList,
  SuggestionStatus,
} from '../../core/api-types';

/** Matches the API's demo caps; the API enforces them, this only gives earlier feedback. */
export const maxFileBytes = 10 * 1024 * 1024;
export const maxPages = 30;

/** Statuses in which the worker has not finished with the document yet. */
export const processingStatuses: readonly DocumentStatus[] = ['Uploaded', 'Processing'];

export function isProcessing(status: DocumentStatus): boolean {
  return processingStatuses.includes(status);
}

const statusLabels: Record<DocumentStatus, string> = {
  Uploaded: 'Waiting to be processed',
  Processing: 'Extracting text',
  ReadyForReview: 'Ready for review',
  InReview: 'In review',
  Submitted: 'Submitted',
  Approved: 'Approved',
  Returned: 'Returned',
  Exported: 'Exported',
  Failed: 'Processing failed',
};

export function documentStatusLabel(status: DocumentStatus): string {
  return statusLabels[status];
}

export function formatBytes(bytes: number): string {
  if (bytes < 1024) {
    return `${bytes} bytes`;
  }
  if (bytes < 1024 * 1024) {
    return `${Math.round(bytes / 1024)} KB`;
  }
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

@Injectable({ providedIn: 'root' })
export class DocumentsService {
  private readonly http = inject(HttpClient);

  list(requestId: number): Observable<DocumentSummary[]> {
    return this.http.get<DocumentSummary[]>(`/api/v1/requests/${requestId}/documents`);
  }

  get(id: number): Observable<DocumentSummary> {
    return this.http.get<DocumentSummary>(`/api/v1/documents/${id}`);
  }

  upload(requestId: number, file: File): Observable<DocumentSummary> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.http.post<DocumentSummary>(`/api/v1/requests/${requestId}/documents`, form);
  }

  text(id: number): Observable<DocumentText> {
    return this.http.get<DocumentText>(`/api/v1/documents/${id}/text`);
  }

  suggestions(id: number): Observable<SuggestionList> {
    return this.http.get<SuggestionList>(`/api/v1/documents/${id}/suggestions`);
  }

  /** Accepted, Rejected, or Pending to undo a decision. 409 when someone else changed it first. */
  decide(
    suggestionId: number,
    status: SuggestionStatus,
    rowVersion: string,
  ): Observable<SuggestionDecision> {
    return this.http.patch<SuggestionDecision>(`/api/v1/suggestions/${suggestionId}`, {
      status,
      rowVersion,
    });
  }

  /** Accepts the suggestion and its pending repeats; rejected repeats stay rejected. */
  acceptAllOccurrences(suggestionId: number, rowVersion: string): Observable<SuggestionDecision> {
    return this.http.post<SuggestionDecision>(
      `/api/v1/suggestions/${suggestionId}/accept-all-occurrences`,
      { rowVersion },
    );
  }

  /** Categories for the manual redaction picker. */
  categories(): Observable<CategoryOption[]> {
    return this.http.get<CategoryOption[]>('/api/v1/categories');
  }

  /** Adds redactions marked by hand; they come back accepted. Ranges already marked are skipped. */
  addManual(documentId: number, body: ManualRedaction): Observable<SuggestionDecision> {
    return this.http.post<SuggestionDecision>(`/api/v1/documents/${documentId}/suggestions`, body);
  }

  /** Removes a manual redaction. */
  removeManual(suggestionId: number, rowVersion: string): Observable<SuggestionDecision> {
    return this.http.delete<SuggestionDecision>(`/api/v1/suggestions/${suggestionId}`, {
      params: { rowVersion },
    });
  }

  /** The original PDF, for pdf.js. */
  file(id: number): Observable<ArrayBuffer> {
    return this.http.get(`/api/v1/documents/${id}/file`, { responseType: 'arraybuffer' });
  }

  reprocess(id: number): Observable<DocumentSummary> {
    return this.http.post<DocumentSummary>(`/api/v1/documents/${id}/reprocess`, null);
  }

  delete(id: number): Observable<void> {
    return this.http.delete<void>(`/api/v1/documents/${id}`);
  }
}
