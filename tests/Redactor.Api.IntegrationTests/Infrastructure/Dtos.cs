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
