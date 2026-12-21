import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import {
  DeadlineFilter,
  DeadlinePreview,
  ExtensionReason,
  PagedResult,
  RecordsRequest,
  RequestDeadlinePreview,
  RequestStatus,
} from '../../core/api-types';

export interface RequestInput {
  description: string;
  receivedDate: string;
}

export interface RequestUpdate extends RequestInput {
  status: RequestStatus;
  rowVersion: string;
}

export interface ListFilters {
  status: RequestStatus | null;
  deadline: DeadlineFilter | null;
}

@Injectable({ providedIn: 'root' })
export class RequestsService {
  private readonly http = inject(HttpClient);

  list(filters: ListFilters, page: number): Observable<PagedResult<RecordsRequest>> {
    let params = new HttpParams().set('page', page).set('pageSize', 25);
    if (filters.status) {
      params = params.set('status', filters.status);
    }
    if (filters.deadline) {
      params = params.set('deadline', filters.deadline);
    }
    return this.http.get<PagedResult<RecordsRequest>>('/api/v1/requests', { params });
  }

  get(id: number): Observable<RecordsRequest> {
    return this.http.get<RecordsRequest>(`/api/v1/requests/${id}`);
  }

  create(input: RequestInput): Observable<RecordsRequest> {
    return this.http.post<RecordsRequest>('/api/v1/requests', input);
  }

  update(id: number, input: RequestUpdate): Observable<RecordsRequest> {
    return this.http.put<RecordsRequest>(`/api/v1/requests/${id}`, input);
  }

  /** The deadline a request received on this date would get. */
  previewDeadline(receivedDate: string): Observable<DeadlinePreview> {
    return this.http.get<DeadlinePreview>('/api/v1/deadlines/preview', {
      params: new HttpParams().set('receivedDate', receivedDate),
    });
  }

  requestDeadline(id: number): Observable<RequestDeadlinePreview> {
    return this.http.get<RequestDeadlinePreview>(`/api/v1/requests/${id}/deadline-preview`);
  }

  extend(id: number, reason: ExtensionReason, rowVersion: string): Observable<RecordsRequest> {
    return this.http.post<RecordsRequest>(`/api/v1/requests/${id}/extension`, {
      reason,
      rowVersion,
    });
  }
}
