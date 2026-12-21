import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { PagedResult, RecordsRequest, RequestStatus } from '../../core/api-types';

export interface RequestInput {
  description: string;
  receivedDate: string;
}

export interface RequestUpdate extends RequestInput {
  status: RequestStatus;
  rowVersion: string;
}

@Injectable({ providedIn: 'root' })
export class RequestsService {
  private readonly http = inject(HttpClient);

  list(status: RequestStatus | null, page: number): Observable<PagedResult<RecordsRequest>> {
    let params = new HttpParams().set('page', page).set('pageSize', 25);
    if (status) {
      params = params.set('status', status);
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
}
