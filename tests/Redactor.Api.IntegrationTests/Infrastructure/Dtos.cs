namespace Redactor.Api.IntegrationTests.Infrastructure;

// Local copies of the response shapes, so the tests check the JSON contract rather than share types with the API.
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public sealed record MeResponse(bool IsAuthenticated, string? UserName, IReadOnlyList<string> Roles);

public sealed record RequestResponse(
    int Id,
    string RequestNumber,
    string Description,
    DateOnly ReceivedDate,
    string Status,
    string CreatedByUserId,
    string? CreatedByUserName,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    string RowVersion,
    DeadlineResponse Deadline);

public sealed record DeadlineResponse(
    string RuleCode,
    string DayType,
    string Citation,
    DateOnly DeterminationDueDate,
    DateOnly? ExtendedDueDate,
    string? ExtensionReason,
    DateOnly? ExtendedOn,
    DateOnly DueDate,
    int? DaysRemaining);

public sealed record HolidayResponse(DateOnly Date, string Name);

public sealed record RuleResponse(int Id, string Code, DateOnly EffectiveFrom, int InitialDays, int ExtensionDays, string DayType, string Citation, string? Notes);

public sealed record PreviewResponse(
    RuleResponse Rule,
    DateOnly ReceivedDate,
    DateOnly DeterminationDueDate,
    DateOnly DueIfExtended,
    IReadOnlyList<HolidayResponse> HolidaysSkipped);

public sealed record RequestPreviewResponse(
    int RequestId,
    PreviewResponse Calculation,
    DateOnly DeterminationDueDate,
    DateOnly? ExtendedDueDate,
    bool CanExtend,
    string? CannotExtendReason);

public sealed record AuditEventResponse(
    long Id,
    DateTime OccurredAtUtc,
    string? ActorUserId,
    string? ActorUserName,
    string? ActorRole,
    string Action,
    string EntityType,
    string? EntityId,
    int? RequestId,
    int? DocumentId,
    string DetailsJson,
    string? CorrelationId,
    string Hash);

public sealed record ChainResponse(bool IsValid, long CheckedCount, long? FirstInvalidId, string? Reason);

public sealed record DocumentResponse(
    int Id,
    int RequestId,
    string FileName,
    long SizeBytes,
    int PageCount,
    string Status,
    string? FailureReason,
    bool AiIncomplete,
    string Sha256,
    string UploadedByUserId,
    string? UploadedByUserName,
    DateTime UploadedAtUtc,
    DateTime? ProcessedAtUtc,
    DateTime PurgeAfterUtc);

public sealed record DocumentTextResponse(
    int DocumentId,
    string Text,
    IReadOnlyList<DocumentPageResponse> Pages,
    IReadOnlyList<DocumentWordResponse> Words);

public sealed record DocumentPageResponse(int PageNumber, double Width, double Height, int Rotation, int CharStart, int CharEnd);

public sealed record DocumentWordResponse(int PageNumber, int LineIndex, int CharStart, int CharEnd, double X0, double Y0, double X1, double Y1);

public sealed record ValidationProblemResponse(string Title, int Status, Dictionary<string, string[]> Errors);

public sealed record SpanResponse(int Start, int End);

public sealed record DetectionRunResponse(long Id, string Kind, string Version, DateTime StartedAtUtc, DateTime CompletedAtUtc, int SuggestionCount);

public sealed record SuggestionRegionResponse(int PageNumber, double X0, double Y0, double X1, double Y1);

public sealed record SuggestionResponse(
    long Id,
    string Category,
    string CategoryName,
    string Source,
    string? DetectorId,
    int CharStart,
    int CharEnd,
    IReadOnlyList<SpanResponse> Segments,
    string Reason,
    double? Confidence,
    string Status,
    string? DecidedByUserName,
    DateTime? DecidedAtUtc,
    long OccurrenceGroupId,
    int OccurrenceCount,
    string RowVersion,
    IReadOnlyList<SuggestionRegionResponse> Regions);

public sealed record ReviewProgressResponse(int Total, int Pending, int Accepted, int Rejected);

public sealed record SuggestionListResponse(
    int DocumentId,
    string DocumentStatus,
    bool CanReview,
    ReviewProgressResponse Progress,
    IReadOnlyList<DetectionRunResponse> Runs,
    IReadOnlyList<SuggestionResponse> Suggestions);

public sealed record SuggestionDecisionResponse(
    IReadOnlyList<SuggestionResponse> Updated,
    int Skipped,
    string DocumentStatus,
    ReviewProgressResponse Progress);

public sealed record ApprovalResponse(long Id, string Decision, string? Comment, string? DecidedByUserName, DateTime DecidedAtUtc);

public sealed record ExportSummaryResponse(long Id, bool VerificationPassed, bool CanDownload, int RedactionCount, long? SizeBytes, string? Sha256, string? CreatedByUserName, DateTime CreatedAtUtc);

public sealed record WorkflowResponse(
    int DocumentId,
    string Status,
    string? SubmittedByUserName,
    DateTime? SubmittedAtUtc,
    int Pending,
    bool CanSubmit,
    bool CanDecide,
    string? CannotApproveReason,
    bool CanReturn,
    bool CanExport,
    IReadOnlyList<ApprovalResponse> Approvals,
    IReadOnlyList<ExportSummaryResponse> Exports);

public sealed record VerificationCheckResponse(string Id, string Name, bool Passed, string Detail, IReadOnlyList<long>? SuggestionIds);

public sealed record VerificationReportResponse(bool Passed, IReadOnlyList<VerificationCheckResponse> Checks);

public sealed record ExportResponse(
    long Id,
    int DocumentId,
    int RequestId,
    bool VerificationPassed,
    bool CanDownload,
    int RedactionCount,
    long? SizeBytes,
    string? Sha256,
    string Engine,
    string? CreatedByUserName,
    DateTime CreatedAtUtc,
    VerificationReportResponse Report);
