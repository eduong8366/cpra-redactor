import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { Holiday } from '../../core/api-types';

/** The agency's holiday calendar, which the deadline calculations skip. Changes are Supervisor only. */
@Injectable({ providedIn: 'root' })
export class HolidaysService {
  private readonly http = inject(HttpClient);

  list(year: number): Observable<Holiday[]> {
    return this.http.get<Holiday[]>('/api/v1/deadlines/holidays', { params: { year } });
  }

  add(date: string, name: string): Observable<Holiday> {
    return this.http.post<Holiday>('/api/v1/deadlines/holidays', { date, name });
  }

  remove(date: string): Observable<void> {
    return this.http.delete<void>(`/api/v1/deadlines/holidays/${date}`);
  }
}
