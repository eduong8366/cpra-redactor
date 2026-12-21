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
  deadline: RequestDeadline;
}

export type DayType = 'Calendar' | 'Business';

export type ExtensionReason =
  'FieldFacilities' | 'VoluminousRecords' | 'Consultation' | 'DataCompilation' | 'StateOfEmergency';

export type DeadlineFilter = 'DueSoon' | 'Overdue';

export interface RequestDeadline {
  ruleCode: string;
  dayType: DayType;
  citation: string;
  determinationDueDate: string;
  extendedDueDate: string | null;
  extensionReason: ExtensionReason | null;
  extendedOn: string | null;
  /** The deadline in force: the extended one if there is one. */
  dueDate: string;
  /** Calendar days to dueDate, negative when overdue; null once the request is closed. */
  daysRemaining: number | null;
}

export interface DeadlineRule {
  id: number;
  code: string;
  effectiveFrom: string;
  initialDays: number;
  extensionDays: number;
  dayType: DayType;
  citation: string;
  notes: string | null;
}

export interface Holiday {
  date: string;
  name: string;
}

export interface DeadlinePreview {
  rule: DeadlineRule;
  receivedDate: string;
  determinationDueDate: string;
  dueIfExtended: string;
  holidaysSkipped: Holiday[];
}

export interface RequestDeadlinePreview {
  requestId: number;
  calculation: DeadlinePreview;
  determinationDueDate: string;
  extendedDueDate: string | null;
  canExtend: boolean;
  cannotExtendReason: string | null;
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
