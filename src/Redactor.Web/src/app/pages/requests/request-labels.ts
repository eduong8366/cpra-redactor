import { RequestStatus } from '../../core/api-types';

export const requestStatuses: readonly RequestStatus[] = ['Open', 'InProgress', 'Closed'];

export function statusLabel(status: RequestStatus): string {
  switch (status) {
    case 'Open':
      return 'Open';
    case 'InProgress':
      return 'In progress';
    case 'Closed':
      return 'Closed';
  }
}

/** Today's date in the browser's time zone, as YYYY-MM-DD (the format of <input type="date">). */
export function todayIso(now: Date = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
}
