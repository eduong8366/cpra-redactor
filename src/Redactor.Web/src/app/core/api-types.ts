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
  actorRole: Role | 'System' | null;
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

export type DocumentStatus =
  | 'Uploaded'
  | 'Processing'
  | 'ReadyForReview'
  | 'InReview'
  | 'Submitted'
  | 'Approved'
  | 'Returned'
  | 'Exported'
  | 'Failed';

export interface DocumentSummary {
  id: number;
  requestId: number;
  fileName: string;
  sizeBytes: number;
  pageCount: number;
  status: DocumentStatus;
  /** Why processing failed, in words the user can act on. */
  failureReason: string | null;
  aiIncomplete: boolean;
  sha256: string;
  uploadedByUserId: string;
  uploadedByUserName: string | null;
  uploadedAtUtc: string;
  processedAtUtc: string | null;
  /** The demo deletes the document after this time. */
  purgeAfterUtc: string;
}

/** Coordinates are PDF points, origin at the bottom left, before rotation. */
export interface DocumentPage {
  pageNumber: number;
  width: number;
  height: number;
  rotation: number;
  charStart: number;
  charEnd: number;
}

export interface DocumentWord {
  pageNumber: number;
  lineIndex: number;
  charStart: number;
  charEnd: number;
  x0: number;
  y0: number;
  x1: number;
  y1: number;
}

/** The canonical text: words separated by ' ', lines by '\n', pages by '\f'. */
export interface DocumentText {
  documentId: number;
  text: string;
  pages: DocumentPage[];
  words: DocumentWord[];
}

export interface TextSpan {
  start: number;
  end: number;
}

/** PDF points, origin at the bottom left of the page, before rotation. */
export interface SuggestionRegion {
  pageNumber: number;
  x0: number;
  y0: number;
  x1: number;
  y1: number;
}

export type SuggestionSource = 'Rule' | 'Llm' | 'Manual';
export type SuggestionStatus = 'Pending' | 'Accepted' | 'Rejected';

/** A proposed redaction. Holds offsets, not text: read the value from the document's text. */
export interface Suggestion {
  id: number;
  category: string;
  categoryName: string;
  source: SuggestionSource;
  detectorId: string | null;
  charStart: number;
  charEnd: number;
  /** One range, or more when page headers and footers interrupt the value. */
  segments: TextSpan[];
  reason: string;
  confidence: number | null;
  status: SuggestionStatus;
  decidedByUserName: string | null;
  decidedAtUtc: string | null;
  /** The lowest id among suggestions holding the same value; the server compares the values. */
  occurrenceGroupId: number;
  /** How many suggestions hold the same value, this one included. */
  occurrenceCount: number;
  /** Concurrency token: send it back with a decision. */
  rowVersion: string;
  regions: SuggestionRegion[];
}

export interface DetectionRun {
  id: number;
  kind: 'Rules' | 'Llm';
  version: string;
  startedAtUtc: string;
  completedAtUtc: string;
  suggestionCount: number;
}

export interface ReviewProgress {
  total: number;
  pending: number;
  accepted: number;
  rejected: number;
}

export interface SuggestionList {
  documentId: number;
  documentStatus: DocumentStatus;
  /** False once the document is submitted: decisions are then read-only. */
  canReview: boolean;
  progress: ReviewProgress;
  runs: DetectionRun[];
  suggestions: Suggestion[];
}

/** The suggestions a decision acted on, in their new state. */
export interface SuggestionDecision {
  updated: Suggestion[];
  /** Occurrences left rejected by "accept all occurrences"; for a manual redaction, ranges already marked. */
  skipped: number;
  documentStatus: DocumentStatus;
  progress: ReviewProgress;
}

/** A category a reviewer can choose for a manual redaction. */
export interface CategoryOption {
  code: string;
  displayName: string;
}

/** Offsets into the document's text, [start, end). */
export interface TextRange {
  start: number;
  end: number;
}

/** A rectangle in PDF points, origin at the bottom left of the page, before rotation. */
export interface PageArea {
  pageNumber: number;
  x0: number;
  y0: number;
  x1: number;
  y1: number;
}

/** Either text ranges (one redaction per range) or one box on a page. */
export type ManualRedaction =
  { category: string; ranges: TextRange[] } | { category: string; area: PageArea };

export type ApprovalDecision = 'Approved' | 'Returned';

/** A supervisor's decision on a submitted review. */
export interface ApprovalEntry {
  id: number;
  decision: ApprovalDecision;
  comment: string | null;
  decidedByUserName: string | null;
  decidedAtUtc: string;
}

/** One export attempt. A failed one keeps its report but no file. */
export interface ExportSummary {
  id: number;
  verificationPassed: boolean;
  /** Passed, the latest that passed, and the document is still exported. */
  canDownload: boolean;
  redactionCount: number;
  sizeBytes: number | null;
  sha256: string | null;
  createdByUserName: string | null;
  createdAtUtc: string;
}

/** The document's approval state and what the signed-in user may do next. */
export interface WorkflowState {
  documentId: number;
  status: DocumentStatus;
  submittedByUserName: string | null;
  submittedAtUtc: string | null;
  pending: number;
  canSubmit: boolean;
  canDecide: boolean;
  /** Why this supervisor may return but not approve (they submitted the review). */
  cannotApproveReason: string | null;
  canReturn: boolean;
  canExport: boolean;
  /** Newest first. */
  approvals: ApprovalEntry[];
  /** Newest first. */
  exports: ExportSummary[];
}

/** One check of an export. Details hold counts and pages, never document text. */
export interface VerificationCheck {
  id: string;
  name: string;
  passed: boolean;
  detail: string;
  suggestionIds: number[] | null;
}

export interface ExportDetail extends ExportSummary {
  documentId: number;
  requestId: number;
  engine: string;
  report: { passed: boolean; checks: VerificationCheck[] };
}
