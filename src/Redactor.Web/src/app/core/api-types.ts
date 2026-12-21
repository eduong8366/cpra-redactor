// Response shapes of the API (/api/v1). Dates are ISO strings; DateOnly values are 'YYYY-MM-DD'.

export type Role = 'Staff' | 'Supervisor';

export interface CurrentUser {
  isAuthenticated: boolean;
  userName: string | null;
  roles: Role[];
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
}

export type RequestStatus = 'Open' | 'InProgress' | 'Closed';

export interface RecordsRequest {
  id: number;
  requestNumber: string;
  description: string;
  receivedDate: string;
  status: RequestStatus;
  createdByUserId: string;
  createdByUserName: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  rowVersion: string;
}

export interface AuditEvent {
  id: number;
  occurredAtUtc: string;
  actorUserId: string | null;
  actorUserName: string | null;
  actorRole: Role | null;
  action: string;
  entityType: string;
  entityId: string | null;
  requestId: number | null;
  documentId: number | null;
  detailsJson: string;
  correlationId: string | null;
  hash: string;
}

export interface ChainVerification {
  isValid: boolean;
  checkedCount: number;
  firstInvalidId: number | null;
  reason: string | null;
  verifiedAtUtc: string;
}
