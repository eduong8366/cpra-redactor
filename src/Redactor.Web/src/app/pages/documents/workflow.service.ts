import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ExportDetail, WorkflowState } from '../../core/api-types';

/** Submit, approve, return and export. */
@Injectable({ providedIn: 'root' })
export class WorkflowService {
  private readonly http = inject(HttpClient);

  get(documentId: number): Observable<WorkflowState> {
    return this.http.get<WorkflowState>(`/api/v1/documents/${documentId}/workflow`);
  }

  submit(documentId: number): Observable<WorkflowState> {
    return this.http.post<WorkflowState>(`/api/v1/documents/${documentId}/submit`, null);
  }

  approve(documentId: number, comment: string | null): Observable<WorkflowState> {
    return this.http.post<WorkflowState>(`/api/v1/documents/${documentId}/approve`, { comment });
  }

  /** The comment is required: it tells the reviewer what to change. */
  return(documentId: number, comment: string): Observable<WorkflowState> {
    return this.http.post<WorkflowState>(`/api/v1/documents/${documentId}/return`, { comment });
  }

  /** Redacts, sanitizes and verifies; the answer carries the verification report either way. */
  createExport(documentId: number): Observable<ExportDetail> {
    return this.http.post<ExportDetail>(`/api/v1/documents/${documentId}/exports`, null);
  }

  getExport(exportId: number): Observable<ExportDetail> {
    return this.http.get<ExportDetail>(`/api/v1/exports/${exportId}`);
  }

  /** Same origin with the session cookie, so a plain link downloads it. */
  fileUrl(exportId: number): string {
    return `/api/v1/exports/${exportId}/file`;
  }
}
